namespace Yello.Contracts.Sync;

/// <summary>
/// <c>absent { taskId }</c>: this tab closed the Task. Naming a Task the connection is not present on changes nothing.
/// </summary>
/// <param name="TaskId">The Task.</param>
public sealed record AbsentFrame(Guid TaskId)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Absent;
}
