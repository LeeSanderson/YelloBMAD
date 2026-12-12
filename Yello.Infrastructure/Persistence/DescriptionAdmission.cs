using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Yello.Domain.Tasks;
using Yello.Merge;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Who may write to a Task's description, and under which editing identities: the author's standing, re-read under the
/// Memberships lock, and which Account each identity belongs to.
/// </summary>
/// <remarks>
/// <b>An identity belongs to the Account that first wrote under it</b>, or that joined under it when the channel allocated
/// it; a change made under it by anyone else is refused. Without this, a Member could post a well-formed change under
/// another editor's identity and take the identity that editor's next change needs.
/// </remarks>
internal static class DescriptionAdmission
{
    private const int ForeignKeyViolationErrorNumber = 547;

    /// <summary>
    /// Takes the Space's Memberships lock Shared and re-reads the author's Membership under it.
    /// </summary>
    /// <returns>
    /// <see cref="DescriptionAppend.MembershipLost"/> or <see cref="DescriptionAppend.AuthorityLost"/> when the author no
    /// longer stands, otherwise <c>null</c>.
    /// </returns>
    internal static async Task<DescriptionAppend?> AuthorLostAsync(YelloDbContext dbContext, Guid accountId, IReadOnlySet<Domain.Memberships.Role> heldBy, CancellationToken cancellationToken)
    {
        await ApplicationLocks.TakeMembershipsSharedAsync(dbContext, cancellationToken).ConfigureAwait(false);

        // A plain read after the lock is granted: under READ_COMMITTED_SNAPSHOT it sees whatever the holder committed.
        var authorRole = await dbContext.Memberships
            .AsNoTracking()
            .Where(membership => membership.AccountId == accountId)
            .Select(membership => new { membership.Role })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (authorRole is null)
        {
            return DescriptionAppend.MembershipLost;
        }

        return heldBy.Contains(authorRole.Role) ? null : DescriptionAppend.AuthorityLost;
    }

    /// <summary>
    /// Admits the batch strictly, refusing any change made under an identity bound to another Account, and binds each
    /// identity the appended changes were made under for the first time to the author: the identities a REST caller mints.
    /// The bindings are saved with the appended rows.
    /// </summary>
    /// <remarks>
    /// The bindings are read under the Task's row lock, which every append holds, so two first uses of one identity cannot
    /// both bind it.
    /// </remarks>
    /// <returns>The refused positions, and the payloads to append in batch order.</returns>
    internal static async Task<(List<int> Refused, List<byte[]> Appended)> AdmitAsync(
        YelloDbContext dbContext,
        ITextMergeStrategy merge,
        ITextReplica replica,
        (Guid SpaceId, Guid TaskId, Guid AccountId) author,
        DescriptionBatch batch,
        CancellationToken cancellationToken)
    {
        // Every join binds a fresh identity, so a Task's bindings grow with each panel opened: read only the batch's.
        var named = batch.Changes
            .Select(payload => merge.DecodeChange(payload.Span))
            .Where(decoded => decoded is { Admission: ChangeAdmission.Admitted, Value: not null })
            .Select(decoded => decoded.Value!.Id.Origin.Value)
            .Distinct()
            .ToList();

        var owners = await dbContext.Set<TaskDescriptionOrigin>()
            .AsNoTracking()
            .Where(origin => origin.TaskId == author.TaskId && named.Contains(origin.Origin))
            .ToDictionaryAsync(origin => origin.Origin, origin => origin.AccountId, cancellationToken)
            .ConfigureAwait(false);

        var (refused, appended) = DescriptionReplica.Admit(
            merge,
            replica,
            batch,
            origin => !owners.TryGetValue(origin, out var owner) || owner == author.AccountId);

        foreach (var origin in appended.Select(change => change.Id.Origin.Value).Distinct().Where(origin => !owners.ContainsKey(origin)))
        {
            dbContext.Set<TaskDescriptionOrigin>().Add(new TaskDescriptionOrigin { SpaceId = author.SpaceId, TaskId = author.TaskId, Origin = origin, AccountId = author.AccountId });
        }

        return (refused, [.. appended.Select(change => change.Encoded.ToArray())]);
    }

    /// <summary>
    /// What a rejoin under a held identity comes to, given the Task's read: the read, when the identity is bound to the
    /// Account for the Task.
    /// </summary>
    /// <returns>The outcome.</returns>
    internal static async Task<DescriptionRejoin> RejoinAsync(
        YelloDbContext dbContext,
        Task<DescriptionRead?> reading,
        Guid taskId,
        Guid origin,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        if (await reading.ConfigureAwait(false) is not { } read)
        {
            return new DescriptionRejoin(DescriptionRejoinOutcome.NotFound, null);
        }

        var held = await dbContext.Set<TaskDescriptionOrigin>()
            .AsNoTracking()
            .AnyAsync(binding => binding.TaskId == taskId && binding.Origin == origin && binding.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        return held
            ? new DescriptionRejoin(DescriptionRejoinOutcome.Rejoined, read)
            : new DescriptionRejoin(DescriptionRejoinOutcome.NotHeld, null);
    }

    /// <summary>
    /// Binds an identity the channel has just allocated to the joining Account.
    /// </summary>
    /// <returns><c>false</c> when the Task went between the read and the binding, so nothing was bound.</returns>
    internal static async Task<bool> BindAsync(YelloDbContext dbContext, Guid spaceId, Guid taskId, Guid origin, Guid accountId, CancellationToken cancellationToken)
    {
        // A fresh identity: no other binding can name it, so no lock is needed to bind it.
        var binding = dbContext.Set<TaskDescriptionOrigin>().Add(new TaskDescriptionOrigin { SpaceId = spaceId, TaskId = taskId, Origin = origin, AccountId = accountId });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: ForeignKeyViolationErrorNumber })
        {
            // The Task's key refused it: the Task was deleted after the read. Any other failure is the frame's to end.
            binding.State = EntityState.Detached;

            return false;
        }
    }
}
