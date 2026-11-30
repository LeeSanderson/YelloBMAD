using Microsoft.Playwright;
using Xunit;
using Yello.Tests.Shared;

namespace Yello.Tests.Client;

/// <summary>
/// The description editor's two rendering budgets, measured on the page's own clock: a local keystroke paints within one
/// frame (16 ms at p95) at the working size with deleted characters in the walk and every frame held, so nothing awaits the
/// network; and a keystroke on one page paints on another within the remote budget, the browser's half on the shared hub
/// with 25 ms injected each way.
/// </summary>
/// <remarks>
/// <para>
/// <b>A miss is a stop, not a looser number.</b> If the local budget is missed after render granularity is fixed, the story
/// stops for Lee rather than relaxing this assertion.
/// </para>
/// <para>
/// <b>Timed, so alone</b>: <see cref="BrowserTimingCollection"/>. <b>Nightly and Explicit</b>, as every tiered case is. The
/// p95 is the nearest rank of at least 100 samples (<see cref="Percentile.NearestRank"/>).
/// </para>
/// <para>
/// <b>The remote figure is composed</b>: this page-to-page p95 plus the server's own p95 over the real Host (the Slices
/// suite's <c>DescriptionConvergenceTimingTests</c>) must be at or under 300 ms. Both are recorded.
/// </para>
/// </remarks>
[Trait("Suite", "Client")]
[Trait("Priority", "P1")]
[Trait("Tier", "Nightly")]
[Trait("Requirement", "NFR-3")]
[Trait("Requirement", "AR-20")]
[Trait("Requirement", "AD-11")]
[Collection(nameof(BrowserTimingCollection))]
public sealed class DescriptionEditorBudgetTests(ClientSurfaceFixture surface)
{
    private const float Timeout = 60_000;
    private const string EnglishLocale = "en-GB";
    private const string RoleChip = "nav.context-bar .role-chip";
    private const string Dialog = "[role='dialog']";
    private const string Editor = "textarea.description-editor";
    private const int Visible = 20_000;
    private const int Deleted = 20_000;
    private const int Keystrokes = 100;
    private const double FrameMilliseconds = 16;
    private const double RemoteMilliseconds = 300;

    private static readonly string[] StatusNames = ["Todo", "Doing", "Done"];

    private static readonly TimeSpan OneWay = TimeSpan.FromMilliseconds(25);
    private static readonly Guid Northwind = Guid.NewGuid();
    private static readonly Guid Atlas = Guid.NewGuid();

