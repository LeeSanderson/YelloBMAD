using Microsoft.EntityFrameworkCore;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// The transaction-owned application locks that serialise one Space's Project creations and deletions, and one Project's
/// key placers - and nothing in any other Space. Story 2.9, AC17, open question 14 (a); <c>deferred-work.md:471</c>,
/// <c>:476-477</c>, <c>:541</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not key-range locks.</b> Both used to be <c>UPDLOCK, HOLDLOCK</c> range scans: the Projects-per-Space count over
/// <c>dbo.[Project]</c>, and "the Project's Task range" over the <c>(SpaceId, ProjectId, …)</c> index that every Task key
/// placer took. Row-level security narrows the rows a scan returns but not the keys it locks, and a serializable scan
/// locks the first key after its range too - which, at the edge of a Space's keys, is another Space's. Measured
/// (<c>BoardPagingTests</c> PG-16, PG-17): a Task creation in Space B queued on <c>LCK_M_RS_U</c> behind Space A's held
/// 5,000-Task Project deletion, and a Project creation in B behind A's Project count - cross-tenant waits, and timing
/// signals. An application lock named for the Space or the Project serialises exactly the writers that share it.
/// </para>
/// <para>
/// <b>Reads under them are plain statements.</b> Under <c>READ_COMMITTED_SNAPSHOT</c> a statement reads the last state
/// committed before it began, so a count or a last key read after the lock is granted sees every write of the holder that
/// released it. Every writer that a count or a key placement must see takes the same lock first.
/// </para>
/// <para>
/// <b>The names are ids, lower case</b> (<c>Yello/ProjectsPerSpace/{spaceId:D}</c>,
/// <c>Yello/ProjectTasks/{spaceId:D}/{projectId:D}</c>): resource names compare binary, so every taker spells them the same
/// way. Released when the request's transaction ends.
/// </para>
/// <para>
/// <b>Exclusive, except an assignment's hold on the Memberships lock</b>, which is Shared: the writers that can make a
/// Membership id stop naming a Membership - a removal, a leave, a Role change - take it Exclusive, so an assignment never
/// interleaves with one of them, while two assignments in one Space never wait on each other.
/// </para>
/// <para>
/// <b>Both carry the request's Space.</b> An application lock is a name, not a row: the security policy does not narrow it.
/// The Tasks-per-Project count takes the Project's lock from the route before anything has checked that the Project is the
/// caller's, so a name of the Project alone would let a request in Space B that names Space A's Project queue behind A's
/// writers - a cross-tenant wait, and a timing signal that the id exists (story 2.9 code review). Named for the request's
/// Space as well, B's request takes a lock of B's own and answers <c>404</c> at once. A Project's writers all run in its
/// Space, so they still meet on one name.
/// </para>
/// </remarks>
internal static class ApplicationLocks
{
    private const string ExclusiveMode = "Exclusive";

    private const string SharedMode = "Shared";

    /// <summary>
    /// The lock one Space's Project creations (the Projects-per-Space count) and Project deletions take.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The resource name.</returns>
    internal static string ProjectsPerSpace(Guid spaceId) => $"Yello/ProjectsPerSpace/{spaceId:D}";

    /// <summary>
    /// The lock every key placer of one Project's Tasks takes first - a creation (the Tasks-per-Project count), a Status
    /// edit, a move, a Task deletion - and a Project deletion before it removes them. Named for the requesting Space too.
    /// </summary>
    /// <param name="spaceId">The request's Space.</param>
    /// <param name="projectId">The Project.</param>
    /// <returns>The resource name.</returns>
    internal static string ProjectTasks(Guid spaceId, Guid projectId) => $"Yello/ProjectTasks/{spaceId:D}/{projectId:D}";

    /// <summary>
    /// The lock that one Label's applications and its deletion both take (story 3.4, AC10; <c>deferred-work.md:606</c>).
    /// </summary>
    /// <remarks>
    /// It replaces the deletion's serialisable <c>TaskLabel</c> range read, which named no Space and so locked the first
    /// key after the Label's range - another Space's application at the edge of its keys. The name carries the request's
    /// Space, and it is taken only for a Label already seen by a plain read under both isolation layers, so no Space
    /// ever waits on a name another Space takes.
    /// </remarks>
    /// <param name="spaceId">The request's Space.</param>
    /// <param name="labelId">The Label, visible in that Space.</param>
    /// <returns>The resource name.</returns>
    internal static string LabelApplications(Guid spaceId, Guid labelId) => $"Yello/LabelApplications/{spaceId:D}/{labelId:D}";

