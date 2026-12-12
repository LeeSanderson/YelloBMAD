namespace Yello.Client.Sync;

/// <summary>
/// A Task the channel says was deleted.
/// </summary>
/// <param name="taskId">The Task.</param>
public sealed class TaskDeletedEventArgs(Guid taskId) : EventArgs
{
    /// <summary>
    /// Gets the id the <c>task-deleted</c> frame carried.
    /// </summary>
    public Guid TaskId { get; } = taskId;
}
