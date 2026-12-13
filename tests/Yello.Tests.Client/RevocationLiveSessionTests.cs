using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Memberships;
using Yello.Contracts.Projects;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;

namespace Yello.Tests.Client;

/// <summary>
/// The live-session clause in the real browser against the real Host: a Member is typing into a description when their
/// access ends or narrows, with every <c>changes</c> frame held by the page's proxied socket so the text is provably
/// unsynchronised. Within one second of the event's request, without the person touching anything, the editor stops: the
/// banner and the text <c>readonly</c> on a removal, the field gone on a demotion to Viewer. The held frames are then
/// released to the server, and the text never reaches the Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Real time, no <c>page.Clock</c></b>: the push, the close and the render are the product's own, and the clock is the
/// case's <see cref="Stopwatch"/>, started immediately before the event's request, so the figure is an upper bound.
/// </para>
/// <para>
/// <b>Alone</b>, in <see cref="BrowserTimingCollection"/>, on a real-Host world of its own (another database and Host on the
/// process's one engine).
/// </para>
/// <para>
/// <b>The evidence that nothing landed</b> is the Host's database (no change row) and the Owner's REST read, never the page.
/// </para>
/// </remarks>
/// <param name="world">The real Host, its database and the browser.</param>
[Trait("Suite", "Client")]
[Trait("Priority", "P0")]
[Trait("Requirement", "FR-34")]
[Trait("Requirement", "NFR-2")]
[Trait("Requirement", "SM-2")]
[Trait("Requirement", "UX-DR10")]
[Collection(nameof(BrowserTimingCollection))]
public sealed class RevocationLiveSessionTests(RealHostFixture world) : IClassFixture<RealHostFixture>
{
    private const float Timeout = 30_000;

    private const string RoleChip = "nav.context-bar .role-chip";

    private const string Dialog = "[role='dialog']";

    private const string Editor = "textarea.description-editor";

    private const string Retained = "textarea.description-editor[readonly]";

    private const string NowAViewerCopy = "You're now a Viewer. Read only in this Space.";

    private const string HeldText = "typed and held by the proxy";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Counts every keydown, input and pointer event from the moment it is installed, in <c>window.__inputs</c>.
    /// </summary>
    private const string CountInputs =
        """
        () => {
            window.__inputs = 0;
            for (const kind of ['keydown', 'input', 'pointerdown', 'mousedown', 'touchstart']) {
                addEventListener(kind, () => { window.__inputs++; }, true);
            }
        }
        """;

    /// <summary>
    /// An Admin removes the Member mid-edit. Within one second the banner "Access ended." is visible and the typed text is in
    /// the <c>readonly</c> field; then the held frames go to the server, and no change from the Member is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "V-4")]
    public async Task A_removal_mid_edit_shows_access_ended_with_the_text_readonly_within_one_second()
    {
        RealHostFixture.SkipUnlessAnEngineIsConfigured();

        var space = await SpaceWithAMemberEditingAsync();
        var (context, page) = await world.OpenSignedInAsync(space.Member);

        await using (context)
        {
            var proxy = await OpenTheTaskAndTypeAsync(page, space);
            var membership = await world.Database.MembershipOfAsync(space.Owner.SpaceId, space.Member.AccountId);

            await page.EvaluateAsync(CountInputs);

            var started = Stopwatch.GetTimestamp();
            var removed = await space.Admin.SendAsync(IsolationSurface.Session, HttpMethod.Delete, MembershipRoutes.MembershipOf(space.Owner.SpaceId, membership.Id));

            Assert.True(removed.StatusCode == HttpStatusCode.NoContent, $"The Admin's removal: {removed.StatusCode} {removed.Body}");

            await Assertions.Expect(page.Locator("[role='alert']").Filter(new LocatorFilterOptions { HasTextRegex = new Regex("^\\s*Access ended\\.", RegexOptions.None, TimeSpan.FromSeconds(1)) }))
                .ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

            var elapsed = Stopwatch.GetElapsedTime(started);

            TestContext.Current.TestOutputHelper?.WriteLine($"removal mid-edit: {elapsed.TotalMilliseconds:F0} ms (limit {Limit.TotalMilliseconds:F0} ms)");
            Assert.True(elapsed <= Limit, $"The banner took {elapsed.TotalMilliseconds:F0} ms after the removal was sent.");
            Assert.True((await page.Locator(Retained).InputValueAsync()).Contains(HeldText, StringComparison.Ordinal), "The typed text is not in the readonly field.");
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__inputs"));

            // The server ended the socket, so the released frames have nowhere to land: that is the product's outcome.
            Assert.True(proxy.ServerClosed, "The server never closed the removed Member's socket.");
            Assert.Equal(0, proxy.Release());

            await AssertTheHeldTextNeverLandsAsync(space);
        }
    }

    /// <summary>
    /// The Owner demotes the Member to Viewer mid-edit. Within one second the field is gone and the narration is in the
    /// panel; then the held frames go to the server on the page's reconnected socket, and no change from the Member is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "V-8")]
    [Trait("Requirement", "UX-DR30")]
    public async Task A_demotion_to_Viewer_mid_edit_removes_the_field_within_one_second()
    {
        RealHostFixture.SkipUnlessAnEngineIsConfigured();

        var space = await SpaceWithAMemberEditingAsync();
        var (context, page) = await world.OpenSignedInAsync(space.Member);

        await using (context)
        {
            var proxy = await OpenTheTaskAndTypeAsync(page, space);
            var membership = await world.Database.MembershipOfAsync(space.Owner.SpaceId, space.Member.AccountId);

            await page.EvaluateAsync(CountInputs);

            var started = Stopwatch.GetTimestamp();
            var demoted = await space.Owner.SendAsync(IsolationSurface.Session, HttpMethod.Patch, MembershipRoutes.MembershipOf(space.Owner.SpaceId, membership.Id), MembershipWire.ChangeBody("viewer"), headers: null);

            Assert.True(demoted.StatusCode == HttpStatusCode.OK, $"The Owner's demotion: {demoted.StatusCode} {demoted.Body}");

            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = Timeout });

