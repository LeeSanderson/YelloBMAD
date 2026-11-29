namespace Yello.Contracts.Sync;

/// <summary>
/// <c>join { taskId }</c>: asks for an editing lease on one Task.
/// </summary>
/// <param name="TaskId">The Task.</param>
public sealed record JoinFrame(Guid TaskId)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Join;
}
