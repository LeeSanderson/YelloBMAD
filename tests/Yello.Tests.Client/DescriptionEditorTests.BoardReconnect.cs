using Microsoft.Playwright;
using Xunit;

namespace Yello.Tests.Client;

/// <summary>
/// The Board across a disconnection and under other people's writes, in a real browser: while the channel is down a
/// non-modal status says what has stopped updating; Presence is hidden, and "Only you here" is never said because a
/// reconnect was slow; after the reconnect a Refresh is offered and never done for the person; and other Users' Task
/// changes arrive as one debounced "N Tasks changed" with a Refresh, never one announcement per Task, and never for the
/// tab's own edit.
/// </summary>
/// <remarks>
/// <para>
/// <b>The copy</b> is the story's recommended wording (Q7), each a constant here so a change of wording is one edit.
/// </para>
/// <para>
/// <b>The summary's source is the fake's <c>tasks-changed</c></b> (<c>SendTasksChanged</c>), a literal type until the
/// contract declares it.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string BoardDisconnectedCopy = "Disconnected. Other people's changes and who is here are not being updated.";

    private const string BoardReconnectedCopy = "Reconnected. This Board may be out of date.";

    private const string RefreshLabel = "Refresh";

    private const string OnlyYouHere = "Only you here";

    private static string SummaryCopy(int n) => n == 1 ? "1 Task changed" : $"{n} Tasks changed";

    /// <summary>
    /// Down past the grace, the Board's status area says the Board has stopped updating, with no dialog; after the
    /// reconnect it offers a Refresh instead, and a Task the fake added during the gap appears only once Refresh is used.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC7 - the Board says nothing while the channel is down and offers no Refresh")]
    [Trait("Requirement", "UX-DR35")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Priority", "P1")]
    public async Task The_Board_says_it_has_stopped_updating_and_offers_Refresh_after_the_reconnect()
    {
        var api = OwnerSpace("owner");
        var taskIds = SeedFive(api);
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenBoardAsync(api, page);
            await GoDownAsync(api, page);

            await Assertions.Expect(page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = BoardDisconnectedCopy })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.Equal(0, await page.Locator($"{Dialog}, [role='alertdialog']").CountAsync());

            var column = api.Boards[(Northwind, Atlas)].Columns[0];

            column.Tasks.Add(new FakeTask(Guid.NewGuid(), "Added during the gap", column.StatusId, "a00009", DateTimeOffset.UtcNow));
            column.Total++;

            api.KeepSyncDown = false;

            var refresh = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = RefreshLabel, Exact = true });

            await RunUntilVisibleAsync(page, page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = BoardReconnectedCopy }));
            await Assertions.Expect(refresh).ToBeVisibleAsync();
            Assert.Equal(0, await page.Locator(Card, new PageLocatorOptions { HasText = "Added during the gap" }).CountAsync());

            await refresh.ClickAsync();

            await Assertions.Expect(page.Locator(Card, new PageLocatorOptions { HasText = "Added during the gap" })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.Equal(taskIds.Count + 1, await page.Locator(Card).CountAsync());
        }
    }

    /// <summary>
    /// With someone else on the open Task, a reconnect slower than the 5 s settle hides the indicator while down and never
    /// says "Only you here"; after the reconnect's snapshot the count is shown again and nothing was said.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC7 - a socket's end clears the others and the settle announces Only you here")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "UX-DR35")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task Presence_is_hidden_while_down_and_a_slow_reconnect_never_says_only_you_here()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var nadia = Guid.NewGuid();

        api.SpaceAssignees[Northwind] = [(nadia, "Nadia Okafor")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);

            api.SendPresence(taskId, nadia);

            var indicator = page.Locator($"{Dialog} {Indicator}");

            await Assertions.Expect(indicator).ToContainTextAsync(CountCopy(2), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            await page.Clock.RunForAsync(5_500);

            await GoDownAsync(api, page);
            await page.Clock.RunForAsync(6_000);

            Assert.Equal(0, await indicator.CountAsync());

            api.KeepSyncDown = false;
            await RunUntilAsync(page, () => api.OpenSyncSockets == 1, "The channel never came back.");

            api.SendPresence(taskId, nadia);
            await Assertions.Expect(indicator).ToContainTextAsync(CountCopy(2), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            await page.Clock.RunForAsync(5_500);

            Assert.DoesNotContain(OnlyYouHere, await KeyboardHarness.SaidAsync(page));
        }
    }

    /// <summary>
    /// Five other people's changes within the 5 s debounce are shown as "5 Tasks changed" with a Refresh and said once,
    /// politely; no announcement names a Task. The recorder is first proved against a planted announcement.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - tasks-changed has no route on the client and the Board has no summary")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "X-7")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Priority", "P1")]
    public async Task Five_remote_changes_within_the_debounce_are_shown_and_said_once_as_a_summary()
    {
        var api = OwnerSpace("owner");
        var taskIds = SeedFive(api);
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenBoardAsync(api, page);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);
            await AssertTheRecorderHearsAPlantAsync(page);

            foreach (var taskId in taskIds)
            {
                api.SendTasksChanged(taskId);
                await page.Clock.RunForAsync(500);
            }

            await page.Clock.RunForAsync(5_500);
            await KeyboardHarness.WaitUntilSaidAsync(page, SummaryCopy(5));

            await Assertions.Expect(page.GetByText(SummaryCopy(5), new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = RefreshLabel, Exact = true })).ToBeVisibleAsync();

            await page.Clock.RunForAsync(6_000);

            var said = await KeyboardHarness.SaidAsync(page);

            Assert.Single(said, sentence => sentence.Contains("changed", StringComparison.Ordinal));
            Assert.DoesNotContain(said, sentence => sentence.Contains("Task 1", StringComparison.Ordinal) || sentence == SummaryCopy(1));
        }
    }

    /// <summary>
    /// The tab's own title edit, echoed back by <c>tasks-changed</c> as the Host sends it to every connection, produces no
    /// summary; the fence is another Task's change afterwards, which is summarised as "1 Task changed".
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - tasks-changed has no route on the client and the Board has no summary")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task The_tabs_own_edit_produces_no_summary()
    {
        var api = OwnerSpace("owner");
        var taskIds = SeedFive(api);
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenBoardAsync(api, page);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);

            await page.Locator($"{Card} button[data-task-id='{taskIds[0]:D}']").ClickAsync();

            var title = page.Locator(Dialog).GetByLabel("Title", new LocatorGetByLabelOptions { Exact = true });

            await title.FillAsync("Renamed in this tab");
            await title.PressAsync("Enter");
            await WaitUntilAsync(() => api.Requests.Any(request => request.Method == "PATCH" && request.Path.EndsWith(taskIds[0].ToString("D"), StringComparison.OrdinalIgnoreCase)), "The title edit was never sent.");
            await page.Keyboard.PressAsync("Escape");

            api.SendTasksChanged(taskIds[0]);
            await page.Clock.RunForAsync(5_500);

            Assert.Equal(0, await page.GetByText(SummaryCopy(1), new PageGetByTextOptions { Exact = true }).CountAsync());

            api.SendTasksChanged(taskIds[1]);
            await page.Clock.RunForAsync(5_500);
            await KeyboardHarness.WaitUntilSaidAsync(page, SummaryCopy(1));

            Assert.Single(await KeyboardHarness.SaidAsync(page), sentence => sentence.Contains("changed", StringComparison.Ordinal));
        }
    }

    private async Task OpenBoardAsync(FakeYelloApi api, IPage page)
    {
        await api.InstallWithSyncAsync(page);
        await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
        await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await WaitUntilAsync(() => api.OpenSyncSockets == 1, "The Board never opened its sync channel.");
    }
}