    /// <summary>
    /// The lock one Account's Space creations (the Spaces-per-Account count) take. Story 3.1, AC11.
    /// </summary>
    /// <remarks>
    /// Named for the Account alone, because the count is the Account's own across every Space it belongs to. Another
    /// Account's creation takes a lock of its own and never waits here.
    /// </remarks>
    /// <param name="accountId">The acting Account.</param>
    /// <returns>The resource name.</returns>
    internal static string SpacesPerAccount(Guid accountId) => $"Yello/SpacesPerAccount/{accountId:D}";

    /// <summary>
    /// The lock one Space's Invitation issues take before they read whether the address is already a Member or already
    /// invited there. Story 4.1, the story's Locking section.
    /// </summary>
    /// <remarks>
    /// Named for the request's Space only - never for the address, which the caller could use to probe another Space's
    /// writers - so no Space ever waits on a name another Space takes.
    /// </remarks>
    /// <param name="spaceId">The request's Space.</param>
    /// <returns>The resource name.</returns>
    internal static string InvitationsOf(Guid spaceId) => $"Yello/Invitations/{spaceId:D}";

    /// <summary>
    /// The lock one Space's Membership Role changes take before their guarded statement. Story 4.4, AC11, Q17 (a).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Named for the request's Space only, so no Space ever waits on a name another Space takes. The removal, the leave,
    /// the ownership swap, the Invitation accept and the Space deletion take it too, so a Space deletion reads every Member
    /// a concurrent accept could add.
    /// </para>
    /// <para>
    /// <b>The order, for every taker that holds another:</b> <see cref="InvitationsOf"/> or <see cref="ProjectsPerSpace"/>
    /// first, then this one. The accept takes the Invitations lock and then this; the Space deletion takes the Projects-per-Space
    /// lock and then this. Nothing takes either of those after this one, so none of them can wait on another in a cycle.
    /// </para>
    /// </remarks>
    /// <param name="spaceId">The request's Space.</param>
    /// <returns>The resource name.</returns>
    internal static string MembershipsOf(Guid spaceId) => $"Yello/Memberships/{spaceId:D}";

    /// <summary>
    /// The lock that orders a change of one Space's default Statuses against every Project's own Status write.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Exclusive for a Space-level change, Shared for a Project's delta write</b>, which takes it before its Project's
    /// lock: a Project's name check and a Space-level name change never interleave, and two Projects' writes never wait on
    /// each other.
    /// </para>
    /// <para>
    /// <b>The order, for every taker:</b> this lock, then <see cref="ProjectsPerSpace"/>, then <see cref="ProjectTasks"/>,
    /// several of them only through <see cref="TakeProjectTasksAsync(YelloDbContext, IReadOnlyCollection{Guid}, CancellationToken)"/>.
    /// A Space-level removal takes all three, the last for every Project whose set holds the Status; a Project delta write
    /// takes this one Shared and its own Tasks lock; a Project deletion takes the Project list and its Tasks lock; a move of a
    /// Task, or of every Task of one Status, between Projects takes only its two Projects' Tasks locks, through the sorted
    /// overload. Nothing
    /// takes this lock after either of the others, and nothing takes the Project list after a Tasks lock, so no two takers
    /// can wait on each other in a cycle.
    /// </para>
    /// <para>
    /// <b>Task writers never take it.</b> They take only their Project's Tasks lock, which a Space-level removal holds for
    /// every Project it takes the Status from, so a Task write queued behind the removal reads the set after it commits.
    /// </para>
    /// </remarks>
    /// <param name="spaceId">The request's Space.</param>
    /// <returns>The resource name.</returns>
    internal static string StatusDefaults(Guid spaceId) => $"Yello/StatusDefaults/{spaceId:D}";

    /// <summary>
    /// Takes the request's Space's Status-defaults lock exclusively, as a change of the Space's default Statuses does.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeStatusDefaultsAsync(YelloDbContext dbContext, CancellationToken cancellationToken) =>
        TakeAsync(dbContext, StatusDefaults(StatusDefaultsSpaceOf(dbContext)), cancellationToken);

    /// <summary>
    /// Takes the request's Space's Status-defaults lock in Shared mode, as every Project delta write does before its
    /// Project's lock.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeStatusDefaultsSharedAsync(YelloDbContext dbContext, CancellationToken cancellationToken) =>
        TakeAsync(dbContext, StatusDefaults(StatusDefaultsSpaceOf(dbContext)), cancellationToken, SharedMode);

    private static Guid StatusDefaultsSpaceOf(YelloDbContext dbContext) =>
        dbContext.ScopedSpaceId ?? throw new InvalidOperationException("The Status-defaults lock is taken only inside a Space-scoped unit of work.");

