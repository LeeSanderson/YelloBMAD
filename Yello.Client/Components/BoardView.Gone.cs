using Yello.Client.Sync;

namespace Yello.Client.Components;

/// <summary>
/// The open Task deleted under the panel, by another participant or found missing by a re-read of the Board.
/// </summary>
/// <remarks>
/// The card goes and the panel closes, and a statement takes the panel's place with the person's own unsent text, if any;
/// focus waits on it until Dismiss, then goes to the column that held the Task, never to a neighbouring card.
/// </remarks>
public sealed partial class BoardView
{
    private GoneTask? _gone;

    // The tab deleting the Task is present on it too, and the frame can overtake the DELETE's own answer: that answer closes
    // the panel as the person's own deletion, never as one made by somebody else.
    private void OnTaskDeleted(object? sender, TaskDeletedEventArgs args) =>
        _ = InvokeAsync(() =>
        {
            if (_openTaskId == args.TaskId && _deleting != args.TaskId && TaskGone(args.TaskId, CountedIn(args.TaskId)))
            {
                StateHasChanged();
            }
        });

    /// <summary>
    /// Ends the open panel on a Task that is gone.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="statusId">The column that held it, or <c>null</c>.</param>
    /// <returns>Whether the panel was open on it.</returns>
    private bool TaskGone(Guid taskId, Guid? statusId)
    {
        if (_openTaskId != taskId)
        {
            return false;
        }

        // Taken first: the panel's field goes with the panel.
        var retained = Buffer.Unsaved(taskId);

        _deleted.Add(taskId);

        if (_replicas.Remove(taskId, out var gone))
        {
            gone.Settle();
        }

        LeavePanelOf(taskId);
        _ = Remove(taskId);

        if (_focusCard == taskId)
        {
            _focusCard = null;
        }

        _gone = new GoneTask(statusId, retained);

        return true;
    }

    private void DismissGone()
    {
        if (_gone?.StatusId is { } statusId)
        {
            _focusColumn = statusId;
            _focusColumnRequests++;
        }

        _gone = null;
    }

    /// <summary>
    /// The statement left where a deleted Task's panel was.
    /// </summary>
    /// <param name="StatusId">The column that held the Task.</param>
    /// <param name="Retained">The person's own unsent text, or <c>null</c>.</param>
    private sealed record GoneTask(Guid? StatusId, string? Retained);
}