            var elapsed = Stopwatch.GetElapsedTime(started);

            TestContext.Current.TestOutputHelper?.WriteLine($"demotion mid-edit: {elapsed.TotalMilliseconds:F0} ms (limit {Limit.TotalMilliseconds:F0} ms)");
            Assert.True(elapsed <= Limit, $"The field took {elapsed.TotalMilliseconds:F0} ms to go after the demotion was sent.");
            await Assertions.Expect(page.Locator(Dialog).Locator("[role='alert']").Filter(new LocatorFilterOptions { HasText = NowAViewerCopy })).ToBeVisibleAsync();
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__inputs"));

            // The page reconnected as a Viewer; each released frame reaches that socket and is refused for the Role. Counted
            // from the release, so the reconnect's own refused rejoin cannot stand in for them.
            var before = proxy.ServerFrameCount;
            var released = proxy.Release();

            Assert.True(released > 0, "No held frame reached the reconnected socket.");

            var refused = proxy.ServerSendsAsync(frames => frames.Skip(before).Count(frame => IsRoleRefusalOf(frame, space.TaskId)) >= released);

            Assert.True(
                await Task.WhenAny(refused, Task.Delay(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken)) == refused,
                $"The server did not refuse each of the {released} released frames for the Role.");

            await AssertTheHeldTextNeverLandsAsync(space);
        }
    }

    /// <summary>
    /// A fresh Owner with a Project and a Task, made through the product; a fresh Member and a fresh Admin added to the
    /// Owner's Space. The Memberships are seeded by SQL (the fixture has no mail drop for an Invitation); the event under test
    /// always goes through the product.
    /// </summary>
    private async Task<EditingSpace> SpaceWithAMemberEditingAsync()
    {
        var owner = await world.NewActorAsync();
        var member = await world.NewActorAsync();
        var admin = await world.NewActorAsync();

        await world.Database.AddMembershipAsync(owner.SpaceId, member.AccountId, "member");
        await world.Database.AddMembershipAsync(owner.SpaceId, admin.AccountId, "admin");

        var projectId = IdIn(await owner.SendAsync(IsolationSurface.Session, HttpMethod.Post, ProjectRoutes.ListIn(owner.SpaceId)));
        var taskId = IdIn(await owner.SendAsync(
            IsolationSurface.Session,
            HttpMethod.Post,
            TaskRoutes.CreateIn(owner.SpaceId, projectId),
            JsonContent.Create(new CreateTaskRequest("A Task edited when access ends"), options: JsonOptions),
            headers: null));

        return new EditingSpace(owner, member, admin, projectId, taskId);
    }

    /// <summary>
    /// Routes the sync socket through the proxy, loads the Owner's Board, opens the Task, types into the description and
    /// waits until the proxy holds what the client sent.
    /// </summary>
    private static async Task<SyncProxy> OpenTheTaskAndTypeAsync(IPage page, EditingSpace space)
    {
        await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

        var proxy = await SyncProxy.RouteAsync(page);

        await page.GotoAsync(new Uri(new Uri(page.Url), $"/spaces/{space.Owner.SpaceId:D}/projects/{space.ProjectId:D}").ToString());
        await page.Locator(RoleChip, new PageLocatorOptions { HasText = "Member" }).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await page.Locator($".task-card button[data-task-id='{space.TaskId:D}']").ClickAsync();

        var editor = page.Locator($"{Dialog} {Editor}");

        await editor.WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await editor.PressSequentiallyAsync(HeldText);

        Assert.True(
            await Task.WhenAny(proxy.FirstHeld, Task.Delay(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken)) == proxy.FirstHeld,
            "The client never sent the typed text, so it was never provably unsynchronised.");

        return proxy;
    }

    private async Task AssertTheHeldTextNeverLandsAsync(EditingSpace space)
    {
        Assert.Equal(0, await world.Database.DescriptionChangeCountAsync(space.Owner.SpaceId, space.TaskId));

        var read = await space.Owner.SendAsync(IsolationSurface.Session, HttpMethod.Get, TaskDescriptionWire.Of(space.Owner.SpaceId, space.TaskId));

        Assert.True(read.StatusCode == HttpStatusCode.OK, $"The Owner's description read: {read.StatusCode}");
        Assert.False((TaskDescriptionWire.TextIn(read.Body) ?? string.Empty).Contains(HeldText, StringComparison.Ordinal), "The held text reached the Space.");
    }

    private static bool IsRoleRefusalOf(string frame, Guid taskId)
    {
        using var document = JsonDocument.Parse(frame);
        var root = document.RootElement;

        if (SyncWire.StringIn(root, "type") != SyncFrameTypes.Refused || SyncWire.StringIn(root, "problem") != ProblemTypes.InsufficientRole)
        {
            return false;
        }

        return root.TryGetProperty("taskId", out var task) && task.GetGuid() == taskId;
    }

    private static Guid IdIn(WireResponse created)
    {
        Assert.True(created.StatusCode == HttpStatusCode.Created, $"Seeding through the product: {created.StatusCode} {created.Body}");

        using var document = JsonDocument.Parse(created.Body);

        return document.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>
    /// The Space a case edits in.
    /// </summary>
    private sealed record EditingSpace(ProductActor Owner, ProductActor Member, ProductActor Admin, Guid ProjectId, Guid TaskId);
}