    /// <summary>
    /// Takes the request's Space's Memberships lock.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeMembershipsAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("The Memberships lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, MembershipsOf(spaceId), cancellationToken);
    }

    /// <summary>
    /// Takes the request's Space's Memberships lock in Shared mode: compatible with every other Shared holder, and waiting
    /// while a removal, a leave or a Role change holds it.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeMembershipsSharedAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("The Memberships lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, MembershipsOf(spaceId), cancellationToken, SharedMode);
    }

    /// <summary>
    /// Takes the request's Space's Invitations lock.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeInvitationsAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("The Invitations lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, InvitationsOf(spaceId), cancellationToken);
    }

    /// <summary>
    /// Takes the acting Account's Spaces-per-Account lock.
    /// </summary>
    /// <param name="dbContext">
    /// Space creation's or Account deletion's unit of work, scoped to the Account and inside its transaction.
    /// </param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeSpacesPerAccountAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var accountId = dbContext.ScopedAccountId
            ?? throw new InvalidOperationException("The Spaces-per-Account lock is taken only inside an Account-scoped unit of work.");

        return TakeAsync(dbContext, SpacesPerAccount(accountId), cancellationToken);
    }

    /// <summary>
    /// Takes the request's Space's Projects-per-Space lock.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeProjectsPerSpaceAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("The Projects-per-Space lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, ProjectsPerSpace(spaceId), cancellationToken);
    }

    /// <summary>
    /// Takes one Project's Tasks lock, named for the request's Space and the Project.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="projectId">The Project.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeProjectTasksAsync(YelloDbContext dbContext, Guid projectId, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("A Project's Tasks lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, ProjectTasks(spaceId, projectId), cancellationToken);
    }

    /// <summary>
    /// Takes the Tasks lock of several Projects of the request's Space, always in the ordinal order of their lock names,
    /// so two writers that each need several - a Space-level removal, and a move of Tasks between two Projects - never take
    /// them in opposite orders.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="projectIds">The Projects.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static async Task TakeProjectTasksAsync(YelloDbContext dbContext, IReadOnlyCollection<Guid> projectIds, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("A Project's Tasks lock is taken only inside a Space-scoped unit of work.");

        foreach (var resource in projectIds.Distinct().Select(projectId => ProjectTasks(spaceId, projectId)).Order(StringComparer.Ordinal))
        {
            await TakeAsync(dbContext, resource, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Takes one Label's applications lock, named for the request's Space and the Label.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="labelId">The Label, already seen by a plain read in that Space.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeLabelApplicationsAsync(YelloDbContext dbContext, Guid labelId, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("A Label's applications lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, LabelApplications(spaceId, labelId), cancellationToken);
    }

    /// <summary>
    /// The lock a newcomer to one Space's live presence takes before it counts the Accounts present there, so two newcomers
    /// at the concurrent-Sessions bound cannot both count one place free.
    /// </summary>
    /// <remarks>
    /// Taken only on the newcomer path: an Account already present refreshes its own row and never waits here, so the lock
    /// serialises the rare first request of an Account, not every request in the Space.
    /// </remarks>
    /// <param name="spaceId">The request's Space.</param>
    /// <returns>The resource name.</returns>
    internal static string SpacePresenceOf(Guid spaceId) => $"Yello/SpacePresence/{spaceId:D}";

    /// <summary>
    /// Takes the request's Space's presence lock.
    /// </summary>
    /// <param name="dbContext">The request's unit of work, scoped to a Space and inside its transaction.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task TakeSpacePresenceAsync(YelloDbContext dbContext, CancellationToken cancellationToken)
    {
        var spaceId = dbContext.ScopedSpaceId
            ?? throw new InvalidOperationException("The presence lock is taken only inside a Space-scoped unit of work.");

        return TakeAsync(dbContext, SpacePresenceOf(spaceId), cancellationToken);
    }

    /// <summary>
    /// Takes a lock in <paramref name="mode"/>, exclusively by default, owned by the current transaction - waiting while
    /// another transaction holds it incompatibly. Throws when it cannot be granted (a deadlock victim), so the request fails
    /// rather than going on unserialised.
    /// </summary>
    private static Task TakeAsync(YelloDbContext dbContext, string resource, CancellationToken cancellationToken, string mode = ExclusiveMode) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            DECLARE @granted int;
            EXEC @granted = sp_getapplock @Resource = {resource}, @LockMode = {mode}, @LockOwner = 'Transaction';
            IF @granted < 0 THROW 51000, 'An application lock was not granted.', 1;
            """,
            cancellationToken);
}
