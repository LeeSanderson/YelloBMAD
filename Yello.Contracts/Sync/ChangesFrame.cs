namespace Yello.Contracts.Sync;

/// <summary>
/// <c>changes { taskId, changes, version }</c>: a batch of encoded merge changes to a joined Task and the editor replica's
/// encoded version. Never text. Bytes travel as base64.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="Changes">The encoded changes, in the order the editor made them.</param>
/// <param name="Version">The editor replica's encoded version.</param>
public sealed record ChangesFrame(Guid TaskId, IReadOnlyList<ReadOnlyMemory<byte>> Changes, ReadOnlyMemory<byte> Version)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Changes;
}
