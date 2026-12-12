using Yello.Infrastructure.Memberships;
using Yello.Infrastructure.Outbox;
using Yello.Infrastructure.Tasks;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// What a unit of work tells once its transaction has committed - the outbox kick, the <c>MembershipChanged</c> publish,
/// the Task deletions and the Board-visible Task changes - and tells when it ends without committing.
/// </summary>
/// <param name="OutboxSignal">The request's outbox signal, when the unit of work can enqueue email.</param>
/// <param name="MembershipChanges">The request's <c>MembershipChanged</c> publisher.</param>
/// <param name="TaskDeletions">The request's Task deletion publisher, when the unit of work can delete a Task.</param>
/// <param name="TaskChanges">The request's Task change publisher, when the unit of work can write a Task.</param>
internal sealed record CommitHooks(
    OutboxCommitSignal? OutboxSignal,
    MembershipChangePublisher? MembershipChanges,
    TaskDeletionPublisher? TaskDeletions = null,
    TaskChangePublisher? TaskChanges = null)
{
    /// <summary>
    /// The transaction has committed.
    /// </summary>
    internal void Committed()
    {
        OutboxSignal?.Committed();
        MembershipChanges?.Committed();
        TaskDeletions?.Committed();
        TaskChanges?.Committed();
    }

    /// <summary>
    /// The unit of work ended without committing.
    /// </summary>
    internal void Discarded()
    {
        MembershipChanges?.Discarded();
        TaskDeletions?.Discarded();
        TaskChanges?.Discarded();
    }
}
