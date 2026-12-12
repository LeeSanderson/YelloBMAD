using System.Text.Json;
using Microsoft.Playwright;
using Xunit;
using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// Demotion to Viewer while the description is open, learned from the channel: the server closes <c>4409</c>, the page
/// reconnects at once and is welcomed as a Viewer. The drop is narrated assertively inside the open panel before the field
/// goes; then the description is rendered text in the same labelled region, which takes focus; the person's unsent text is
/// shown beneath it as not saved, and no <c>changes</c> frame follows the close. A Role carried by a REST answer whose
/// request began before the channel's welcome never overrides it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order is proven by a log, never by waiting</b>, as <c>RoleDropTests</c> proves it: a <c>MutationObserver</c>
/// installed before the close records, with its callback number, when the narration's text reaches the panel and when the
/// field leaves the DOM.
/// </para>
/// <para>
/// <b>Locator assumptions</b> (correct here first if the markup differs, and record it): the narration inside the panel is
/// an element with <c>role="alert"</c> under the <c>[role='dialog']</c> whose text is the Viewer narration; the rendered
/// region is <c>section.task-detail__description</c>, or a <c>tabindex="-1"</c> element inside it, which takes focus.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string NowAViewerCopy = "You're now a Viewer. Read only in this Space.";

    private const string NowAMemberCopy = "You're now a Member. You can create and edit Projects and Tasks.";

    /// <summary>
    /// Logs <c>narration</c> when the Viewer narration's text first appears inside the panel and <c>removed</c> when the
    /// description field leaves the DOM, each with the observer callback that saw it, in <c>window.__demotion</c>.
    /// </summary>
    private const string LogNarrationAndFieldRemoval =
        """
        copy => {
            window.__demotion = [];
            let batch = 0;
            let narrated = false;
            new MutationObserver(records => {
                batch++;
                const dialog = document.querySelector('[role="dialog"]');
                if (!narrated && dialog && [...dialog.querySelectorAll('[role="alert"], [aria-live="assertive"]')].some(n => n.textContent.includes(copy))) {
                    narrated = true;
                    window.__demotion.push({ kind: 'narration', batch });
                }
                for (const record of records) {
                    for (const node of record.removedNodes) {
                        if (node.nodeType === 1 && (node.matches('textarea.description-editor') || node.querySelector('textarea.description-editor'))) {
                            window.__demotion.push({ kind: 'removed', batch });
                        }
                    }
                }
            }).observe(document.body, { childList: true, characterData: true, subtree: true });
        }
        """;

    /// <summary>
    /// The fake closes <c>4409</c> and welcomes as Viewer while the field is focused with text in flight. In order: the
    /// narration inside the panel, in an earlier render than the field's removal; then the rendered text in the same labelled
    /// region, focused, with no field; the unsent text shown as not saved; and no <c>changes</c> sent after the close.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "FR-13")]
    [Trait("Requirement", "UX-DR30")]
    [Trait("Requirement", "UX-DR39")]
    [Trait("Priority", "P0")]
    public async Task A_demotion_on_the_channel_narrates_in_the_panel_then_renders_the_text_and_keeps_the_unsent_text_as_not_saved()
    {
        var api = OwnerSpace("member");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "stored text. ";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await page.Clock.InstallAsync();
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync("stored text. ", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await editor.PressAsync("End");
            await TypeInFlightAsync(api, page, editor, "unsent on demotion");
            await page.EvaluateAsync(LogNarrationAndFieldRemoval, NowAViewerCopy);

            var changesSent = api.SyncFramesOfType(ChangesFrame).Count;

            api.Roles[Northwind] = "viewer";
            api.CloseSync(SyncCloseReasons.RoleChangedCode, SyncCloseReasons.RoleChanged);

            var region = page.Locator($"{Dialog} {Region}");

            await RunUntilGoneAsync(page, page.Locator($"{Dialog} {Editor}"));
            await Assertions.Expect(page.Locator(Dialog).Locator("[role='alert']").Filter(new LocatorFilterOptions { HasText = NowAViewerCopy })).ToBeVisibleAsync();

            var log = await DemotionLogAsync(page);
            var narration = Array.Find(log, entry => entry.Kind == "narration");
            var removal = Array.Find(log, entry => entry.Kind == "removed");

            Assert.NotNull(narration);
            Assert.NotNull(removal);
            Assert.True(narration.Batch < removal.Batch, $"The narration (callback {narration.Batch}) did not render before the field left (callback {removal.Batch}).");

            Assert.Equal(1, await region.CountAsync());
            Assert.Contains("stored text.", await region.InnerTextAsync(), StringComparison.Ordinal);
            Assert.True(
                await page.EvaluateAsync<bool>("sel => { const a = document.activeElement; return !!a && a !== document.body && a.closest('[role=\"dialog\"]') !== null && a.closest(sel) !== null; }", Region),
                "Focus is not on the rendered description region inside the panel.");

            await Assertions.Expect(region.GetByText(NotSavedCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
            await AssertTheTextIsKeptAsync(region, "unsent on demotion");

            await page.Clock.RunForAsync(PastTheLongestBackoffMilliseconds);

            Assert.Equal(changesSent, api.SyncFramesOfType(ChangesFrame).Count);
            Assert.False(api.Descriptions[taskId].Contains("unsent on demotion", StringComparison.Ordinal), "Unsent text was applied after the demotion.");
        }
    }

    /// <summary>
    /// A REST answer whose request began before the channel's latest <c>welcome</c> never overrides the channel's Role: a
    /// re-arrival's read of the Space is held, the channel then demotes the tab to Viewer, and the held read is released
    /// carrying the older Member Role in its header and its body. The tab stays a Viewer and never says it rose.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-13")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P2")]
    public async Task A_REST_Role_from_a_request_older_than_the_channels_welcome_never_overrides_it()
    {
        var api = OwnerSpace("member");
        _ = Seed(api, "Draft the brief");

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await api.InstallWithSyncAsync(page);
            await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
            await page.Locator(RoleChip, new PageLocatorOptions { HasText = "Member" }).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
            await page.EvaluateAsync(RecordWhatFollowsTheBanner);

            var held = api.HoldSpaceReadAsync(Northwind, $"/{Northwind:D}");

            await page.EvaluateAsync("path => Blazor.navigateTo(path)", ClientBoard());
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            api.Roles[Northwind] = "viewer";
            api.CloseSync(SyncCloseReasons.RoleChangedCode, SyncCloseReasons.RoleChanged);
            await page.Locator(RoleChip, new PageLocatorOptions { HasText = "Viewer" }).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            // The stale answer carries the older Role; the fake still holds Viewer, so nothing the reconnect reads
            // meanwhile can carry Member legitimately.
            await page.RunAndWaitForResponseAsync(
                () =>
                {
                    api.ReleaseSpaceReadCarrying("member");
                    return Task.CompletedTask;
                },
                response => response.Url.EndsWith($"/{Northwind:D}", StringComparison.Ordinal),
                new PageRunAndWaitForResponseOptions { Timeout = Timeout });

            // The fence: two frames after the answer, any Role it carried has been reconciled.
            await page.EvaluateAsync("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))");

            await Assertions.Expect(page.Locator(RoleChip)).ToContainTextAsync("Viewer");
            Assert.DoesNotContain(await page.EvaluateAsync<string[]>("() => window.__heard"), sentence => sentence.Contains(NowAMemberCopy, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Runs the page's clock in short steps until nothing matches <paramref name="locator"/>, with a deadline in real time:
    /// the reconnect after the close may wait on a timer the clock holds.
    /// </summary>
    private static async Task RunUntilGoneAsync(IPage page, ILocator locator)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(Timeout);

        while (await locator.CountAsync() > 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"Never gone: {locator}");
            await page.Clock.RunForAsync(100);
        }
    }

    /// <summary>
    /// One entry of the demotion log.
    /// </summary>
    private static readonly JsonSerializerOptions DemotionJson = new(JsonSerializerDefaults.Web);

    private sealed record DemotionEntry(string Kind, int Batch);

    /// <summary>
    /// The demotion log as recorded: read through JSON, since Playwright cannot build a positional record.
    /// </summary>
    private static async Task<DemotionEntry[]> DemotionLogAsync(IPage page) =>
        JsonSerializer.Deserialize<DemotionEntry[]>(
            await page.EvaluateAsync<string>("() => JSON.stringify(window.__demotion)"),
            DemotionJson) ?? [];
}
