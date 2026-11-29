namespace Yello.Contracts.Sync;

/// <summary>
/// <c>arrived { taskId, changes }</c>: another editor's changes to a joined Task, sent only after they committed.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="Changes">The encoded changes, in log order.</param>
public sealed record ArrivedFrame(Guid TaskId, IReadOnlyList<ReadOnlyMemory<byte>> Changes)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Arrived;
}
