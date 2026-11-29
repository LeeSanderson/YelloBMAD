namespace Yello.Contracts.Sync;

/// <summary>
/// <c>joined { taskId, replicaId, state, version }</c>: an editing lease granted. The identity is the server's allocation for
/// this lease; the state is what the editor loads its replica from. No text: the editor's text is its replica's.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="ReplicaId">The identity the editor's replica takes.</param>
/// <param name="State">The encoded replica state the log rebuilds to.</param>
/// <param name="Version">The server's encoded version.</param>
public sealed record JoinedFrame(Guid TaskId, Guid ReplicaId, ReadOnlyMemory<byte> State, ReadOnlyMemory<byte> Version)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Joined;
}
