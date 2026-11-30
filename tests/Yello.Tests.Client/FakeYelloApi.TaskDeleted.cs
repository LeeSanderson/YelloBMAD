namespace Yello.Tests.Client;

/// <summary>
/// The end of one Task's editing session on the fake channel: <c>task-deleted { taskId }</c> to the page's editing lease on
/// it, the lease released and the socket left open, as the Host does after a deletion commits.
/// </summary>
/// <remarks>
/// The frame's type is written here as the story recommends it until <c>SyncFrameTypes.TaskDeleted</c> exists; then read it
/// from the contract.
/// </remarks>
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
            Send(socket, new { type = "task-deleted", taskId });
        }
    }
}
