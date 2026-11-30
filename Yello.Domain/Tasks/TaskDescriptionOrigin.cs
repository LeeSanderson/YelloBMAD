namespace Yello.Domain.Tasks;

/// <summary>
/// One editing identity of a Task's description, bound to the Account that owns it: changes made under it are admitted only
/// from that Account.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bound once, never rebound.</b> The channel binds the identity it allocates at a join; an identity a REST caller minted
/// is bound to whoever first wrote under it. A reconnecting editor resends under its earlier identity, so the binding
/// outlives the connection and the process.
/// </para>
/// <para>
/// <b>Gone with the Account</b>: erasing the Account removes its bindings, and an identity left unbound is bound to
/// whoever next writes under it, as one never used is.
/// </para>
/// </remarks>
public sealed class TaskDescriptionOrigin
{
    /// <summary>
    /// The Space the Task belongs to, carried on the row itself so the isolation predicate never needs a join.
    /// </summary>
    public required Guid SpaceId { get; init; }

    /// <summary>
    /// The Task whose description the identity edits.
    /// </summary>
    public required Guid TaskId { get; init; }

    /// <summary>
    /// The editing identity.
    /// </summary>
    public required Guid Origin { get; init; }

    /// <summary>
    /// The Account the identity belongs to.
    /// </summary>
    public required Guid AccountId { get; init; }
}