    /// <summary>
    /// At 20,000 visible characters plus 20,000 deleted ones, 100 keystrokes each paint within 16 ms at p95, measured from
    /// the <c>keydown</c> to the first animation frame after the <c>input</c> handlers ran, with every <c>changes</c> frame
    /// held for the whole case.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true, Skip = "red: AC3 - measure first against today's editor and record the figure, then unskip")]
    public async Task A_local_keystroke_paints_within_one_frame_at_the_working_size()
    {
        var (api, taskId) = OneTask("owner");

        api.Descriptions[taskId] = new string('v', Visible) + new string('d', Deleted);

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await api.InstallWithSyncAsync(page);
            await OpenPanelAsync(page, surface.BaseAddress, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync(api.Descriptions[taskId], new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            // Every frame is held: the first is never answered, and one in flight keeps every later one on the page.
            var held = api.HoldChangesFrameAsync();

            // The deleted half stays in the replica as deleted characters the keystroke path walks past.
            await editor.EvaluateAsync($"e => {{ e.focus(); e.setSelectionRange({Visible}, {Visible + Deleted}); }}");
            await page.Keyboard.PressAsync("Delete");
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
            await editor.EvaluateAsync($"e => e.setSelectionRange({Visible / 2}, {Visible / 2})");

            await page.EvaluateAsync(
                """
                () => {
                    window.__steps = [];
                    window.__keyAt = 0;
                    document.addEventListener('keydown', () => { window.__keyAt = performance.now(); }, true);
                    window.addEventListener('input', () => {
                        const started = window.__keyAt;
                        requestAnimationFrame(() => window.__steps.push(performance.now() - started));
                    });
                }
                """);

            for (var index = 0; index < Keystrokes; index++)
            {
                await page.Keyboard.PressAsync("k");
            }

            await page.WaitForFunctionAsync($"() => window.__steps.length >= {Keystrokes}", null, new PageWaitForFunctionOptions { Timeout = Timeout, PollingInterval = 50 });

            var steps = await page.EvaluateAsync<double[]>("() => window.__steps");
            var p95 = Percentile.NearestRank(steps, 95);

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{Visible} visible + {Deleted} deleted characters: keydown -> paint p50 {Percentile.NearestRank(steps, 50):F1} ms, p95 {p95:F1} ms, max {steps.Max():F1} ms over {steps.Length}. Every frame held. Local Chromium, page clock."));

            Assert.Single(api.SyncFramesOfType("changes"));
            Assert.True(p95 <= FrameMilliseconds, $"A keystroke took {p95:F1} ms to paint at p95; the budget is {FrameMilliseconds} ms.");
        }
    }

    /// <summary>
    /// Two pages on the shared hub with 25 ms injected each way: over 100 samples, the time from a unique glyph's input on the
    /// sending page to the first frame the receiving page shows it in the field, on the absolute page clock, holds a p95
    /// within the remote budget; the figure is recorded to add to the server's half.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true, Skip = "red: AC10 - the shared hub with injected latency is not built")]
    public async Task A_keystroke_on_one_page_paints_on_another_within_the_remote_budget_at_p95()
    {
        var hub = new FakeSyncHub { Upstream = OneWay, Downstream = OneWay };
        var (sender, taskId) = OneTask("owner");
        var receiver = new FakeYelloApi { SignedIn = true };

        receiver.Switcher.Add((Northwind, "Northwind Redesign"));
        receiver.Roles[Northwind] = "member";
        receiver.Boards[(Northwind, Atlas)] = sender.Boards[(Northwind, Atlas)];
        receiver.Projects[Northwind] = sender.Projects[Northwind];

        var (contextA, pageA) = await surface.OpenAsync(EnglishLocale);
        var (contextB, pageB) = await surface.OpenAsync(EnglishLocale);

        await using (contextA)
        await using (contextB)
        {
            await sender.InstallAsync(pageA);
            await hub.ConnectAsync(sender, pageA);
            await receiver.InstallAsync(pageB);
            await hub.ConnectAsync(receiver, pageB);
            await OpenPanelAsync(pageA, surface.BaseAddress, taskId);
            await OpenPanelAsync(pageB, surface.BaseAddress, taskId);

            await pageA.EvaluateAsync(
                "() => { window.__sent = {}; document.addEventListener('beforeinput', e => { if (e.data) window.__sent[e.data] = performance.timeOrigin + performance.now(); }, true); }");
            await pageB.Locator($"{Dialog} {Editor}").EvaluateAsync(
                "field => { window.__seen = {}; const watch = () => { for (const ch of field.value) { if (!(ch in window.__seen)) window.__seen[ch] = performance.timeOrigin + performance.now(); } requestAnimationFrame(watch); }; requestAnimationFrame(watch); }");

            var samples = new List<double>(Keystrokes);
            var field = pageA.Locator($"{Dialog} {Editor}");

            await field.FocusAsync();

            for (var index = 0; index < Keystrokes; index++)
            {
                var glyph = char.ConvertFromUtf32(0x4E00 + index);

                await pageA.Keyboard.TypeAsync(glyph);
                await pageB.WaitForFunctionAsync("glyph => glyph in window.__seen", glyph, new PageWaitForFunctionOptions { Timeout = Timeout, PollingInterval = 10 });

                var sent = await pageA.EvaluateAsync<double>("glyph => window.__sent[glyph]", glyph);
                var seen = await pageB.EvaluateAsync<double>("glyph => window.__seen[glyph]", glyph);

                samples.Add(seen - sent);
            }

            var p95 = Percentile.NearestRank(samples, 95);

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"Page to page, {OneWay.TotalMilliseconds} ms each way: p50 {Percentile.NearestRank(samples, 50):F1} ms, p95 {p95:F1} ms, max {samples.Max():F1} ms over {samples.Count}. Add the server half's p95; the sum must be at most {RemoteMilliseconds} ms."));

            Assert.True(p95 <= RemoteMilliseconds, $"The browser half alone took {p95:F1} ms at p95; the whole remote budget is {RemoteMilliseconds} ms.");
        }
    }

    private static (FakeYelloApi Api, Guid TaskId) OneTask(string role)
    {
        var api = new FakeYelloApi { SignedIn = true };
        var columns = StatusNames.Select(status => new FakeColumn(Guid.NewGuid(), status, 0, [])).ToList();
        var task = new FakeTask(Guid.NewGuid(), "Draft the brief", columns[0].StatusId, "a00000", DateTimeOffset.UtcNow);

        api.Switcher.Add((Northwind, "Northwind Redesign"));
        api.Roles[Northwind] = role;
        columns[0].Tasks.Add(task);
        columns[0].Total++;
        api.Boards[(Northwind, Atlas)] = new FakeBoard(new FakeBoardProject(Atlas, "Atlas"), columns);
        api.Projects[Northwind] = [new FakeProject(Atlas, "Atlas", DateTimeOffset.UtcNow)];

        return (api, task.Id);
    }

    private static async Task OpenPanelAsync(IPage page, Uri baseAddress, Guid taskId)
    {
        await page.GotoAsync(new Uri(baseAddress, $"spaces/{Northwind:D}/projects/{Atlas:D}").ToString());
        await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await page.Locator($".task-card button[data-task-id='{taskId:D}']").ClickAsync();
        await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
    }
}
