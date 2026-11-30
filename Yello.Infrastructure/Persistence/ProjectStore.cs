using Microsoft.EntityFrameworkCore;
using Yello.Application.Tasks;
using Yello.Domain;
using Yello.Domain.Projects;
using Yello.Domain.Statuses;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Creates, renames, lists and deletes Projects inside the request's Space-scoped unit of work. Stories 2.1 and 2.5.
/// </summary>
/// <remarks>
/// <para>
/// <b>No <c>Where</c> on <c>SpaceId</c>, anywhere.</b> Both isolation layers are already narrowed to
/// the request's Space (see <see cref="StatusDefinitionReader"/>), so a Project in another Space is
/// invisible here exactly as one that never existed is.
/// </para>
/// <para>
/// <b>Rename writes one column.</b> <c>ExecuteUpdate</c> with a single <c>SetProperty</c> on
/// <c>Name</c>: the statement cannot touch the Space, and the database would refuse it if it did.
/// </para>
/// <para>
/// <b>A deletion takes the Space's Projects-per-Space lock, then locks the Project row, then the Project's Tasks lock,
/// then deletes</b> (story 2.5, open question 5; the two locks are application locks since story 2.9, where they were
/// key ranges). The Project's Tasks lock is what serialises it against a Task creation in that Project: a creation counts
/// under that lock in the pipeline (the Tasks-per-Project bound, <see cref="BoundCounter"/>), then reads the Project, then
/// inserts through the composite foreign key. Without it a deletion could commit between the creation's read and its insert, which
/// would meet the foreign key (547) as a <c>500</c>; with it the deletion waits, and then takes the new Task with it. A
/// creation queued behind a deletion finds no Project and answers the boundary's <c>404</c>. The row's update lock is
/// compatible with the shared lock the creation's foreign-key check takes, so the order cannot cycle - measured by story
/// 2.5's RACE-P1 and RACE-P2.
/// </para>
/// <para>
/// <b>Ordered statements in the request's one transaction.</b> The Project's Tasks (their Label applications cascade), its
/// Status delta, the Statuses it owns, then the Project. A single cascading <c>DELETE</c> of the Project cannot do it: an
/// owned Status's key to the Project is NO ACTION (a cascade would be a second path from <c>Space</c>, 1785), and a Task
/// references its Status NO ACTION too, so the Tasks must be gone before the Statuses they hold, and those before the
/// Project. Every statement carries <c>SpaceId</c> through both isolation layers, so none can leave the Space. Never
/// batched: atomicity wins, and the Task tables never escalate (LOCK_ESCALATION = DISABLE), so a large deletion holds rows,
/// not the tables other Spaces write to.
/// </para>
/// </remarks>
/// <param name="dbContext">The request's unit of work.</param>
/// <param name="identifiers">Produces the Project's identity (AC6).</param>
/// <param name="clock">Stamps the creation instant.</param>
/// <param name="deletions">Collects each Task a deletion takes, to tell its editors once the deletion commits.</param>
internal sealed class ProjectStore(YelloDbContext dbContext, IIdentifierGenerator identifiers, TimeProvider clock, ITaskDeletions? deletions = null)
    : IProjectStore
{
    /// <inheritdoc />
    public async Task<Project> CreateAsync(Guid spaceId, string name, CancellationToken cancellationToken)
    {
        var project = new Project
        {
            Id = identifiers.Next(),
            SpaceId = spaceId,
            Name = name,
            CreatedAt = clock.GetUtcNow(),
        };

        dbContext.Projects.Add(project);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return project;
    }

    /// <inheritdoc />
    public async Task<Project?> RenameAsync(Guid projectId, string name, CancellationToken cancellationToken)
    {
        var renamed = await dbContext.Projects
            .Where(project => project.Id == projectId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(project => project.Name, name), cancellationToken)
            .ConfigureAwait(false);

        if (renamed == 0)
        {
            return null;
        }

        return await dbContext.Projects
            .AsNoTracking()
            .SingleAsync(project => project.Id == projectId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, int>> TaskCountsAsync(CancellationToken cancellationToken) =>
        await dbContext.Tasks
            .AsNoTracking()
            .GroupBy(task => task.ProjectId)
            .Select(group => new { ProjectId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.ProjectId, row => row.Count, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public Task<int> TaskCountAsync(Guid projectId, CancellationToken cancellationToken) =>
        dbContext.Tasks.CountAsync(task => task.ProjectId == projectId, cancellationToken);

    /// <inheritdoc />
    public async Task<ProjectDeletion> DeleteAsync(Guid projectId, CancellationToken cancellationToken)
    {
        // A plain read under both isolation layers first (story 3.4, AC10): an id that is missing or another Space's takes
        // no lock, because a locking point read on a missing key locks the next key, which can be another Space's.
        var visible = await dbContext.Projects
            .AsNoTracking()
            .AnyAsync(project => project.Id == projectId, cancellationToken)
            .ConfigureAwait(false);

        if (!visible)
        {
            return ProjectDeletion.NotFound;
        }

        // The Space's Projects-per-Space lock first, as a creation's count takes it (story 2.9, open question 14 (a)), so a
        // deletion and a creation in one Space queue at one lock and no Space waits on another's.
        await ApplicationLocks.TakeProjectsPerSpaceAsync(dbContext, cancellationToken).ConfigureAwait(false);

        // UPDLOCK without HOLDLOCK (story 3.4 review): a found row's U lock is held to commit either way, and a Project
        // deleted while this waited on the Space's lock (a double submit) leaves a missing key, which HOLDLOCK would
        // range-lock up to the next key - another Space's.
        var locked = await dbContext.Projects
            .FromSql($"SELECT * FROM dbo.[Project] WITH (UPDLOCK, INDEX(1)) WHERE Id = {projectId}")
            .AsNoTracking()
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        if (locked == 0)
        {
            return ProjectDeletion.NotFound;
        }

        // The Project's Tasks lock, as a creation's bound count and every key placer take it, so the two meet on it (story
        // 2.9: a lock of its own, where a range scan's last key reached another Space).
        await ApplicationLocks.TakeProjectTasksAsync(dbContext, projectId, cancellationToken).ConfigureAwait(false);

        // Read under the Project's Tasks lock, so no Task can join the Project before the delete; bounded by the
        // Tasks-per-Project bound. Their editors are told once the deletion commits.
        var tasks = await dbContext.Tasks
            .AsNoTracking()
            .Where(task => task.ProjectId == projectId)
            .Select(task => task.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // In key order: a Task and a delta operation each reference a Status the Project owns, and an owned Status
        // references the Project, all NO ACTION, so each goes before what it references.
        await dbContext.Tasks
            .Where(task => task.ProjectId == projectId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await dbContext.Set<StatusDeltaOperation>()
            .Where(operation => operation.ProjectId == projectId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await dbContext.StatusDefinitions
            .Where(status => status.OwnerProjectId == projectId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var deleted = await dbContext.Projects
            .Where(project => project.Id == projectId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        if (deleted == 0)
        {
            return ProjectDeletion.NotFound;
        }

        foreach (var taskId in tasks)
        {
            deletions?.Record(taskId);
        }

        return ProjectDeletion.Deleted;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Project>> ListAsync(CancellationToken cancellationToken) =>
        await dbContext.Projects
            .AsNoTracking()
            .OrderBy(project => project.Name)
            .ThenBy(project => project.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
