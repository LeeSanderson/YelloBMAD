namespace Yello.Contracts.Sync;

/// <summary>
/// <c>presence { taskId, others }</c>: everyone else who has the Task open, as the full state for that Task. An empty
/// <c>others</c> means nobody else.
/// </summary>
/// <remarks>
/// <b>MembershipIds only.</b> A MembershipId belongs to one Space, so nothing here correlates an Account across Spaces, and
/// the client names each one from the assignees list it already reads. The recipient's own Account is never among them.
/// </remarks>
/// <param name="TaskId">The Task.</param>
/// <param name="Others">The MembershipIds of the other participants.</param>
public sealed record PresenceFrame(Guid TaskId, IReadOnlyList<Guid> Others)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Presence;
}
