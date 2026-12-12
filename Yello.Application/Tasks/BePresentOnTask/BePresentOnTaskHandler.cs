using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Domain.Tasks;

namespace Yello.Application.Tasks.BePresentOnTask;

/// <summary>
/// Someone opens a Task over the sync channel: the Task is read in the active Space, as its own read reads it, and the
/// caller's Membership there names them to the others.
/// </summary>
/// <remarks>
/// <b>No Role here</b>: every Role may read a Task, and the channel's dispatcher judged the frame against the lease.
/// </remarks>
/// <param name="tasks">Reads the Task.</param>
/// <param name="memberships">Reads the caller's Membership.</param>
public sealed class BePresentOnTaskHandler(ITaskStore tasks, IMembershipStore memberships)
{
    /// <summary>
    /// Reads the Task and the caller's Membership.
    /// </summary>
    /// <param name="context">The active Space and the Account.</param>
    /// <param name="taskId">The Task.</param>
    /// <param name="cancellationToken">The frame's cancellation token.</param>
    /// <returns>The caller's MembershipId, or <c>null</c> when no Task in the active Space has that id.</returns>
    public Task<Guid?> HandleAsync(ActiveSpaceContext context, Guid taskId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return ReadAsync(context.AccountId, taskId, cancellationToken);
    }

    private async Task<Guid?> ReadAsync(Guid accountId, Guid taskId, CancellationToken cancellationToken) =>
        await tasks.FindAsync(taskId, cancellationToken).ConfigureAwait(false) is null
            ? null
            : await memberships.MembershipIdOfAsync(accountId, cancellationToken).ConfigureAwait(false);
}
