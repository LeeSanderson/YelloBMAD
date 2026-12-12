using Yello.Domain.Memberships;

namespace Yello.Domain.Tasks;

/// <summary>
/// A Task's description log in the Space the current unit of work is scoped to: admits a batch of encoded merge changes,
/// appends the newly admitted ones and re-projects the text, and reads the projection with the state an editor starts from.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bytes in, bytes and outcomes out.</b> The merge sits behind this port, in Infrastructure, so no merge type reaches
/// Domain or Application. The server never takes text from a client: it admits or refuses each change.
/// </para>
/// <para>
/// <b>Never asked about another Space</b>, for the reason <see cref="ITaskStore"/> gives.
/// </para>
/// </remarks>
public interface ITaskDescriptionLog
{
    /// <summary>
    /// Takes the Space's Memberships lock Shared and re-reads that the author still holds one of
    /// <paramref name="authorHeldBy"/>, then locks the Task's row, rebuilds its description from the log, decodes and
    /// admits each change on its own, appends one row per change not held before, and writes the projection, all in the
    /// unit of work's transaction. A change made under an editing identity bound to another Account is refused; one under an
    /// unbound identity binds it to the author.
    /// </summary>
    /// <param name="spaceId">The resolved Space, stamped on each row.</param>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="authorAccountId">The Account writing, recorded on each appended row with its name as it stands now.</param>
    /// <param name="authorHeldBy">The Roles that hold the capability the write was judged under.</param>
    /// <param name="batch">The encoded changes and the client replica's encoded version.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>What the batch came to.</returns>
    Task<DescriptionAppend> AppendAsync(
        Guid spaceId,
        Guid taskId,
        Guid authorAccountId,
        IReadOnlySet<Role> authorHeldBy,
        DescriptionBatch batch,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads the projection as a column, and the encoded state an editor bootstraps from.
    /// </summary>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The description, or <c>null</c> when no Task with that id is visible.</returns>
    Task<DescriptionRead?> ReadAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the projection as a column and nothing else: what a Role that may only read is served.
    /// </summary>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The text, or <c>null</c> when no Task with that id is visible.</returns>
    Task<string?> ReadTextAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads as <see cref="ReadAsync"/> does and binds <paramref name="origin"/>, an editing identity the caller allocated, to
    /// <paramref name="accountId"/>, in the unit of work's transaction.
    /// </summary>
    /// <param name="spaceId">The resolved Space, stamped on the binding.</param>
    /// <param name="taskId">The Task being joined.</param>
    /// <param name="origin">The newly allocated editing identity.</param>
    /// <param name="accountId">The Account joining.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The description, or <c>null</c> when no Task with that id is visible, in which case nothing is bound.</returns>
    Task<DescriptionRead?> JoinAsync(Guid spaceId, Guid taskId, Guid origin, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// An editor coming back to a Task's description under an identity it already holds, after a reconnect.
/// </summary>
public interface ITaskDescriptionRejoins
{
    /// <summary>
    /// Reads as <see cref="ITaskDescriptionLog.ReadAsync"/> does, and binds nothing: the identity must already be bound to
    /// <paramref name="accountId"/> for this Task.
    /// </summary>
    /// <param name="taskId">The Task being rejoined.</param>
    /// <param name="origin">The identity the editor offers.</param>
    /// <param name="accountId">The Account rejoining.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The outcome, with the description when the identity is the Account's.</returns>
    Task<DescriptionRejoin> RejoinAsync(Guid taskId, Guid origin, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// What a rejoin under a held identity came to.
/// </summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="Read">The description, when <see cref="DescriptionRejoinOutcome.Rejoined"/>.</param>
public sealed record DescriptionRejoin(DescriptionRejoinOutcome Outcome, DescriptionRead? Read);

/// <summary>
/// The outcomes of <see cref="ITaskDescriptionRejoins.RejoinAsync"/>.
/// </summary>
public enum DescriptionRejoinOutcome
{
    /// <summary>
    /// The identity is the Account's for this Task.
    /// </summary>
    Rejoined,

    /// <summary>
    /// No Task with that id is visible.
    /// </summary>
    NotFound,

    /// <summary>
    /// The identity is bound to another Account, or to nobody: told apart from each other by nothing.
    /// </summary>
    NotHeld,
}

/// <summary>
/// A batch of description changes as a client sent it.
/// </summary>
/// <param name="Changes">The encoded changes, in the order the client made them.</param>
/// <param name="ClientVersion">The client replica's encoded version.</param>
public sealed record DescriptionBatch(IReadOnlyList<ReadOnlyMemory<byte>> Changes, ReadOnlyMemory<byte> ClientVersion);

/// <summary>
/// What a batch of description changes came to.
/// </summary>
/// <param name="Outcome">Whether it was applied.</param>
/// <param name="Refused">The batch positions, from zero, of the changes refused; each is withdrawn by the client.</param>
/// <param name="Version">The server's encoded version after the batch.</param>
/// <param name="Missing">The encoded changes the client's version lacks.</param>
/// <param name="Appended">
/// The encoded changes this batch appended to the log, in batch order: what other editors have not seen. A resend appends
/// nothing.
/// </param>
public sealed record DescriptionAppend(
    DescriptionAppendOutcome Outcome,
    IReadOnlyList<int> Refused,
    ReadOnlyMemory<byte> Version,
    IReadOnlyList<ReadOnlyMemory<byte>> Missing,
    IReadOnlyList<ReadOnlyMemory<byte>> Appended)
{
    /// <summary>
    /// No Task with the id is visible in the Space.
    /// </summary>
    public static DescriptionAppend NotFound { get; } = new(DescriptionAppendOutcome.NotFound, [], ReadOnlyMemory<byte>.Empty, [], []);

    /// <summary>
    /// The client's version is not one the merge can read, so nothing was applied.
    /// </summary>
    public static DescriptionAppend InvalidVersion { get; } = new(DescriptionAppendOutcome.InvalidVersion, [], ReadOnlyMemory<byte>.Empty, [], []);

    /// <summary>
    /// The author's Membership holds a Role that no longer has the capability, so nothing was written.
    /// </summary>
    public static DescriptionAppend AuthorityLost { get; } = new(DescriptionAppendOutcome.AuthorityLost, [], ReadOnlyMemory<byte>.Empty, [], []);

    /// <summary>
    /// The author's Membership is gone, so nothing was written.
    /// </summary>
    public static DescriptionAppend MembershipLost { get; } = new(DescriptionAppendOutcome.MembershipLost, [], ReadOnlyMemory<byte>.Empty, [], []);
}

/// <summary>
/// Whether a batch of description changes was applied.
/// </summary>
public enum DescriptionAppendOutcome
{
    /// <summary>
    /// Each change was admitted or refused on its own, and the admitted ones are in the log.
    /// </summary>
    Applied,

    /// <summary>
    /// No Task with the id is visible in the Space.
    /// </summary>
    NotFound,

    /// <summary>
    /// The client's version could not be read.
    /// </summary>
    InvalidVersion,

    /// <summary>
    /// The author was demoted below the capability before the write took the Memberships lock; nothing was written.
    /// </summary>
    AuthorityLost,

    /// <summary>
    /// The author's Membership was removed before the write took the Memberships lock; nothing was written.
    /// </summary>
    MembershipLost,
}

/// <summary>
/// A Task's description as read.
/// </summary>
/// <param name="Text">The projection, read as a column.</param>
/// <param name="State">The encoded replica state the log rebuilds to.</param>
/// <param name="Version">The server's encoded version.</param>
public sealed record DescriptionRead(string Text, ReadOnlyMemory<byte> State, ReadOnlyMemory<byte> Version);
