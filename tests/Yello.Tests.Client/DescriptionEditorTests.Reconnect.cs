using Microsoft.Playwright;
using Xunit;
using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// The description editor across a disconnection, in a real browser: past a short grace the region says it is
/// disconnected without blocking the field; the unsent text survives a closed panel and is purged by a Space switch; on
/// reconnect it is sent once, without a keystroke, and others' changes arrive; each way reconciliation can fail is stated
/// with the text kept selectable and a Try again; a change the editor cannot apply re-bootstraps it; and the channel
/// detects silence, survives a frame it cannot read, and says <c>absent</c> while the tab is hidden.
/// </summary>
/// <remarks>
/// <para>
/// <b>Time is Playwright's clock</b> (<c>page.Clock</c>, installed before the page loads): the grace, the backoff, the
/// answer deadline, the silence deadline and the 5-minute window are all crossed with <c>RunForAsync</c>. Nothing sleeps.
/// </para>
/// <para>
/// <b>The channel is dropped through the fake</b> (<c>DropSync</c>, <c>KeepSyncDown</c>, the hub's <c>KeepDown</c>), never
/// by a navigation, which would break Playwright's routed socket.
/// </para>
/// <para>
/// <b>The copy</b> is the fixed "Disconnected. Your changes are not yet sent." and, for the rest, the recommended wording,
/// each a constant here so a change of wording is one edit.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string DisconnectedCopy = "Disconnected. Your changes are not yet sent.";

    private const string SentCopy = "Your changes are sent.";

    private const string NotSentCopy = "Your changes could not be sent. Your text is below; copy it to keep it.";

    private const string TryAgain = "Try again";

    private const string DeletedWhileEditingCopy = "This Task was deleted. Your text below was not saved.";

    private const int GraceMilliseconds = 1_500;

    private const int PastTheLongestBackoffMilliseconds = 31_000;

    private const int PastTheWindowMilliseconds = (5 * 60 * 1_000) + 1_000;

    /// <summary>
    /// Down past the grace, the description region says exactly "Disconnected. Your changes are not yet sent.", with no
    /// dialog, no focus move and no change to the field: the person keeps typing, and it renders at once.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AD-11")]
    [Trait("Priority", "P1")]
    public async Task Down_past_the_grace_the_region_says_so_and_typing_continues()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.PressSequentiallyAsync("before");
            await GoDownAsync(api, page);

            await Assertions.Expect(page.Locator($"{Dialog} {Region}").GetByText(DisconnectedCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.True(await editor.EvaluateAsync<bool>("e => e === document.activeElement"), "The banner moved focus.");
            Assert.Equal(0, await page.Locator("[role='alertdialog']").CountAsync());
            Assert.Equal(1, await page.Locator(Dialog).CountAsync());
            Assert.False(await editor.EvaluateAsync<bool>("e => e.disabled || e.readOnly || e.closest('[inert]') !== null"), "The field was blocked while disconnected.");

            await editor.PressSequentiallyAsync(" after");

            await Assertions.Expect(editor).ToHaveValueAsync("before after");
            await AssertNothingSavesAsync(page);
            Assert.Empty(await ForbiddenSignalsAsync(page));
        }
    }

    /// <summary>
    /// The banner is said once, politely, on entering the state, and never again while it lasts; "Your changes are sent." is
    /// said once, and only after the server's answer admitted the resend, never before.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "X-7")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task The_banner_is_said_once_and_sent_is_said_only_after_the_answer()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await page.EvaluateAsync(KeyboardHarness.RecordAnnouncements);

            await GoDownAsync(api, page);
            await KeyboardHarness.WaitUntilSaidAsync(page, DisconnectedCopy);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("unsent");
            await page.Clock.RunForAsync(10_000);

            var held = api.HoldChangesFrameAsync();

            api.KeepSyncDown = false;
            await page.Clock.RunForAsync(PastTheLongestBackoffMilliseconds);
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            Assert.DoesNotContain(SentCopy, await KeyboardHarness.SaidAsync(page));

            api.ReleaseChangesFrame();
            await KeyboardHarness.WaitUntilSaidAsync(page, SentCopy);
            await Assertions.Expect(page.Locator($"{Dialog} {Region}").GetByText(DisconnectedCopy)).ToHaveCountAsync(0);

            var said = await KeyboardHarness.SaidAsync(page);

            Assert.Single(said, sentence => sentence == DisconnectedCopy);
            Assert.Single(said, sentence => sentence == SentCopy);
        }
    }

    /// <summary>
    /// Closing the panel while the channel is down does not hang and does not drop the text: reopening the Task in the same
    /// Space shows it, and on reconnect it is sent once, without a keystroke.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "UX-DR31")]
    [Trait("Priority", "P1")]
    public async Task Closing_the_panel_while_down_keeps_the_text_and_sends_it_once_on_reconnect()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("kept across the panel");

            await page.Keyboard.PressAsync("Escape");
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(Dialog).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached, Timeout = Timeout });

            await page.Locator($"{Card} button[data-task-id='{taskId:D}']").ClickAsync();
            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToHaveValueAsync("kept across the panel", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            api.KeepSyncDown = false;
            await RunUntilAsync(page, () => api.Descriptions.TryGetValue(taskId, out var text) && text == "kept across the panel", "The buffered text was never sent after the reconnect.");
        }
    }

    /// <summary>
    /// A Space switch while the channel is down empties the buffer: after returning to the first Space and reconnecting,
    /// nothing typed before the switch is ever sent.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "UX-DR31")]
    [Trait("Requirement", "AD-7")]
    [Trait("Priority", "P1")]
    public async Task A_Space_switch_while_down_empties_the_buffer_and_nothing_is_sent_after_returning()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Switcher.Add((Harbour, "Harbour Ops"));
        api.Roles[Harbour] = "owner";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("never sent");

            await page.EvaluateAsync("path => Blazor.navigateTo(path)", $"/spaces/{Harbour:D}");
            await page.EvaluateAsync("path => Blazor.navigateTo(path)", ClientBoard());
            await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            api.KeepSyncDown = false;
            await RunUntilAsync(page, () => api.OpenSyncSockets == 1, "The channel never came back.");

            // Past the flush window and the answer deadline: anything the page would resend on connecting has been sent.
            await page.Clock.RunForAsync(11_000);

            Assert.Empty(api.SyncFramesOfType(ChangesFrame));
            Assert.False(api.Descriptions.TryGetValue(taskId, out var stored) && stored.Contains("never sent", StringComparison.Ordinal), "Text typed before the Space switch was sent after it.");
        }
    }

    /// <summary>
    /// Page A drops while B stays; A types while B types; A reconnects. Both pages and the hub hold the same text, with each
    /// typed run exactly once; A received B's run without typing after the reconnect; neither shows a merge prompt, lock or
    /// stale-content warning.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "NFR-4")]
    [Trait("Priority", "P0")]
    public async Task Two_pages_converge_after_one_drops_and_each_typed_run_appears_once()
    {
        var hub = new FakeSyncHub();
        var (first, second, taskId) = TwoPagesOnOneTask();
        var (contextA, pageA) = await surface.OpenAsync(EnglishLocale);
        var (contextB, pageB) = await surface.OpenAsync(EnglishLocale);

        await using (contextA)
        await using (contextB)
        {
            await pageA.Clock.InstallAsync();
            await OpenPanelOnHubAsync(hub, first, pageA, taskId);
            await OpenPanelOnHubAsync(hub, second, pageB, taskId);

            hub.KeepDown(pageA);
            await pageA.Clock.RunForAsync(GraceMilliseconds);

            await pageA.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("typed on A ");
            await pageB.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("typed on B ");
            await WaitUntilAsync(() => hub.TextOf(taskId).Contains("typed on B ", StringComparison.Ordinal), "B's run never reached the hub.");

            hub.BringUp(pageA);
            await RunUntilAsync(pageA, () => hub.TextOf(taskId).Contains("typed on A ", StringComparison.Ordinal), "A's run was never resent.");

            var expected = hub.TextOf(taskId);

            await Assertions.Expect(pageA.Locator($"{Dialog} {Editor}")).ToHaveValueAsync(expected, new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await Assertions.Expect(pageB.Locator($"{Dialog} {Editor}")).ToHaveValueAsync(expected, new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            Assert.Equal(1, Occurrences(expected, "typed on A "));
            Assert.Equal(1, Occurrences(expected, "typed on B "));
            Assert.Empty(await ForbiddenSignalsAsync(pageA));
            Assert.Empty(await ForbiddenSignalsAsync(pageB));
        }
    }

    /// <summary>
    /// When the 5-minute window runs out the region states that the changes could not be sent, the text stays
    /// visible and selectable as text (never inert or disabled), automatic attempts stop, and Try again reconnects and sends
    /// it once, clearing the failure.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "NFR-4")]
    [Trait("Priority", "P0")]
    public async Task The_window_running_out_states_the_failure_keeps_the_text_and_stops_until_Try_again()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("words to keep");

            await page.Clock.RunForAsync(PastTheWindowMilliseconds);

            var region = page.Locator($"{Dialog} {Region}");

            await Assertions.Expect(region.GetByText(NotSentCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await AssertTheTextIsKeptAsync(region, "words to keep");

            var attempts = api.SyncUrls.Count;

            await page.Clock.RunForAsync(120_000);

            Assert.Equal(attempts, api.SyncUrls.Count);

            api.KeepSyncDown = false;
            await region.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = TryAgain, Exact = true }).ClickAsync();
            await RunUntilAsync(page, () => api.Descriptions.TryGetValue(taskId, out var text) && text == "words to keep", "Try again never sent the text.");
            await Assertions.Expect(region.GetByText(NotSentCopy)).ToHaveCountAsync(0);
        }
    }

    /// <summary>
    /// A rejoin refused at the 10-editor bound (filled during the gap) enters the failure state with the bound stated,
    /// keeps the text, and sends nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Priority", "P0")]
    public async Task A_rejoin_refused_at_the_bound_states_the_failure_and_keeps_the_text()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("at the bound");

            api.RefuseTheNextJoinAtTheBound = true;
            api.KeepSyncDown = false;

            var region = page.Locator($"{Dialog} {Region}");

            await RunUntilVisibleAsync(page, region.GetByText(NotSentCopy, new LocatorGetByTextOptions { Exact = true }));
            await Assertions.Expect(region.GetByText(BoundCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
            await AssertTheTextIsKeptAsync(region, "at the bound");

            Assert.False(api.Descriptions.TryGetValue(taskId, out var stored) && stored.Contains("at the bound", StringComparison.Ordinal), "Text was sent after the rejoin was refused.");
        }
    }

    /// <summary>
    /// A Task deleted during the gap: the rejoin's <c>refused not-available</c> shows the existing deleted state, with the
    /// replica's text, unsent changes included, kept as text. Nothing is withdrawn first.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "FR-17")]
    [Trait("Priority", "P0")]
    public async Task A_Task_deleted_during_the_gap_shows_the_deleted_state_with_the_unsent_text()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "stored. ";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToHaveValueAsync("stored. ", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressAsync("End");
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("unsent");

            api.RefuseTheNextJoinAsNotAvailable = true;
            api.KeepSyncDown = false;

            var region = page.Locator($"{Dialog} {Region}");

            await RunUntilVisibleAsync(page, region.GetByText(DeletedWhileEditingCopy, new LocatorGetByTextOptions { Exact = true }));
            await AssertTheTextIsKeptAsync(region, "stored. unsent");
        }
    }

    /// <summary>
    /// A buffered change refused after the reconnect (strict admission) is not discarded silently: the region states the
    /// failure and keeps the text as it was before the withdrawal.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-11")]
    [Trait("Priority", "P0")]
    public async Task A_buffered_change_refused_after_the_reconnect_keeps_the_text_in_the_failure_state()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("refused on resend");

            api.RefuseEveryChangeInTheNextBatch = true;
            api.KeepSyncDown = false;

            var region = page.Locator($"{Dialog} {Region}");

            await RunUntilVisibleAsync(page, region.GetByText(NotSentCopy, new LocatorGetByTextOptions { Exact = true }));
            await AssertTheTextIsKeptAsync(region, "refused on resend");

            // Another reconnect must not rejoin the failed session and rebuild it over the text the person was told to copy.
            api.DropSync();
            await page.Clock.RunForAsync(PastTheLongestBackoffMilliseconds);
            await RunUntilAsync(page, () => api.OpenSyncSockets == 1, "The channel never came back.");
            await page.Clock.RunForAsync(GraceMilliseconds);

            await Assertions.Expect(region.GetByText(NotSentCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
            await AssertTheTextIsKeptAsync(region, "refused on resend");
        }
    }

    /// <summary>
    /// A failure that trying again cannot mend is let go once the panel that showed it closes: reopening the Task gives a
    /// fresh editor on the stored description, not the frozen failure.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "UX-DR31")]
    [Trait("Priority", "P1")]
    public async Task A_failure_that_cannot_be_retried_is_let_go_when_its_panel_closes()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("refused on resend");

            api.RefuseEveryChangeInTheNextBatch = true;
            api.KeepSyncDown = false;

            var region = page.Locator($"{Dialog} {Region}");

            await RunUntilVisibleAsync(page, region.GetByText(NotSentCopy, new LocatorGetByTextOptions { Exact = true }));

            // The field is gone with the failure, so focus is put back inside the panel for its Esc.
            await page.Locator($"{Dialog} {Region} h3").FocusAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(Dialog).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached, Timeout = Timeout });

            await page.Locator($"{Card} button[data-task-id='{taskId:D}']").ClickAsync();

            var reopened = page.Locator($"{Dialog} {Region}");

            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await Assertions.Expect(reopened.GetByText(NotSentCopy)).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToHaveValueAsync(string.Empty);
        }
    }

    /// <summary>
    /// A change the editor cannot apply re-bootstraps the editor from the server's state, and its own pending text is
    /// re-applied: the page and the hub converge with the pending text once.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-12")]
    [Trait("Priority", "P0")]
    public async Task A_change_the_editor_cannot_apply_re_bootstraps_it_and_keeps_its_pending_text()
    {
        var hub = new FakeSyncHub();
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelOnHubAsync(hub, api, page, taskId);

            hub.HoldEveryChangesFrame = true;

            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("mine");
            await hub.ChangesFrameHeld.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            hub.RelayACorruptChange(taskId, "theirs ");
            hub.HoldEveryChangesFrame = false;

            await WaitUntilAsync(() => Occurrences(hub.TextOf(taskId), "mine") == 1 && hub.TextOf(taskId).Contains("theirs ", StringComparison.Ordinal), "The hub never held both the pending text and the unrelayed change.");
            await Assertions.Expect(page.Locator($"{Dialog} {Editor}")).ToHaveValueAsync(hub.TextOf(taskId), new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
        }
    }

    /// <summary>
    /// A removal during the reconnect (<c>4403 access-ended</c>) ends the channel: nothing is resent, the access-ended banner
    /// shows the text typed while away <c>readonly</c>, and it is not the reconciliation failure, nor "sent".
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P0")]
    public async Task Access_ending_during_the_reconnect_resends_nothing_and_is_not_the_failure_state()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("after the removal");

            var region = page.Locator($"{Dialog} {Region}");

            await Assertions.Expect(region.GetByText(DisconnectedCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

            var attempts = api.SyncUrls.Count;

            api.CloseTheNextSocket = (SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);
            api.KeepSyncDown = false;
            await RunUntilAsync(page, () => api.SyncUrls.Count > attempts, "The page never tried to reconnect.");
            await page.Clock.RunForAsync(PastTheLongestBackoffMilliseconds);

            Assert.Equal(attempts + 1, api.SyncUrls.Count);
            Assert.Empty(api.SyncFramesOfType(ChangesFrame));
            await Assertions.Expect(Banner(page)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.Contains("after the removal", await page.Locator(Retained).InputValueAsync(), StringComparison.Ordinal);
            Assert.Equal(0, await page.GetByText(NotSentCopy).CountAsync());
            Assert.Equal(0, await page.GetByText(SentCopy).CountAsync());
        }
    }

    /// <summary>
    /// A batch that gets no answer while connected is treated as a lost connection at the answer deadline: the page
    /// reconnects, rejoins and resends it, and it is stored once. No retry timer sends it on the same socket.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task An_unanswered_batch_is_resent_by_the_reconnect_and_stored_once()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            var held = api.HoldChangesFrameAsync();

            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("unanswered");
            await page.Clock.RunForAsync(500);
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            await page.Clock.RunForAsync(10_500);
            await RunUntilAsync(page, () => api.SyncUrls.Count == 2 && api.SyncFramesOfType(SyncFrameTypes.Join).Count == 2, "The unanswered batch never ended the connection.");
            await RunUntilAsync(page, () => api.Descriptions.TryGetValue(taskId, out var text) && text == "unanswered", "The reconnect never resent the batch.");

            Assert.Equal(2, api.SyncFramesOfType(ChangesFrame).Count);
        }
    }

    /// <summary>
    /// With a Task open, a <c>ping</c> that gets nothing back within the 8 s silence deadline closes the socket and the page
    /// reconnects; the browser's own socket has no keep-alive to notice.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "NFR-3")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task Silence_past_the_deadline_after_a_ping_closes_and_reconnects()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            api.AnswerPings = false;

            await page.Clock.RunForAsync(12_000);
            await RunUntilAsync(page, () => api.SyncUrls.Count == 2, "Silence after a ping never ended the connection.");

            Assert.Equal(1, api.OpenSyncSockets);
        }
    }

    /// <summary>
    /// When the tab is hidden it says <c>absent</c> for the open Task, and when it is visible again it says <c>present</c>,
    /// driven by <c>visibilitychange</c>; a hidden tab is not "here".
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P2")]
    public async Task A_hidden_tab_says_absent_and_says_present_again_when_visible()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await WaitUntilAsync(() => PresenceFramesNaming(api, SyncFrameTypes.Present, taskId) == 1, "Opening the panel sent no present.");

            await SetVisibilityAsync(page, hidden: true);
            await WaitUntilAsync(() => PresenceFramesNaming(api, SyncFrameTypes.Absent, taskId) == 1, "Hiding the tab sent no absent.");

            await SetVisibilityAsync(page, hidden: false);
            await WaitUntilAsync(() => PresenceFramesNaming(api, SyncFrameTypes.Present, taskId) == 2, "Showing the tab again sent no present.");
        }
    }

    /// <summary>
    /// A frame that is JSON but not an object is skipped: the reconnect loop survives it, so a later <c>restarting</c> close
    /// is followed by a reconnect and a rejoin.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P2")]
    public async Task A_frame_that_is_not_an_object_is_skipped_and_the_reconnect_loop_survives()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            api.SendRawSync("[]");
            api.SendRawSync("42");
            api.CloseSync(SyncCloseReasons.RestartingCode, SyncCloseReasons.Restarting);

            await WaitUntilAsync(() => api.SyncFramesOfType(SyncFrameTypes.Join).Count == 2, "The reconnect loop did not survive a frame that is not an object.");
        }
    }

    /// <summary>
    /// Drops the channel and keeps it down, then runs the clock past the grace.
    /// </summary>
    private static async Task GoDownAsync(FakeYelloApi api, IPage page)
    {
        api.KeepSyncDown = true;
        api.DropSync();
        await page.Clock.RunForAsync(GraceMilliseconds);
    }

    /// <summary>
    /// Runs the page's clock in steps until <paramref name="condition"/> holds, with a deadline in real time: the backoff
    /// and the flush window only move when the clock does.
    /// </summary>
    private static async Task RunUntilAsync(IPage page, Func<bool> condition, string because)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(Timeout);

        while (!condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, because);
            await page.Clock.RunForAsync(1_000);
        }
    }

    private static async Task RunUntilVisibleAsync(IPage page, ILocator locator)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(Timeout);

        while (!await locator.IsVisibleAsync())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"Never visible: {locator}");
            await page.Clock.RunForAsync(1_000);
        }
    }

    /// <summary>
    /// The person's text is in the region as text they can select and copy: visible, not inert, not disabled, and not
    /// excluded from selection.
    /// </summary>
    private static async Task AssertTheTextIsKeptAsync(ILocator region, string text)
    {
        var holder = region.GetByText(text).Or(region.Locator("textarea")).First;

        await Assertions.Expect(holder).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

        var shown = await holder.EvaluateAsync<string>("e => e.value ?? e.textContent");

        Assert.Contains(text, shown, StringComparison.Ordinal);
        Assert.False(await holder.EvaluateAsync<bool>("e => e.disabled === true || e.closest('[inert]') !== null || getComputedStyle(e).userSelect === 'none'"), "The kept text cannot be selected.");
    }

    private static Task SetVisibilityAsync(IPage page, bool hidden) =>
        page.EvaluateAsync(
            "hidden => { Object.defineProperty(document, 'visibilityState', { value: hidden ? 'hidden' : 'visible', configurable: true }); Object.defineProperty(document, 'hidden', { value: hidden, configurable: true }); document.dispatchEvent(new Event('visibilitychange')); }",
            hidden);

    private static int Occurrences(string text, string run)
    {
        var count = 0;

        for (var at = text.IndexOf(run, StringComparison.Ordinal); at >= 0; at = text.IndexOf(run, at + run.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
