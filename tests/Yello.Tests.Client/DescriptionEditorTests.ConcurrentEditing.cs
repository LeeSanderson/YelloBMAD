using System.Text;
using Microsoft.Playwright;
using Xunit;

namespace Yello.Tests.Client;

/// <summary>
/// The editor while other people edit the same Task: the field and the replica never disagree (an edit the field holds when a
/// change arrives is kept, a rejected input leaves nothing behind, the caret stays on its character through an answer that
/// carries someone else's change); a large paste is admitted in full; a remote arrival changes the value in place with no
/// class toggled; a Task deleted while open is stated and the unsent text kept; and two pages editing one Task see no
/// prompt, lock or stale warning and end with the same text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two pages share one channel through <see cref="FakeSyncHub"/></b>; a single page uses <see cref="FakeYelloApi"/>'s
/// own channel. The hub's cases are red until the hub is built.
/// </para>
/// <para>
/// <b>The deletion copy</b> is the client's <c>TaskDeletedWhileEditing</c>: "This Task was deleted. Your text below was not
/// saved."
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string DeletedCopy = "This Task was deleted. Your text below was not saved.";

    // The channel's whole-message cap: a frame over it closes the socket protocol-error.
    private const int MessageCapBytes = 1024 * 1024;

    private const int PastedLength = 200_000;

    private const string ForbiddenSignalSelector =
        "dialog, [role='dialog'], [role='alertdialog'], [role='alert'], [aria-busy='true'], [readonly], [disabled], [inert]";

    private static readonly string[] ForbiddenPhrases = ["changed by someone else", "conflict", "merge", "locked", "out of date", "reload"];

    /// <summary>
    /// The field holds a character its input handler has not run for yet when another editor's change arrives: both texts
    /// are kept and the caret stays after the typed character.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - an arrival is applied without first recording the edit the field holds, so the typed character is lost")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AR-20")]
    public async Task An_edit_the_field_holds_when_a_change_arrives_is_kept_and_the_caret_stays_after_it()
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

            // The keystroke has reached the field but its input event has not run: the replica has not recorded it.
            await editor.EvaluateAsync("e => { e.focus(); e.value = e.value + 'x'; e.setSelectionRange(6, 6); }");

            api.ArriveFromAnotherEditor(taskId, "hello ");

            await Assertions.Expect(editor).ToHaveValueAsync("hello worldx", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await editor.EvaluateAsync("e => e.dispatchEvent(new Event('input', { bubbles: true }))");
            await WaitUntilAsync(() => api.Descriptions.TryGetValue(taskId, out var text) && text == "hello worldx", "The typed character never reached the server.");

            Assert.Equal(12, await editor.EvaluateAsync<int>("e => e.selectionStart"));
        }
    }

    /// <summary>
    /// An input the replica refuses (an unpaired surrogate) leaves the field showing the replica's text: the rejected
    /// character does not stay, and the next keystroke is recorded normally.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - after a rejected input the field keeps the rejected character")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AR-20")]
    public async Task A_rejected_input_leaves_no_character_in_the_field()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");

        api.Descriptions[taskId] = "kept";

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await Assertions.Expect(editor).ToHaveValueAsync("kept", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
            await editor.EvaluateAsync("e => { e.focus(); e.value = e.value + '\\uD800'; e.setSelectionRange(5, 5); e.dispatchEvent(new Event('input', { bubbles: true })); }");

            await Assertions.Expect(editor).ToHaveValueAsync("kept", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            await editor.EvaluateAsync("e => e.setSelectionRange(4, 4)");
            await editor.PressSequentiallyAsync("!");
            await WaitUntilAsync(() => api.Descriptions.TryGetValue(taskId, out var text) && text == "kept!", "The next keystroke never reached the server.");
        }
    }

    /// <summary>
    /// The person types while a batch is out; the answer carries another editor's change the page lacked. The text gains it
    /// and the caret stays after the person's last character.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC10 - the shared hub is not built (and AC4: the caret is not mapped when the answer changes the text)")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AR-20")]
    public async Task Typing_while_a_batch_is_out_keeps_the_caret_on_its_character_when_the_answer_carries_another_editors_change()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var hub = new FakeSyncHub();
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelOnHubAsync(hub, api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.PressSequentiallyAsync("world");
            await WaitUntilAsync(() => hub.TextOf(taskId) == "world", "The typed text never reached the hub.");

            hub.HoldEveryChangesFrame = true;
            await editor.PressSequentiallyAsync("abc");
            hub.Insert(taskId, 0, ">> ", relay: false);
            hub.HoldEveryChangesFrame = false;

            await Assertions.Expect(editor).ToHaveValueAsync(">> worldabc", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            Assert.Equal(11, await editor.EvaluateAsync<int>("e => e.selectionStart"));
        }
    }

    /// <summary>
    /// A paste of 200,000 characters, one input, is admitted in full: it travels as several chained changes, no frame
    /// reaches the channel's message cap, and the server's text is the whole paste.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - one insert carries the whole paste, over the batch cap, so it is refused and withdrawn")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AR-20")]
    [Trait("Priority", "P1")]
    public async Task A_200000_character_paste_is_admitted_in_full()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.FillAsync(new string('p', PastedLength));
            await WaitUntilAsync(() => api.Descriptions.TryGetValue(taskId, out var text) && text.Length == PastedLength, "The paste never reached the server in full.");

            Assert.All(api.SyncFramesOfType(ChangesFrame), frame => Assert.True(Encoding.UTF8.GetByteCount(frame) < MessageCapBytes, $"A changes frame of {Encoding.UTF8.GetByteCount(frame)} bytes reaches the message cap."));
            Assert.True(api.SyncFramesOfType(ChangesFrame).Sum(frame => FakeYelloApi.ChangesInFrame(frame).Count) > 1, "The paste travelled as one change.");
            await Assertions.Expect(editor).ToHaveValueAsync(new string('p', PastedLength), new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });
        }
    }

    /// <summary>
    /// Another editor's change changes the field's value in place: no class or style in the region changes while it arrives.
    /// Green today; a standing gate the synchronous field write must keep.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "UX-DR6")]
    [Trait("Requirement", "NFR-3")]
    [Trait("Priority", "P1")]
    public async Task A_remote_arrival_changes_the_value_in_place_with_no_class_toggled()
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
            await page.Locator($"{Dialog} {Region}").EvaluateAsync(
                "region => { window.__styled = []; new MutationObserver(records => records.forEach(r => window.__styled.push(r.attributeName))).observe(region, { subtree: true, attributes: true, attributeFilter: ['class', 'style'] }); }");

            api.ArriveFromAnotherEditor(taskId, "hello ");

            await Assertions.Expect(editor).ToHaveValueAsync("hello world", new LocatorAssertionsToHaveValueOptions { Timeout = Timeout });

            Assert.Empty(await page.EvaluateAsync<string[]>("() => window.__styled"));
        }
    }

    /// <summary>
    /// A <c>task-deleted</c> frame while the person has unsent text: the region states "This Task was deleted. Your text below
    /// was not saved." and keeps that text as text; the panel stays open, nothing more is sent and no reconnect starts.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC6 - the client has no task-deleted handling and no TaskDeletedWhileEditing copy")]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_deleted_Task_is_stated_in_the_region_and_the_unsent_text_is_kept()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var held = api.HoldChangesFrameAsync();
            var editor = page.Locator($"{Dialog} {Editor}");

            await editor.PressSequentiallyAsync("unsent words");
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            api.SendTaskDeleted(taskId);

            var region = page.Locator($"{Dialog} {Region}");

            await region.GetByText(DeletedCopy, new LocatorGetByTextOptions { Exact = true }).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });

            Assert.Contains("unsent words", await region.InnerTextAsync(), StringComparison.Ordinal);
            Assert.Equal(0, await region.Locator(Editor).CountAsync());
            Assert.True(await page.Locator(Dialog).IsVisibleAsync());
            Assert.Single(api.SyncFramesOfType(ChangesFrame));
            Assert.Single(api.SyncUrls);
        }
    }

    /// <summary>
    /// Two pages edit one Task at once, with each other's changes and a third editor's arriving between keystrokes: both end
    /// with the same value holding every editor's text.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC10 - the shared hub that lets two pages edit one Task is not built")]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AD-11")]
    public async Task Two_pages_editing_one_Task_at_once_end_with_the_same_text()
    {
        var hub = new FakeSyncHub();
        var (first, second, taskId) = TwoPagesOnOneTask();
        var (contextA, pageA) = await surface.OpenAsync(EnglishLocale);
        var (contextB, pageB) = await surface.OpenAsync(EnglishLocale);

        await using (contextA)
        await using (contextB)
        {
            await OpenPanelOnHubAsync(hub, first, pageA, taskId);
            await OpenPanelOnHubAsync(hub, second, pageB, taskId);

            var editorA = pageA.Locator($"{Dialog} {Editor}");
            var editorB = pageB.Locator($"{Dialog} {Editor}");

            await TypeInterleavedAsync(hub, taskId, editorA, editorB);

            await WaitForSameValueAsync(editorA, editorB);

            var value = await editorA.InputValueAsync();

            Assert.All(["Ⓐ", "Ⓑ", "Ⓒ"], glyph => Assert.Contains(glyph, value, StringComparison.Ordinal));
            Assert.Equal(value, hub.TextOf(taskId));
        }
    }

    /// <summary>
    /// While two people edit one Task with arrivals interleaved, neither panel shows a dialog, an alert, a busy, read-only,
    /// disabled or inert element, or any copy that speaks of a conflict, a merge, a lock, stale content or reloading. The
    /// detector is first proved against a planted alert, removed in a <c>finally</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC10 - the shared hub that lets two pages edit one Task is not built")]
    [Trait("Requirement", "FR-31")]
    [Trait("Priority", "P1")]
    public async Task Two_people_editing_at_once_meet_no_prompt_lock_or_stale_warning()
    {
        var hub = new FakeSyncHub();
        var (first, second, taskId) = TwoPagesOnOneTask();
        var (contextA, pageA) = await surface.OpenAsync(EnglishLocale);
        var (contextB, pageB) = await surface.OpenAsync(EnglishLocale);

        await using (contextA)
        await using (contextB)
        {
            await OpenPanelOnHubAsync(hub, first, pageA, taskId);
            await OpenPanelOnHubAsync(hub, second, pageB, taskId);

            await AssertTheDetectorSeesAPlantedWarningAsync(pageA);

            var editorA = pageA.Locator($"{Dialog} {Editor}");
            var editorB = pageB.Locator($"{Dialog} {Editor}");

            await TypeInterleavedAsync(hub, taskId, editorA, editorB);
            await WaitForSameValueAsync(editorA, editorB);

            Assert.Empty(await ForbiddenSignalsAsync(pageA));
            Assert.Empty(await ForbiddenSignalsAsync(pageB));
        }
    }

    /// <summary>
    /// What a panel shows that a concurrent edit must never cause: each forbidden element and each forbidden phrase found.
    /// </summary>
    private static async Task<List<string>> ForbiddenSignalsAsync(IPage page)
    {
        var panel = page.Locator(Dialog).First;
        var found = new List<string>();
        var elements = await panel.Locator(ForbiddenSignalSelector).CountAsync();

        if (elements > 0)
        {
            found.Add($"{elements} element(s) matching {ForbiddenSignalSelector}");
        }

        var text = await panel.InnerTextAsync();

        found.AddRange(ForbiddenPhrases.Where(phrase => text.Contains(phrase, StringComparison.OrdinalIgnoreCase)).Select(phrase => $"the phrase '{phrase}'"));

        return found;
    }

    private static async Task AssertTheDetectorSeesAPlantedWarningAsync(IPage page)
    {
        await page.Locator(Dialog).First.EvaluateAsync(
            "panel => { const plant = document.createElement('div'); plant.id = 'planted-warning'; plant.setAttribute('role', 'alert'); plant.textContent = 'This was changed by someone else.'; panel.append(plant); }");

        try
        {
            var found = await ForbiddenSignalsAsync(page);

            Assert.Contains(found, signal => signal.Contains("element(s)", StringComparison.Ordinal));
            Assert.Contains(found, signal => signal.Contains("changed by someone else", StringComparison.Ordinal));
        }
        finally
        {
            await page.EvaluateAsync("() => document.getElementById('planted-warning')?.remove()");
        }
    }

    private static async Task TypeInterleavedAsync(FakeSyncHub hub, Guid taskId, ILocator editorA, ILocator editorB)
    {
        for (var round = 0; round < 5; round++)
        {
            await editorA.PressSequentiallyAsync("Ⓐ");
            hub.Insert(taskId, 0, "Ⓒ");
            await editorB.PressSequentiallyAsync("Ⓑ");
        }
    }

    private static async Task WaitForSameValueAsync(ILocator editorA, ILocator editorB)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(Timeout);

        while (await editorA.InputValueAsync() != await editorB.InputValueAsync())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The two pages never showed the same text.");
        }
    }

    /// <summary>
    /// Two signed-in pages' APIs serving the same Space, Board and Task.
    /// </summary>
    private static (FakeYelloApi First, FakeYelloApi Second, Guid TaskId) TwoPagesOnOneTask()
    {
        var first = OwnerSpace("owner");
        var second = OwnerSpace("member");
        var taskId = Seed(first, "Draft the brief");

        second.Boards[(Northwind, Atlas)] = first.Boards[(Northwind, Atlas)];
        second.Projects[Northwind] = first.Projects[Northwind];

        return (first, second, taskId);
    }

    private async Task OpenPanelOnHubAsync(FakeSyncHub hub, FakeYelloApi api, IPage page, Guid taskId)
    {
        await api.InstallAsync(page);
        await hub.ConnectAsync(api, page);
        await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
        await page.Locator(RoleChip).WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
        await page.Locator($"{Card} button[data-task-id='{taskId:D}']").ClickAsync();
        await page.Locator($"{Dialog} {Editor}").WaitForAsync(new LocatorWaitForOptions { Timeout = Timeout });
    }
}
