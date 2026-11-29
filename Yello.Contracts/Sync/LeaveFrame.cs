namespace Yello.Contracts.Sync;

/// <summary>
/// <c>leave { taskId }</c>: releases the editing lease on one Task.
/// </summary>
/// <param name="TaskId">The Task.</param>
public sealed record LeaveFrame(Guid TaskId)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Leave;
}
