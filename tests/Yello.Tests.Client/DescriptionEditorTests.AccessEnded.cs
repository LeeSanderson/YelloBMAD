using Microsoft.Playwright;
using Xunit;
using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// Access ending while the description is open, in a real browser: a <c>4403</c> close purges the Space before it announces,
/// then shows "Access ended." in a focused alert with the person's own unsent text kept in a <c>readonly</c> field that is
/// selectable and copyable and edged in the revoked colour; nothing more is ever sent. A <c>4401</c> is the Session's end,
/// not this. A removal learned while disconnected (the upgrade refused, the Space read <c>404</c>) ends the same way and
/// never as the reconciliation failure.
/// </summary>
/// <remarks>
/// <para>
/// <b>Locator assumptions</b> (correct here first if the markup differs, and record it in the Debug Log): the banner is the
/// one <c>[role='alert']</c> whose text starts "Access ended."; the retained text is a
/// <c>textarea.description-editor[readonly]</c>; dismissal is a button named "Dismiss". The copy is Q4's recommended
/// wording, each a constant here, so a change of wording is one edit.
/// </para>
/// <para>
/// <b>Who closes the socket.</b> One page: <c>api.CloseSync</c>; a burst followed by the close: the hub's <c>Close</c>, which
/// queues the close behind every frame already sent. Never a navigation.
/// </para>
/// <para>
/// <b>Unsent, not unadmitted by accident.</b> The typed text is kept out of the Space by holding the <c>changes</c> frame
/// (<c>HoldChangesFrameAsync</c>, the hub's <c>HoldEveryChangesFrame</c>), so it is in flight or pending when access ends.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string AccessEndedCopy = "Access ended.";

    private const string NotSavedCopy = "Your text below was not saved.";

    private const string DismissLabel = "Dismiss";

    private const string SessionEndedCopy = "Your Session ended. Sign in to continue.";

    private const string Retained = "textarea.description-editor[readonly]";

    /// <summary>
    /// Records, in <c>window.__heard</c>, each new non-empty text a live region or alert takes (<c>alert:</c> or
    /// <c>polite:</c>), including regions inserted later; and, in <c>window.__afterBanner</c>, the page's whole text at every
    /// mutation once the "Access ended." banner exists, so a later render that discloses the Space is caught.
    /// </summary>
    private const string RecordWhatFollowsTheBanner =
        """
        () => {
            window.__heard = [];
            window.__afterBanner = [];
            const last = new WeakMap();
            const live = '[aria-live], [role="status"], [role="alert"]';
            const read = () => {
                for (const region of document.querySelectorAll(live)) {
                    const text = region.textContent.trim();
                    if (text && last.get(region) !== text) {
                        const kind = region.getAttribute('role') === 'alert' || region.getAttribute('aria-live') === 'assertive' ? 'alert:' : 'polite:';
                        window.__heard.push(kind + text);
                    }
                    last.set(region, text);
                }
                const banner = [...document.querySelectorAll('[role="alert"]')].some(a => a.textContent.trim().startsWith('Access ended.'));
                if (banner) {
                    const values = [...document.querySelectorAll('textarea, input')].map(e => e.value).join(' ');
                    window.__afterBanner.push(document.body.innerText + ' ' + values);
                }
            };
            new MutationObserver(read).observe(document.body, { childList: true, characterData: true, subtree: true, attributes: true });
            read();
        }
        """;

    /// <summary>
    /// The fake closes <c>4403</c> while the person is mid-sentence (field focused, one batch in flight, more typed behind
    /// it). With no input, the banner appears focused and the person's own unsent text is shown <c>readonly</c>, without the
    /// text others wrote; no further <c>changes</c> frame is sent and no socket is opened again.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1/AC3 - a 4403 only sets SyncStatus.Ended; nothing purges, announces or keeps the text readonly")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "FR-14")]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "UX-DR30")]
    [Trait("Priority", "P0")]
    public async Task Removal_mid_sentence_shows_the_banner_and_the_unsent_text_readonly_and_sends_nothing_more()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "written by others. ";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync("written by others. ", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await editor.PressAsync("End");
            await TypeInFlightAsync(api, page, editor, "mid-sentence");
            await editor.PressSequentiallyAsync(" still typing");

            var (changesSent, socketsOpened) = (api.SyncFramesOfType(ChangesFrame).Count, api.SyncUrls.Count);

            api.CloseSync(SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

            var banner = Banner(page);

            await Assertions.Expect(banner).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await Assertions.Expect(banner).ToBeFocusedAsync();

            var kept = await page.Locator(Retained).InputValueAsync();

            Assert.Contains("mid-sentence", kept, StringComparison.Ordinal);
            Assert.Contains("still typing", kept, StringComparison.Ordinal);
            Assert.DoesNotContain("written by others", kept, StringComparison.Ordinal);

            await page.Clock.RunForAsync(PastTheLongestBackoffMilliseconds);

            Assert.Equal(changesSent, api.SyncFramesOfType(ChangesFrame).Count);
            Assert.Equal(socketsOpened, api.SyncUrls.Count);
            Assert.False(api.Descriptions[taskId].Contains("still typing", StringComparison.Ordinal), "Unsent text reached the Space.");
        }
    }

    /// <summary>
    /// Purge before announce: another person's <c>presence</c> and an <c>arrived</c> change are sent, then <c>4403</c>, in one
    /// burst. No rendered state after the banner holds the other person's name, the count or the arrived text, and nothing
    /// said after "Access ended." carries them. The recorder is first proved against a plant.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC2 - no invalidation path: queued frames are still dispatched and nothing is purged before an announcement")]
    [Trait("Requirement", "UX-DR30")]
    [Trait("Requirement", "UX-DR31")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P0")]
    public async Task A_burst_ending_in_4403_discloses_nothing_of_the_Space_after_the_banner()
    {
        var hub = new FakeSyncHub();
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (ana, ben) = (Guid.NewGuid(), Guid.NewGuid());

        api.SpaceAssignees[Northwind] = [(ana, "Ana Lima"), (ben, "Ben Ode")];

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelOnHubAsync(hub, api, page, taskId, ana);

            hub.HoldEveryChangesFrame = true;
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("my own words");
            await hub.ChangesFrameHeld.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
            await page.EvaluateAsync(RecordWhatFollowsTheBanner);

            hub.PresentElsewhere(taskId, ben);
            hub.Insert(taskId, 0, "arrived from Ben ");
            hub.Close(page, SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

            await Assertions.Expect(Banner(page)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await page.Locator(Retained).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            var heard = await page.EvaluateAsync<string[]>("() => window.__heard");
            var afterBanner = await page.EvaluateAsync<string[]>("() => window.__afterBanner");
            var said = heard.SkipWhile(sentence => !sentence.Contains(AccessEndedCopy, StringComparison.Ordinal)).Skip(1).ToList();

            Assert.NotEmpty(afterBanner);
            Assert.All(afterBanner, state => Assert.DoesNotContain("Ben Ode", state, StringComparison.Ordinal));
            Assert.All(afterBanner, state => Assert.DoesNotContain(CountCopy(2), state, StringComparison.Ordinal));
            Assert.All(afterBanner, state => Assert.DoesNotContain("arrived from Ben", state, StringComparison.Ordinal));
            Assert.All(said, sentence => Assert.DoesNotContain("Ben Ode", sentence, StringComparison.Ordinal));
            Assert.All(said, sentence => Assert.DoesNotContain(AnnouncedCopy(2), sentence, StringComparison.Ordinal));
            Assert.Contains("my own words", await page.Locator(Retained).InputValueAsync(), StringComparison.Ordinal);

            // The recorder's oracle: a name rendered after the banner is caught.
            await page.EvaluateAsync("() => { const plant = document.createElement('span'); plant.textContent = 'Ben Ode'; document.body.append(plant); }");
            await page.WaitForFunctionAsync("() => window.__afterBanner.some(state => state.includes('Ben Ode'))", null, new PageWaitForFunctionOptions { Timeout = Timeout });
        }
    }

    /// <summary>
    /// The revoked field (X-10) is focusable by keyboard and selectable and copyable (select-all selects exactly the kept
    /// text); it carries no <c>inert</c> or <c>disabled</c>, on itself or an ancestor; its border is the revoked edge, its
    /// text muted, its ground the page ground, in both themes.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - no readonly description field or description-editor-readonly style exists yet")]
    [Trait("Requirement", "UX-DR10")]
    [Trait("Requirement", "NFR-9")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P1")]
    public async Task The_revoked_field_is_readonly_selectable_copyable_and_edged_in_the_revoked_colour_in_both_themes()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await TypeInFlightAsync(api, page, page.Locator($"{Dialog} {Editor}"), "keep me");

            api.CloseSync(SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

            var field = page.Locator(Retained);

            await field.WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
            await field.FocusAsync();
            await Assertions.Expect(field).ToBeFocusedAsync();

            Assert.True(await field.EvaluateAsync<int>("e => e.tabIndex") >= 0, "The kept text is not in the tab order.");
            Assert.False(await field.EvaluateAsync<bool>("e => e.disabled || e.hasAttribute('inert') || e.closest('[inert]') !== null"), "The kept text is inert or disabled.");

            await page.Keyboard.PressAsync("Control+A");

            Assert.Equal(
                await field.InputValueAsync(),
                await field.EvaluateAsync<string>("e => e.value.substring(e.selectionStart, e.selectionEnd)"));

            foreach (var scheme in new[] { ColorScheme.Dark, ColorScheme.Light })
            {
                await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = scheme });

                Assert.Equal(await TokenColourAsync(page, "--revoked-edge", "color"), await field.EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor"));
                Assert.Equal(await TokenColourAsync(page, "--text-muted", "color"), await field.EvaluateAsync<string>("e => getComputedStyle(e).color"));
                Assert.Equal(await TokenColourAsync(page, "--surface-page"), await field.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor"));
            }
        }
    }

    /// <summary>
    /// The banner (X-7) is a focused <c>role="alert"</c> with <c>tabindex="-1"</c>, says "Access ended." and, with text kept,
    /// "Your text below was not saved."; it is announced assertively once, persists, and precedes the kept field in reading
    /// order. Dismiss removes the banner and leaves the field; no Space name is in the banner or the context bar.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - no access-ended banner exists; ClientCopy holds no \"Access ended.\"")]
    [Trait("Requirement", "X-7")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "UX-DR39")]
    [Trait("Priority", "P1")]
    public async Task The_banner_is_focused_announced_once_persists_and_Dismiss_leaves_the_kept_text()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await TypeInFlightAsync(api, page, page.Locator($"{Dialog} {Editor}"), "kept after dismissal");
            await page.EvaluateAsync(RecordWhatFollowsTheBanner);

            api.CloseSync(SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

            var banner = Banner(page);

            await Assertions.Expect(banner).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = Timeout });
            await Assertions.Expect(banner).ToHaveAttributeAsync("tabindex", "-1");
            await Assertions.Expect(banner).ToContainTextAsync(NotSavedCopy);

            Assert.True(
                await banner.EvaluateAsync<bool>("(b, sel) => { const f = document.querySelector(sel); return !!f && (b.compareDocumentPosition(f) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0; }", Retained),
                "The kept field does not follow the banner in reading order.");

            await page.Clock.RunForAsync(30_000);
            await Assertions.Expect(banner).ToBeVisibleAsync();

            var heard = await page.EvaluateAsync<string[]>("() => window.__heard");

            Assert.Single(heard, sentence => sentence.StartsWith("alert:" + AccessEndedCopy, StringComparison.Ordinal));
            Assert.DoesNotContain("Northwind Redesign", await banner.InnerTextAsync(), StringComparison.Ordinal);
            Assert.DoesNotContain("Northwind Redesign", await page.Locator("nav.context-bar").InnerTextAsync(), StringComparison.Ordinal);

            await banner.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = DismissLabel, Exact = true })
                .Or(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = DismissLabel, Exact = true })).First.ClickAsync();

            await Assertions.Expect(Banner(page)).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator(Retained)).ToBeVisibleAsync();
            Assert.Contains("kept after dismissal", await page.Locator(Retained).InputValueAsync(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// With nothing unsent, a <c>4403</c> shows the banner alone: no kept field and no "not saved" sentence.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC3 - no access-ended surface exists yet")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "UX-DR30")]
    [Trait("Priority", "P1")]
    public async Task Access_ending_with_nothing_unsent_shows_the_banner_alone()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            api.CloseSync(SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

            await Assertions.Expect(Banner(page)).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

            Assert.Equal(0, await page.Locator(Retained).CountAsync());
            Assert.Equal(0, await page.GetByText(NotSavedCopy).CountAsync());
        }
    }

    /// <summary>
    /// A <c>4401 session-ended</c> on the channel ends the Session as a REST <c>401</c> does: the tab lands on sign-in with the
    /// reason stated, and "Access ended." is never shown.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1 - a 4401 on the channel only sets SyncStatus.Ended; SessionEndedAsync is not called")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "FR-6")]
    [Trait("Priority", "P1")]
    public async Task A_session_ended_close_lands_on_sign_in_with_the_reason_and_never_says_access_ended()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("not restored");

            api.SessionEnded = true;
            api.CloseSync(SyncCloseReasons.SessionEndedCode, SyncCloseReasons.SessionEnded);

            await page.WaitForURLAsync(url => url.Contains("/sign-in", StringComparison.Ordinal), new PageWaitForURLOptions { Timeout = Timeout });
            await Assertions.Expect(page.GetByText(SessionEndedCopy, new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });

            Assert.Equal(0, await page.GetByText(AccessEndedCopy).CountAsync());
            Assert.Equal(0, await page.Locator(Retained).CountAsync());
        }
    }

    /// <summary>
    /// Removed while disconnected: the channel drops, the person types, every upgrade is refused and the Space read answers
    /// <c>404</c>. With the clock run past the window, the result is the banner with the typed text <c>readonly</c>; never
    /// "could not be sent", never "sent", and no <c>changes</c> frame is ever sent.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - a failed upgrade is retried until the window ends; no REST probe resolves it to Access ended")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "UX-DR30")]
    [Trait("Requirement", "AD-3")]
    [Trait("Priority", "P0")]
    public async Task Removed_while_disconnected_resolves_to_access_ended_and_never_to_the_reconciliation_failure()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);
            await GoDownAsync(api, page);
            await page.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("typed while away");

            api.ArrivalRefusals[Northwind] = 404;

            await RunUntilVisibleAsync(page, Banner(page));
            await Assertions.Expect(page.Locator(Retained)).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("typed while away"));

            await page.Clock.RunForAsync(PastTheWindowMilliseconds);

            Assert.Equal(0, await page.GetByText(NotSentCopy).CountAsync());
            Assert.Equal(0, await page.GetByText(SentCopy).CountAsync());
            Assert.Empty(api.SyncFramesOfType(ChangesFrame));
        }
    }

    private static ILocator Banner(IPage page) =>
        page.Locator("[role='alert']").Filter(new LocatorFilterOptions { HasTextRegex = new System.Text.RegularExpressions.Regex("^\\s*Access ended\\.") });

    /// <summary>
    /// Types <paramref name="text"/> with the next <c>changes</c> frame held, and waits until it is out: the text is then
    /// in flight, never admitted.
    /// </summary>
    private static async Task TypeInFlightAsync(FakeYelloApi api, IPage page, ILocator editor, string text)
    {
        var held = api.HoldChangesFrameAsync();

        await editor.PressSequentiallyAsync(text);
        await page.Clock.RunForAsync(500);
        await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
    }
}
