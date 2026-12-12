using Microsoft.EntityFrameworkCore;
using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Domain.Spaces;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Writes a new Space's rows on the creation's unit of work, renames the active Space, and deletes it. Stories 3.1 and
/// 3.3; FR-5, FR-6, FR-7.
/// </summary>
/// <remarks>
/// <para>
/// <b>Creation saves its own effect</b>, as every store does, so the Account-scoped idempotency record the pipeline
/// writes next is the only change its save flushes.
/// </para>
/// <para>
/// <b>The rename and the deletion filter on the resolved Space's id, and that <c>WHERE</c> is the only thing scoping
/// them.</b> <c>Space</c> carries no row-level security policy and no query filter (open question 5 (a), recorded in the
/// AD-24 amendment). The id is <see cref="ActiveSpaceContext.SpaceId"/>, which the pipeline resolved from the route and
/// verified against a Membership - never a value from the body. These are the only bulk writes of a <c>Space</c> row in
/// the product, and two gates hold that (the AD-24 amendment of 2026-10-31).
/// </para>
/// <para>
/// <b>The deletion is one statement, run under the <c>SpaceId</c> key alone</b> (story 3.3, AC10). The database's
/// cascades do the rest - <c>Membership</c> (and through it <c>ApiToken</c>, so every Token bound to the Space goes in
/// the same transaction: AD-6, FR-36), <c>Project</c> (and through it <c>Task</c> and <c>TaskLabel</c>),
/// <c>StatusDefinition</c>, <c>Label</c>, <c>SpacePresence</c>, <c>IdempotencyRecord</c> and <c>Invitation</c> (story 4.1,
/// Lee's Q1: cascade). <c>Task → StatusDefinition</c>
/// and <c>TaskLabel → Label</c> are <c>NO ACTION</c>, which SQL Server checks at the end of the statement, after the
/// cascades have emptied both sides; the populated-Space slice case proves it. Child rows are never deleted by hand.
/// <c>AccessRefusal</c> carries no foreign key, so the refusals naming the Space outlive it (NFR-7); neither does
/// <c>OutboxMessage</c>, so an invitation email still unsent when its Space is deleted is still delivered, and its link
/// answers story 4.3's uniform "no longer valid".
/// </para>
/// <para>
/// <b>The deletion takes the Space's Projects-per-Space lock first</b> (open question 4 (a)), as a Project creation's bound
/// count takes it, so a creation that has counted finishes - and is deleted with the Space - before the deletion runs,
/// rather than meeting the foreign key afterwards; a creation queued behind the deletion meets the foreign key and is
/// answered the boundary's <c>404</c> by the pipeline.
/// </para>
/// <para>
/// <b>Every Member's <c>MembershipChanged</c> is recorded before the cascade</b>, while the rows still name them, and published
/// only once the deletion commits: each Member's open sync connection is closed rather than left open on a Space that is gone.
/// The Members are read under the Space's Memberships lock, taken after the Projects-per-Space lock, so a Member an
/// Invitation accept is inserting either commits first and is read here, or queues behind the deletion and meets the
/// foreign key.
/// </para>
/// </remarks>
/// <param name="dbContext">The request's unit of work.</param>
/// <param name="membershipChanges">Collects each Member's <c>MembershipChanged</c> for the publish after commit.</param>
internal sealed class SpaceStore(YelloDbContext dbContext, IMembershipChanges membershipChanges) : ISpaceStore
{
    /// <inheritdoc />
    public Task AddAsync(ProvisionedSpace provisioned, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provisioned);

        dbContext.Spaces.Add(provisioned.Space);
        dbContext.Memberships.Add(provisioned.OwnerMembership);
        dbContext.StatusDefinitions.AddRange(provisioned.Statuses);

        // No lease can exist on a Space that is being created, so nothing acts on it; it is published because every write
        // of a Membership is, after the creation's commit.
        membershipChanges.Record(provisioned.OwnerMembership.AccountId, provisioned.Space.Id);

        return dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> RenameAsync(ActiveSpaceContext context, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Split for S4457: the argument check above runs eagerly.
        return RenameCoreAsync(context.SpaceId, name, cancellationToken);
    }

    /// <inheritdoc />
    public Task<SpaceDeletion> DeleteAsync(ActiveSpaceContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return DeleteCoreAsync(context.SpaceId, cancellationToken);
    }

    private async Task<bool> RenameCoreAsync(Guid spaceId, string name, CancellationToken cancellationToken)
    {
        var renamed = await dbContext.Spaces
            .Where(space => space.Id == spaceId)
            .ExecuteUpdateAsync(set => set.SetProperty(space => space.Name, name), cancellationToken)
            .ConfigureAwait(false);

        return renamed != 0;
    }

    private async Task<SpaceDeletion> DeleteCoreAsync(Guid spaceId, CancellationToken cancellationToken)
    {
        await ApplicationLocks.TakeProjectsPerSpaceAsync(dbContext, cancellationToken).ConfigureAwait(false);
        await ApplicationLocks.TakeMembershipsAsync(dbContext, cancellationToken).ConfigureAwait(false);

        var members = await dbContext.Memberships
            .AsNoTracking()
            .Select(membership => membership.AccountId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var deleted = await dbContext.Spaces
            .Where(space => space.Id == spaceId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        if (deleted == 0)
        {
            return SpaceDeletion.NotFound;
        }

        foreach (var accountId in members)
        {
            membershipChanges.Record(accountId, spaceId);
        }

        return SpaceDeletion.Deleted;
    }
}
