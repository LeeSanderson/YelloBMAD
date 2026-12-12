using Yello.Application.Memberships;
using Yello.Application.Tasks;

namespace Yello.Host.Sync;

/// <summary>
/// The first production <see cref="IMembershipChangeSubscriber"/>: forwards each committed change to the lease registry,
/// which invalidates the leases it names.
/// </summary>
/// <remarks>
/// Scoped, as the publisher is, and holding nothing of its own. It runs on the publishing request's thread after commit,
/// so it only marks and returns: the Membership read and the closes run off that thread, and nothing here can fail the
/// request or make it wait on a socket.
/// </remarks>
/// <param name="registry">The process's lease registry.</param>
internal sealed class SyncLeaseInvalidation(SyncLeaseRegistry registry) : IMembershipChangeSubscriber
{
    /// <inheritdoc />
    public void OnMembershipChanged(MembershipChanged change)
    {
        ArgumentNullException.ThrowIfNull(change);

        registry.Invalidate(change);
    }
}

/// <summary>
/// Forwards each committed Task deletion to the lease registry, which ends that Task's editing leases.
/// </summary>
/// <remarks>
/// Scoped, as the publisher is. It runs on the deleting request's thread after commit, so it only marks and returns.
/// </remarks>
/// <param name="registry">The process's lease registry.</param>
internal sealed class SyncTaskEnd(SyncLeaseRegistry registry) : ITaskDeletionSubscriber
{
    /// <inheritdoc />
    public void OnTaskDeleted(TaskDeleted deleted)
    {
        ArgumentNullException.ThrowIfNull(deleted);

        registry.EndTask(deleted.SpaceId, deleted.TaskId);
    }
}

/// <summary>
/// Forwards each committed set of Board-visible Task changes to the lease registry, which tells the Space's channels.
/// </summary>
/// <remarks>
/// Scoped, as the publisher is. It runs on the writing request's thread after commit, so it only queues and returns.
/// </remarks>
/// <param name="registry">The process's lease registry.</param>
internal sealed class SyncTasksChanged(SyncLeaseRegistry registry) : ITaskChangeSubscriber
{
    /// <inheritdoc />
    public void OnTasksChanged(TasksChanged changed)
    {
        ArgumentNullException.ThrowIfNull(changed);

        registry.TasksChanged(changed.SpaceId, changed.TaskIds);
    }
}

/// <summary>
/// The Host's end of <see cref="ISyncSessions"/>: closes every connection of an Account <c>session-ended</c>.
/// </summary>
/// <param name="registry">The process's lease registry.</param>
internal sealed class SyncSessions(SyncLeaseRegistry registry) : ISyncSessions
{
    /// <inheritdoc />
    public void EndAccount(Guid accountId) => registry.EndAccount(accountId);

    /// <inheritdoc />
    public IDisposable SuspendAccount(Guid accountId) => registry.SuspendAccount(accountId);
}
