using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// The end of one Task's editing session on the fake channel: <c>task-deleted { taskId }</c> to the page's editing lease on
/// it, the lease released and the socket left open, as the Host does after a deletion commits.
/// </summary>
internal sealed partial class FakeYelloApi
{
    /// <summary>
    /// Ends the Task's editing session for the page joined to it; does nothing when no page is.
    /// </summary>
    /// <param name="taskId">The deleted Task.</param>
    public void SendTaskDeleted(Guid taskId)
    {
        if (_editingLeases.TryRemove(taskId, out var socket))
        {
            Send(socket, new TaskDeletedFrame(taskId));
        }
    }

    /// <summary>
    /// Sends <c>task-deleted { taskId }</c> on the page's open socket whether or not it joined the Task, as the Host tells a
    /// connection that is only present on it (a Viewer, or an editor that has not joined). Releases any lease too.
    /// </summary>
    /// <param name="taskId">The deleted Task.</param>
    public void SendTaskDeletedToThePresent(Guid taskId)
    {
        _editingLeases.TryRemove(taskId, out _);

        if (Volatile.Read(ref _openSocket) is { } socket)
        {
            Send(socket, new TaskDeletedFrame(taskId));
        }
    }
}
