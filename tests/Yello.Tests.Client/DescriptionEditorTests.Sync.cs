using Microsoft.Playwright;
using Xunit;

namespace Yello.Tests.Client;

/// <summary>
/// The description editor over the sync channel: it bootstraps from the <c>joined</c> frame, sends its batches as
/// <c>changes</c> frames under the same flush policy (one in flight, refused changes withdrawn), applies other editors'
/// <c>arrived</c> changes without moving the caret, renders the text variant with the bound stated when the 11th editor is
/// refused, and closes its socket and drops its queued frames when the Space changes. A Viewer keeps the REST read.
/// </summary>
/// <remarks>
/// <para>
/// <b>The channel is <see cref="FakeYelloApi"/>'s</b> (<c>FakeYelloApi.Sync.cs</c>), routed with
/// <c>page.RouteWebSocketAsync</c> once the develop phase wires it.
/// </para>
/// <para>
/// <b>The bound copy</b> is the client's for <c>concurrent-editors-per-task</c>: "This Task has 10 people editing, the
/// maximum."
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string BoundCopy = "This Task has 10 people editing, the maximum.";

    private static readonly Guid Harbour = Guid.NewGuid();

    /// <summary>
    /// An editor opens on the channel: one socket at a <c>wss</c> URL on the API's host, a <c>join</c> for the Task, the
    /// editor holding the seeded text from the <c>joined</c> state, and no REST description request at all.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5, AC12 - the client has no sync connection and the fake routes no socket")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AR-15")]
    public async Task The_editor_bootstraps_from_the_channel_and_makes_no_REST_description_request()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "from the log";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync("from the log", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            var url = new Uri(Assert.Single(api.SyncUrls));

            Assert.Equal("wss", url.Scheme);
            Assert.EndsWith($"/api/v1/spaces/{Northwind:D}/sync", url.AbsolutePath, StringComparison.Ordinal);
            Assert.Single(api.SyncFramesOfType("join"));
            Assert.Empty(api.DescriptionReads);
            Assert.Empty(api.DescriptionBatches);
        }
    }

    /// <summary>
    /// Twenty quick keystrokes still go in one <c>changes</c> frame with one in flight at a time: while the first is held,
    /// no second is sent; once released, far fewer frames than keystrokes carry every change exactly once.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - batches are not yet sent as changes frames")]
    [Trait("Requirement", "AR-19")]
    public async Task Quick_keystrokes_go_in_one_changes_frame_and_one_is_in_flight_at_a_time()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var held = api.HoldChangesFrameAsync();
            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.PressSequentiallyAsync("abcdefghijklmnopqrst");
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
            await editor.PressSequentiallyAsync("uvwxy");

            Assert.Single(api.SyncFramesOfType("changes"));

            api.ReleaseChangesFrame();
            await WaitUntilAsync(() => api.Descriptions.TryGetValue(taskId, out var text) && text == "abcdefghijklmnopqrstuvwxy", "The keystrokes never all arrived.");

            Assert.InRange(api.SyncFramesOfType("changes").Count, 1, 3);
            Assert.Empty(api.DescriptionBatches);
        }
    }

    /// <summary>
    /// Another editor's admitted change arrives as an <c>arrived</c> frame and is applied in place: the text gains it and the
    /// caret stays on the same character it was before.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5, AC6 - the editor does not apply arrived frames")]
    [Trait("Requirement", "AR-17")]
    [Trait("Requirement", "AD-14")]
    public async Task Another_editors_change_is_applied_in_place_and_the_caret_keeps_its_character()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "world";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync("world", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await editor.EvaluateAsync("e => { e.focus(); e.setSelectionRange(2, 2); }");

            api.ArriveFromAnotherEditor(taskId, "hello ");

            await Assertions.Expect(editor).ToHaveValueAsync("hello world", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            Assert.Equal(8, await editor.EvaluateAsync<int>("e => e.selectionStart"));
        }
    }

    /// <summary>
    /// When the 11th editor is refused at the bound, the region keeps its section and heading, shows the text as a Viewer's
    /// is shown, with no editor in the DOM, and states the bound: "This Task has 10 people editing, the maximum." The socket
    /// stays open.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - the edit-refused frame is not handled and the bound copy does not exist")]
    [Trait("Requirement", "UX-DR35")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AR-30")]
    public async Task The_eleventh_editor_reads_the_text_with_the_bound_stated()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "read, not edited";
        api.RefuseTheNextJoinAtTheBound = true;

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var region = page.Locator($"{Dialog} {Region}");

            await region.GetByText(BoundCopy, new LocatorGetByTextOptions { Exact = true }).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            Assert.Contains("read, not edited", await region.InnerTextAsync(), StringComparison.Ordinal);
            Assert.Equal(0, await region.Locator(Editor).CountAsync());
            Assert.Equal(0, await region.Locator("[disabled], [readonly], [inert]").CountAsync());
            Assert.Equal(1, api.OpenSyncSockets);
        }
    }

    /// <summary>
    /// A Viewer's panel opens no editing lease: it reads the description over REST as before, and sends no <c>join</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - the client has no sync connection to keep the Viewer off")]
    [Trait("Requirement", "X-9")]
    [Trait("Priority", "P1")]
    public async Task A_Viewer_keeps_the_REST_read_and_sends_no_join()
    {
        var api = OwnerSpace("viewer");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "viewed";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await page.Locator($"{Dialog} {Region}").GetByText("viewed").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            Assert.NotEmpty(api.DescriptionReads);
            Assert.Empty(api.SyncFramesOfType("join"));
        }
    }

    /// <summary>
    /// Switching Space closes the socket and drops every queued inbound frame: an <c>arrived</c> queued for the old Space's
    /// Task never renders, and the new Space's socket is a new one at its own URL.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC12 - the sync connection is not registered with ActiveSpaceState.RegisterPurge")]
    [Trait("Requirement", "UX-DR31")]
    public async Task Switching_Space_closes_the_socket_and_drops_its_queued_frames()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Switcher.Add((Harbour, "Harbour Ops"));
        api.Roles[Harbour] = "owner";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            api.ArriveFromAnotherEditor(taskId, "must never render ");

            await page.EvaluateAsync("path => Blazor.navigateTo(path)", $"/spaces/{Harbour:D}");
            await WaitUntilAsync(() => api.SyncUrls.Count == 2, "No socket was opened for the new Space.");

            Assert.Equal(1, api.OpenSyncSockets);
            Assert.EndsWith($"/api/v1/spaces/{Harbour:D}/sync", new Uri(api.SyncUrls[^1]).AbsolutePath, StringComparison.Ordinal);
            Assert.DoesNotContain("must never render", await page.Locator("body").InnerTextAsync(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A <c>restarting</c> close is followed by a reconnect that re-joins the Task and keeps the editor's pending text; the
    /// page shows nothing new while it does.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC11 - the client does not reconnect or re-join")]
    [Trait("Requirement", "AD-14")]
    [Trait("Priority", "P1")]
    public async Task A_restarting_close_reconnects_rejoins_and_shows_nothing_new()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            var before = await page.Locator("body").InnerTextAsync();

            api.CloseSync(4503, "restarting");

            await WaitUntilAsync(() => api.SyncFramesOfType("join").Count == 2, "The editor never re-joined after the restart.");
            Assert.Equal(before, await page.Locator("body").InnerTextAsync());
            await AssertNothingSavesAsync(page);
        }
    }
}
