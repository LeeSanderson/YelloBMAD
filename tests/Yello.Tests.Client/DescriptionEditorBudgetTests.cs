using Microsoft.Playwright;
using Xunit;
using Yello.Tests.Shared;

namespace Yello.Tests.Client;

/// <summary>
/// The description editor's two rendering budgets, measured on the page: a local keystroke is painted in the first animation
/// frame after its keydown (at p95) at the working size with deleted characters in the walk and every frame held, so nothing awaits the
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
    private const double FirstFrame = 1;
    private const double RemoteMilliseconds = 300;

    private static readonly string[] StatusNames = ["Todo", "Doing", "Done"];

    private static readonly TimeSpan OneWay = TimeSpan.FromMilliseconds(25);
    private static readonly Guid Northwind = Guid.NewGuid();
    private static readonly Guid Atlas = Guid.NewGuid();

    /// <summary>
    /// At 20,000 visible characters plus 20,000 deleted ones, 100 keystrokes are each painted in the first animation frame
    /// after their <c>keydown</c> at p95, counted by a frame loop running beside the page, with every <c>changes</c> frame
    /// held for the whole case. A frame count, not milliseconds: the wait for the next frame alone is about 16 ms at p95
    /// wherever the keydown falls in a frame, so a millisecond budget measures the browser's frame clock, not the editor.
    /// The milliseconds are still printed beside a plain textarea's.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true)]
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
                    window.__frames = [];
                    window.__keyAt = 0;
                    window.__frame = 0;
                    window.__frameAtKey = 0;
                    const count = () => { window.__frame++; requestAnimationFrame(count); };
                    requestAnimationFrame(count);
                    document.addEventListener('keydown', () => { window.__keyAt = performance.now(); window.__frameAtKey = window.__frame; }, true);
                    window.addEventListener('input', () => {
                        const started = window.__keyAt;
                        const frameAtKey = window.__frameAtKey;
                        requestAnimationFrame(() => {
                            window.__steps.push(performance.now() - started);
                            window.__frames.push(window.__frame - frameAtKey);
                        });
                    });
                }
                """);

            for (var index = 0; index < Keystrokes; index++)
            {
                await page.Keyboard.PressAsync("k");
            }

            await page.WaitForFunctionAsync($"() => window.__steps.length >= {Keystrokes}", null, new PageWaitForFunctionOptions { Timeout = Timeout, PollingInterval = 50 });

            var steps = await page.EvaluateAsync<double[]>("() => window.__steps");
            var frames = await page.EvaluateAsync<double[]>("() => window.__frames");
            var p95 = Percentile.NearestRank(steps, 95);
            var framesP95 = Percentile.NearestRank(frames, 95);
            var floor = await FloorAsync(page, Visible);
            var frame = await FloorAsync(page, 0);

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{Visible} visible + {Deleted} deleted characters: the frame that paints a keystroke is frame {framesP95:F0} after its keydown at p95 (max {frames.Max():F0}); keydown -> paint p50 {Percentile.NearestRank(steps, 50):F1} ms, p95 {p95:F1} ms, max {steps.Max():F1} ms over {steps.Length}. Every frame held. Local Chromium, page clock. The same keystrokes into a plain textarea of the same text with no listener of the product's: p50 {Percentile.NearestRank(floor, 50):F1} ms, p95 {Percentile.NearestRank(floor, 95):F1} ms; into an empty one (the frame alone): p50 {Percentile.NearestRank(frame, 50):F1} ms, p95 {Percentile.NearestRank(frame, 95):F1} ms."));

            Assert.Single(api.SyncFramesOfType("changes"));
            Assert.True(framesP95 <= FirstFrame, $"At p95 a keystroke was painted {framesP95:F0} frames after its keydown ({p95:F1} ms); it must be painted in the first.");
        }
    }

    /// <summary>
    /// Two pages on the shared hub with 25 ms injected each way: over 100 samples, the time from a unique glyph's input on the
    /// sending page to the first frame the receiving page shows it in the field, on the absolute page clock, holds a p95
    /// within the remote budget; the figure is recorded to add to the server's half.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true)]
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

    /// <summary>
    /// The same measurement on a plain textarea holding <paramref name="length"/> characters, with none of the product's
    /// listeners: what the browser alone costs, recorded beside the editor's figure so a miss can be told apart from the
    /// frame the browser waits for anyway.
    /// </summary>
    private static async Task<double[]> FloorAsync(IPage page, int length)
    {
        await page.EvaluateAsync(
            $$"""
            () => {
                const plain = document.createElement('textarea');
                plain.id = 'budget-floor';
                plain.value = 'v'.repeat({{length}});
                document.querySelector("{{Dialog}}").append(plain);
                plain.focus();
                plain.setSelectionRange({{length / 2}}, {{length / 2}});
                window.__steps = [];
            }
            """);

        try
        {
            for (var index = 0; index < Keystrokes; index++)
            {
                await page.Keyboard.PressAsync("k");
            }

            await page.WaitForFunctionAsync($"() => window.__steps.length >= {Keystrokes}", null, new PageWaitForFunctionOptions { Timeout = Timeout, PollingInterval = 50 });

            return await page.EvaluateAsync<double[]>("() => window.__steps");
        }
        finally
        {
            await page.EvaluateAsync("() => document.getElementById('budget-floor')?.remove()");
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
