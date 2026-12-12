using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit;
using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// Who else is here, in a real browser: the panel header shows a dot and a count (you included) with display names and
/// initials only, and nothing when nobody else is present; an unknown MembershipId re-reads the assignees once; cards show
/// Presence visually and never speak; the open Task's settled count is announced politely after a 5 s debounce, never while
/// the person types and never for another Task; and the channel says <c>present</c> on open, <c>absent</c> on close, again
/// after a reconnect, and pings every 3 s while present.
/// </summary>
/// <remarks>
/// <para>
/// <b>The copy is the story's recommendation (Q5 a)</b>: the count "{n} here", the announcement "{n} people here" and "Only
/// you here". If <c>ClientCopy.resx</c> words it otherwise, correct the constants here and record it.
/// </para>
/// <para>
/// <b>Time is Playwright's clock</b> (<c>page.Clock</c>, installed before the page loads, as <c>RoleDropTests</c> does):
/// <c>RunForAsync</c> drives the debounce and the heartbeat. Nothing sleeps.
/// </para>
/// <para>
/// <b>The announcement recorder is installed after the panel opens</b>, because it observes the polite regions present when
/// it is installed, and the Presence region lives in the panel.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string Indicator = ".presence-indicator";

    private const string IndicatorDot = ".presence-indicator__dot";

    private const string PresenceAvatar = ".presence-indicator .assignee-avatar";

    private static readonly Regex EmailShaped = new(@"[^\s@]+@[^\s@]+\.[^\s@]+", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static string CountCopy(int n) => $"{n} here";

    private static string AnnouncedCopy(int n) => n == 1 ? "Only you here" : $"{n} people here";

    /// <summary>
    /// Two pages on one Task through the hub: the first, alone, shows no indicator (no empty dot, no "0" or "1"); once the
    /// second opens the Task, each panel shows the dot (hidden from assistive technology) and "2 here", and the other
    /// person's avatar named by their display name. No email-shaped text is in either panel or in anything said, a detector
    /// first proved against a planted address.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - no Presence indicator in the panel header yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Requirement", "UX-DR34")]
    [Trait("Priority", "P1")]
    public async Task Two_pages_on_one_Task_each_show_the_dot_the_count_and_the_other_persons_name_and_no_email()
    {
        var hub = new FakeSyncHub();
        var (first, second, taskId) = TwoPagesOnOneTask();
        var (ana, ben) = (Guid.NewGuid(), Guid.NewGuid());

        foreach (var api in new[] { first, second })
        {
            api.SpaceAssignees[Northwind] = [(ana, "Ana Lima"), (ben, "Ben Ode")];
        }

        var (contextA, pageA) = await surface.OpenAsync(EnglishLocale);
        var (contextB, pageB) = await surface.OpenAsync(EnglishLocale);

        await using (contextA)
        await using (contextB)
        {
            await OpenPanelOnHubAsync(hub, first, pageA, taskId, ana);

            Assert.Equal(0, await pageA.Locator($"{Dialog} {Indicator}").CountAsync());

            await OpenPanelOnHubAsync(hub, second, pageB, taskId, ben);

            foreach (var (page, other) in new[] { (pageA, "Ben Ode"), (pageB, "Ana Lima") })
            {
                var indicator = page.Locator($"{Dialog} {Indicator}");

                await Assertions.Expect(indicator).ToContainTextAsync(CountCopy(2), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
                await Assertions.Expect(indicator.Locator(IndicatorDot)).ToHaveAttributeAsync("aria-hidden", "true");
                await Assertions.Expect(page.Locator(Dialog).GetByRole(AriaRole.Img, new LocatorGetByRoleOptions { Name = other, Exact = true })).ToBeVisibleAsync();
                Assert.DoesNotContain("Assigned to", await indicator.InnerHTMLAsync(), StringComparison.Ordinal);
            }

            await AssertTheEmailDetectorSeesAPlantAsync(pageA);

            Assert.Empty(await EmailsInPanelAndSaidAsync(pageA));
            Assert.Empty(await EmailsInPanelAndSaidAsync(pageB));
        }
    }

    /// <summary>
    /// A MembershipId the page's assignee map does not hold (someone who joined after the Board loaded) is counted at once and
    /// shown with no avatar, triggers exactly one re-read of the assignees, and never falls back to an id or an address.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - no Presence store or assignee re-read yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "UX-DR34")]
    [Trait("Priority", "P1")]
    public async Task An_unknown_MembershipId_is_counted_and_re_reads_the_assignees_once()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (known, unknown) = (Guid.NewGuid(), Guid.NewGuid());

        api.SpaceAssignees[Northwind] = [(known, "Nadia Okafor")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var reads = api.CandidateReads().Count;
            var indicator = page.Locator($"{Dialog} {Indicator}");

            api.SendPresence(taskId, unknown);
            await Assertions.Expect(indicator).ToContainTextAsync(CountCopy(2), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            await WaitUntilAsync(() => api.CandidateReads().Count == reads + 1, "The unknown Membership never re-read the assignees.");

            Assert.Equal(0, await page.Locator($"{Dialog} {PresenceAvatar}").CountAsync());
            Assert.DoesNotContain(unknown.ToString("D"), await indicator.InnerHTMLAsync(), StringComparison.OrdinalIgnoreCase);

            // The fence: a later frame naming a known person renders, so the unknown one had its chance to read again.
            api.SendPresence(taskId, unknown, known);
            await Assertions.Expect(page.Locator(Dialog).GetByRole(AriaRole.Img, new LocatorGetByRoleOptions { Name = "Nadia Okafor", Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

            Assert.Equal(reads + 1, api.CandidateReads().Count);
        }
    }

    /// <summary>
    /// Presence changes on five cards in a burst: each card shows the dot and its count in the meta row, and nothing is said,
    /// even after the debounce would have run. The recorder is first proved against a planted announcement. Card announcements
    /// would scale with the Board, not with the ten-editor bound.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - cards show no Presence yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task Cards_show_Presence_visually_and_a_burst_says_nothing()
    {
        var api = OwnerSpace("owner");
        var taskIds = SeedFive(api);
        var someone = Guid.NewGuid();

        api.SpaceAssignees[Northwind] = [(someone, "Nadia Okafor")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await api.InstallWithSyncAsync(page);
            await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
            await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
            await WaitUntilAsync(() => api.OpenSyncSockets == 1, "The Board never opened its sync channel.");

            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);
            await AssertTheRecorderHearsAPlantAsync(page);

            foreach (var taskId in taskIds)
            {
                api.SendPresence(taskId, someone);
            }

            foreach (var taskId in taskIds)
            {
                var meta = page.Locator($"{Card}:has(button[data-task-id='{taskId:D}']) .task-card__meta");

                await Assertions.Expect(meta.Locator(Indicator)).ToContainTextAsync(CountCopy(1), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            }

            await page.Clock.RunForAsync(6_000);

            Assert.Empty(await KeyboardHarness.SaidAsync(page));
        }
    }

    /// <summary>
    /// Five arrivals and departures on the open Task within the 5 s debounce produce one utterance, of the settled count;
    /// nothing more is said once it has settled.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - no Presence announcement or debounce yet")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Priority", "P1")]
    public async Task Five_changes_within_the_debounce_say_the_settled_count_once()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (nadia, ravi) = (Guid.NewGuid(), Guid.NewGuid());

        api.SpaceAssignees[Northwind] = [(nadia, "Nadia Okafor"), (ravi, "Ravi Shah")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);

            api.SendPresence(taskId, nadia);
            api.SendPresence(taskId, nadia, ravi);
            api.SendPresence(taskId, ravi);
            api.SendPresence(taskId);
            api.SendPresence(taskId, nadia, ravi);

            await Assertions.Expect(page.Locator($"{Dialog} {Indicator}")).ToContainTextAsync(CountCopy(3), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            await page.Clock.RunForAsync(5_500);
            await KeyboardHarness.WaitUntilSaidAsync(page, AnnouncedCopy(3));
            await page.Clock.RunForAsync(6_000);

            Assert.Equal([AnnouncedCopy(3)], (await KeyboardHarness.SaidAsync(page)).Where(said => said.Contains("here", StringComparison.Ordinal)));
        }
    }

    /// <summary>
    /// An arrival while the person typed in the description within the last 2 s is not announced, and that count becomes the
    /// baseline, so it is never said late; the indicator still shows it. The fence: once typing has stopped, the next settled
    /// change is said, so the announcer was working all along.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - no typing suppression of the Presence announcement yet")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Priority", "P1")]
    public async Task An_arrival_while_typing_is_shown_and_never_said()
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

            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("typing");
            api.SendPresence(taskId, nadia);

            await Assertions.Expect(page.Locator($"{Dialog} {Indicator}")).ToContainTextAsync(CountCopy(2), new LocatorAssertionsToContainTextOptions { Timeout = Timeout });
            await page.Clock.RunForAsync(5_500);

            api.SendPresence(taskId);
            await page.Clock.RunForAsync(5_500);
            await KeyboardHarness.WaitUntilSaidAsync(page, AnnouncedCopy(1));

            Assert.DoesNotContain(AnnouncedCopy(2), await KeyboardHarness.SaidAsync(page));
        }
    }

    /// <summary>
    /// An arrival on another Task's card, while a panel is open, is not announced; the fence is an arrival on the open Task,
    /// which is, and is the only thing said.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - no Presence announcement yet")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task An_arrival_on_another_Task_is_never_announced()
    {
        var api = OwnerSpace("owner");
        var taskIds = SeedFive(api);
        var nadia = Guid.NewGuid();

        api.SpaceAssignees[Northwind] = [(nadia, "Nadia Okafor")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskIds[0]);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);

            api.SendPresence(taskIds[1], nadia);
            await page.Clock.RunForAsync(5_500);

            api.SendPresence(taskIds[0], nadia);
            await page.Clock.RunForAsync(5_500);
            await KeyboardHarness.WaitUntilSaidAsync(page, AnnouncedCopy(2));

            Assert.Equal([AnnouncedCopy(2)], (await KeyboardHarness.SaidAsync(page)).Where(said => said.Contains("here", StringComparison.Ordinal)));
        }
    }

    /// <summary>
    /// The channel carries the tab's Presence: <c>present</c> naming the Task when the panel opens, the same <c>present</c>
    /// again on the new socket after a reconnect, and <c>absent</c> when the panel closes.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - the client sends no present or absent yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task The_page_says_present_on_open_again_after_a_reconnect_and_absent_on_close()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await WaitUntilAsync(() => PresenceFramesNaming(api, "present", taskId) == 1, "Opening the panel sent no present.");

            api.CloseSync(SyncCloseReasons.RestartingCode, SyncCloseReasons.Restarting);
            await WaitUntilAsync(() => api.SyncUrls.Count == 2 && PresenceFramesNaming(api, "present", taskId) == 2, "The reconnected channel did not say present again.");

            await page.Keyboard.PressAsync("Escape");
            await page.Locator(Dialog).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached, Timeout = Timeout });
            await WaitUntilAsync(() => PresenceFramesNaming(api, "absent", taskId) == 1, "Closing the panel sent no absent.");
        }
    }

    /// <summary>
    /// While the tab is present on a Task the heartbeat pings every 3 s; with no Task open it is back to every 30 s, so a
    /// silent drop is noticed within the Presence bound and a quiet Board costs no more than before.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - the heartbeat does not quicken while present yet")]
    [Trait("Requirement", "NFR-3")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task The_heartbeat_pings_every_three_seconds_only_while_a_Task_is_open()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            var before = api.SyncFramesOfType(SyncFrameTypes.Ping).Count;

            await page.Clock.RunForAsync(9_500);
            await WaitUntilAsync(() => api.SyncFramesOfType(SyncFrameTypes.Ping).Count >= before + 3, "The heartbeat did not ping every 3 s while the Task was open.");

            await page.Keyboard.PressAsync("Escape");
            await page.Locator(Dialog).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached, Timeout = Timeout });

            var closed = api.SyncFramesOfType(SyncFrameTypes.Ping).Count;

            await page.Clock.RunForAsync(29_000);
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.True(api.SyncFramesOfType(SyncFrameTypes.Ping).Count <= closed + 1, "The heartbeat kept the 3 s pace with no Task open.");
        }
    }

    private static int PresenceFramesNaming(FakeYelloApi api, string type, Guid taskId) =>
        api.SyncFramesOfType(type).Count(frame => frame.Contains(taskId.ToString("D"), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Five Tasks in the first column of one Board; answers their ids in order.
    /// </summary>
    private static List<Guid> SeedFive(FakeYelloApi api)
    {
        var columns = StatusNames.Select(status => new FakeColumn(Guid.NewGuid(), status, 0, [])).ToList();
        var tasks = Enumerable.Range(0, 5).Select(index => new FakeTask(Guid.NewGuid(), $"Task {index + 1}", columns[0].StatusId, $"a0000{index}", DateTimeOffset.UtcNow)).ToList();

        columns[0].Tasks.AddRange(tasks);
        columns[0].Total += tasks.Count;
        api.Boards[(Northwind, Atlas)] = new FakeBoard(new FakeBoardProject(Atlas, "Atlas"), columns);
        api.Projects[Northwind] = [new FakeProject(Atlas, "Atlas", DateTimeOffset.UtcNow)];

        return [.. tasks.Select(task => task.Id)];
    }

    private static async Task<List<string>> EmailsInPanelAndSaidAsync(IPage page)
    {
        var text = await page.Locator(Dialog).First.InnerTextAsync();
        var labels = await page.Locator($"{Dialog} [aria-label]").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('aria-label'))");
        var said = await page.EvaluateAsync<string[]>("() => window.__said ?? []");

        return [.. new[] { text }.Concat(labels).Concat(said).SelectMany(value => EmailShaped.Matches(value).Select(match => match.Value))];
    }

    private static async Task AssertTheEmailDetectorSeesAPlantAsync(IPage page)
    {
        await page.Locator(Dialog).First.EvaluateAsync(
            "panel => { const plant = document.createElement('span'); plant.id = 'planted-email'; plant.textContent = 'ben.ode@example.test'; panel.append(plant); }");

        try
        {
            Assert.Contains("ben.ode@example.test", await EmailsInPanelAndSaidAsync(page));
        }
        finally
        {
            await page.EvaluateAsync("() => document.getElementById('planted-email')?.remove()");
        }
    }

    private static async Task AssertTheRecorderHearsAPlantAsync(IPage page)
    {
        await page.EvaluateAsync("() => { const region = document.querySelector('[aria-live=\"polite\"]'); region.dataset.planted = region.textContent; region.textContent = 'planted announcement'; }");

        try
        {
            await KeyboardHarness.WaitUntilSaidAsync(page, "planted announcement");
        }
        finally
        {
            await page.EvaluateAsync("() => { const region = document.querySelector('[aria-live=\"polite\"][data-planted]'); if (region) { region.textContent = region.dataset.planted; delete region.dataset.planted; } window.__said = []; }");
        }
    }

    private async Task OpenPanelOnHubAsync(FakeSyncHub hub, FakeYelloApi api, IPage page, Guid taskId, Guid membershipId)
    {
        await api.InstallAsync(page);
        await hub.ConnectAsync(api, page, membershipId);
        await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
        await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await page.Locator($"{Card} button[data-task-id='{taskId:D}']").ClickAsync();
        await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
    }
}
