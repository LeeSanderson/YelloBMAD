namespace Yello.Client.Sync;

/// <summary>
/// A Task the channel says was deleted.
/// </summary>
/// <param name="taskId">The Task.</param>
public sealed class TaskDeletedEventArgs(Guid taskId) : EventArgs
{
    /// <summary>
    /// Gets the Task.
    /// </summary>
    public Guid TaskId { get; } = taskId;
}
