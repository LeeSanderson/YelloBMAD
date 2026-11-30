namespace Yello.Contracts.Sync;

/// <summary>
/// <c>task-deleted { taskId }</c>: a Task this connection was editing has been deleted, so its editing lease has ended. The
/// connection stays open for everything else it reads or edits.
/// </summary>
/// <param name="TaskId">The Task.</param>
public sealed record TaskDeletedFrame(Guid TaskId)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.TaskDeleted;
}
