namespace Yello.Contracts.Sync;

/// <summary>
/// <c>present { taskId }</c>: this tab has the Task open. A connection is present on one Task at a time.
/// </summary>
/// <param name="TaskId">The Task.</param>
public sealed record PresentFrame(Guid TaskId)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Present;
}
