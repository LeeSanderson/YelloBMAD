using System.Text.Json.Serialization;

namespace Yello.Contracts.Sync;

/// <summary>
/// <c>join { taskId, replicaId?, version? }</c>: asks for an editing lease on one Task. A rejoin after a reconnect offers the
/// identity and version the editor already holds, so the server reuses that identity rather than binding a new one.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="ReplicaId">The identity the editor holds from an earlier join, or <c>null</c> for a first join.</param>
/// <param name="Version">The held replica's encoded version, or <c>null</c> for a first join.</param>
public sealed record JoinFrame(
    Guid TaskId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReplicaId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReadOnlyMemory<byte>? Version = null)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Join;
}
