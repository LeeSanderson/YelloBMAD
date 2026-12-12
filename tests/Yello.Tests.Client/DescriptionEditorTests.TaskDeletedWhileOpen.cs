using Microsoft.Playwright;
using Xunit;

namespace Yello.Tests.Client;

/// <summary>
/// A Task deleted while someone has it open, editor or not: the Board takes the card off and closes the Task panel; a
/// retained-text panel says the Task was deleted, with the unsent text <c>readonly</c> when there is any; it takes focus, Esc
/// and an outside click leave it, and only its Dismiss closes it, sending focus to the column that held the Task. A Board
/// reread that no longer finds the open Task takes the same path.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who is told.</b> An editor joined to the Task hears <c>task-deleted</c> from the hub (<c>EndTask</c>), as page B's
/// deletion would reach it; a Viewer that never joined hears it through <c>SendTaskDeletedToThePresent</c>, the fake's model
/// of the Host telling present connections too. The Host half is the Slices case
/// <c>A_Task_deletion_tells_a_present_connection_that_never_joined</c>.
/// </para>
/// <para>
/// <b>Locator assumptions</b> (correct here first if the markup differs, and record it): the retained-text panel is found
/// by its copy; its dismissal is a button named "Dismiss"; the Task panel is the <c>[role='dialog']</c> holding the
/// description region; the column that held the Task is the first Status's <c>section[data-status-id]</c>.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string DeletedNoTextCopy = "This Task was deleted.";

    /// <summary>
    /// Page B's deletion reaches page A, which has unsent text: the card goes, the Task panel closes, and a panel states
    /// "This Task was deleted. Your text below was not saved." with the text <c>readonly</c>. It has focus; Esc and an
    /// outside click leave it open; Dismiss closes it and focus lands on the column that held the Task.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "UX-DR39")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_Task_deleted_by_another_page_closes_the_panel_and_keeps_the_unsent_text_until_Dismiss()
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

            hub.HoldEveryChangesFrame = true;
            await pageA.Locator($"{Dialog} {Editor}").PressSequentiallyAsync("unsent by A");
            await hub.ChangesFrameHeld.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            RemoveFromBoard(first, taskId);
            hub.EndTask(taskId);

            var retained = pageA.GetByText(DeletedCopy, new PageGetByTextOptions { Exact = true });

            await Assertions.Expect(retained).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await Assertions.Expect(pageA.Locator($"{Dialog} {Region}")).ToHaveCountAsync(0);
            await Assertions.Expect(pageA.Locator($"{Card} button[data-task-id='{taskId:D}']")).ToHaveCountAsync(0);
            Assert.Contains("unsent by A", await pageA.Locator(Retained).InputValueAsync(), StringComparison.Ordinal);
            Assert.True(await FocusIsInsideTheCopysPanelAsync(pageA, DeletedCopy), "The deleted-Task panel does not hold focus.");

            await AssertOnlyDismissClosesAsync(pageA, retained);
            await KeyboardHarness.WaitForFocusAsync(pageA, "column:Todo");
        }
    }

    /// <summary>
    /// A Viewer with the Task open, who never joined it, is told too: the Task panel closes and a panel states "This Task was
    /// deleted." with no field; Dismiss sends focus to the column.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "UX-DR39")]
    [Trait("Priority", "P1")]
    public async Task A_Viewer_with_the_deleted_Task_open_is_told_and_returned_to_the_column()
    {
        var api = OwnerSpace("viewer");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);
            await WaitUntilAsync(() => PresenceFramesNaming(api, Yello.Contracts.Sync.SyncFrameTypes.Present, taskId) == 1, "Opening the panel sent no present.");

            RemoveFromBoard(api, taskId);
            api.SendTaskDeletedToThePresent(taskId);

            var told = page.GetByText(DeletedNoTextCopy, new PageGetByTextOptions { Exact = true });

            await Assertions.Expect(told).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await Assertions.Expect(page.Locator($"{Dialog} {Region}")).ToHaveCountAsync(0);
            Assert.Equal(0, await page.Locator(Retained).CountAsync());

            await AssertOnlyDismissClosesAsync(page, told);
            await KeyboardHarness.WaitForFocusAsync(page, "column:Todo");
        }
    }

    /// <summary>
    /// A Board reread that no longer finds the open Task takes the same path: the panel does not vanish silently; "This Task
    /// was deleted." is stated and Dismiss sends focus to the column. The reread is the one a move refused
    /// <c>409 task-position-unavailable</c> makes, the Task deleted while the move was out.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "UX-DR39")]
    [Trait("Priority", "P2")]
    public async Task A_Board_reread_that_no_longer_finds_the_open_Task_states_the_deletion()
    {
        var api = OwnerSpace("owner");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await OpenPanelAsync(api, page, taskId);

            var held = api.HoldTaskMoveAsync();

            await page.Locator(Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Move", Exact = true }).ClickAsync(new LocatorClickOptions { Timeout = Timeout });
            await page.Locator(".move-picker [role='option']", new PageLocatorOptions { HasText = "Doing" }).First.ClickAsync(new LocatorClickOptions { Timeout = Timeout });
            await page.Locator(".move-picker [role='option']", new PageLocatorOptions { HasText = "Top of column" }).First.ClickAsync(new LocatorClickOptions { Timeout = Timeout });
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);

            RemoveFromBoard(api, taskId);
            api.ReleaseTaskMoveRefused(409, FakeYelloApi.TaskPositionUnavailableType);

            var told = page.GetByText(DeletedNoTextCopy, new PageGetByTextOptions { Exact = true });

            await Assertions.Expect(told).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            await AssertOnlyDismissClosesAsync(page, told);

            // The column the Task was last shown in: the move had placed it in Doing while it was out.
            await KeyboardHarness.WaitForFocusAsync(page, "column:Doing");
        }
    }

    /// <summary>
    /// Takes the Task off the fake's Board, so a reread agrees with the deletion.
    /// </summary>
    private static void RemoveFromBoard(FakeYelloApi api, Guid taskId)
    {
        foreach (var column in api.Boards[(Northwind, Atlas)].Columns)
        {
            if (column.Tasks.RemoveAll(task => task.Id == taskId) > 0)
            {
                column.Total--;
            }
        }
    }

    /// <summary>
    /// Whether focus is on an element that is, or sits inside, the element stating <paramref name="copy"/>, and not on the
    /// body.
    /// </summary>
    private static Task<bool> FocusIsInsideTheCopysPanelAsync(IPage page, string copy) =>
        page.EvaluateAsync<bool>(
            "copy => { const a = document.activeElement; if (!a || a === document.body) return false; for (let n = a; n; n = n.parentElement) { if (n.textContent.includes(copy)) return true; } return false; }",
            copy);

    /// <summary>
    /// Esc and a click outside leave the panel stating <paramref name="statement"/> on screen; its Dismiss closes it.
    /// </summary>
    private static async Task AssertOnlyDismissClosesAsync(IPage page, ILocator statement)
    {
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(statement).ToBeVisibleAsync();

        await page.Mouse.ClickAsync(2, 2);
        await Assertions.Expect(statement).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = DismissLabel, Exact = true }).ClickAsync();
        await Assertions.Expect(statement).ToHaveCountAsync(0);
    }
}
