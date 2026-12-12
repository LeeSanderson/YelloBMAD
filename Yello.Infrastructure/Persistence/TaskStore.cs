using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Yello.Application.Tasks;
using Yello.Domain;
using Yello.Domain.Tasks;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Creates, reads, edits, moves and deletes Tasks, and the Labels applied to them, inside the request's Space-scoped unit
/// of work. Stories 2.2, 2.3, 2.4, 2.5 and 2.6.
/// </summary>
/// <remarks>
/// <para>
/// <b>No <c>Where</c> on <c>SpaceId</c>, anywhere.</b> Both isolation layers are already narrowed to the
/// request's Space (see <see cref="StatusDefinitionReader"/>), so a Project or Task in another Space is
/// invisible here exactly as one that never existed is - and the creation answers <c>null</c> for it before
/// any insert, so the composite foreign key is never the thing that refuses it (a <c>500</c>).
/// </para>
/// <para>
/// <b>A creation's and a Status edit's position key is the column's last plus one</b> (<see cref="PositionKey.After"/>),
/// and <b>every writer that places a key takes the same lock first</b>: the Project's Tasks lock - an application lock
/// named for the request's Space and the Project (<see cref="ApplicationLocks"/>, story 2.9). Until story 2.9 it was the
/// Project's Tasks under <c>UPDLOCK, HOLDLOCK</c>, whose last key could lie in another Space. A creation takes it in the
/// pipeline (the Tasks-per-Project bound, <see cref="BoundCounter"/>); a Status change takes it here, in
/// <see cref="EditAsync"/>. So an edit and a creation into one column, or two edits, queue at that lock, and the second -
/// reading the last key in a statement of its own after it, under <c>READ_COMMITTED_SNAPSHOT</c> the last committed
/// state - reads the first's key as the last (story 2.3 Task 6, AC9).
/// </para>
/// <para>
/// <b>Why the Project's lock and not only the column's.</b> One lock per Project means every key placer takes it once,
/// before any row lock, and none can hold one column while waiting on another that the first holds. A Status change
/// names a column it does not hold yet; column locks would need two in a varying order and could deadlock.
/// </para>
/// <para>
/// <b>Applying Labels locks them first</b> (story 2.4, AC10): the submitted Labels are read under
/// <c>UPDLOCK</c> on the clustered key that a deletion locks too (<see cref="LabelStore"/> says why it is
/// named) - raw SQL composed onto the <c>Label</c> set, so the query filter and the security
/// policy both still narrow it - and a set with any Label missing is refused before a <c>TaskLabel</c> row is
/// written, so the composite foreign key never answers it as a <c>500</c>. A deletion that committed first is then
/// simply missing; one that comes second waits on the Label lock and then finds the application
/// (<see cref="LabelStore"/>). <b>Every id is read plainly first</b> (story 3.4, AC10): a Task or a Label that is missing
/// or another Space's is refused before any lock is taken. <b>Lock order</b>: an edit takes the Project's Tasks lock (a
/// Status change only), then the Task's own row, then the Labels in the server's id order, then each Label's applications
/// lock (<see cref="ApplicationLocks.LabelApplications"/>) in the same order, then reads the Task's <c>TaskLabel</c> rows;
/// a deletion takes the Label, then its applications lock. Label before the applications lock in both, and a deletion never
/// takes a Task lock, so the two cannot wait on each other in a cycle - measured by the story's race cases, which
/// hold each side's lock and wait on the other. The Task row lock serialises two Labels edits of one Task, so the
/// whole-set replacement stays one request's set.
/// </para>
/// <para>
/// <b>A deletion takes the edit's locks in the edit's order</b> (story 2.5, open question 5): the Project's Tasks lock
/// first - the one a creation's bound count and a Status edit take - then the Task's own row on its clustered key
/// (<c>INDEX(1)</c>, the Labels edit's Task lock), then the delete; the database's <c>TaskLabel</c> cascade removes the
/// applications inside that statement. The Project's lock before the row, as every key placer: a Status edit holds the
/// lock and then writes the row, so a deletion that locked the row first would hold what the edit needs while waiting for
/// what it has. A Label deletion takes the Label and then its <c>TaskLabel</c> range and never a
/// Task lock, so it queues behind the cascade's removed rows and never cycles. A deletion writes no position key and
/// renumbers no sibling (AD-15). Measured by story 2.5's RACE-T1..T5, which hold each side and wait on the other.
/// </para>
/// <para>
/// <b>A move is the fourth key placer and takes the same locks in the same order</b> (story 2.6, AC11): the Project's
/// Tasks lock, then the Task's own row on its clustered key (<c>INDEX(1)</c>), re-read under it - gone, or no longer in
/// the Project whose lock is held, is not found - then, only now, the
/// neighbour and the first key after it in the destination column, the moved Task left out. Its key is placed strictly
/// between the two (<see cref="PositionKey.Between"/>) and only its own row is written; no sibling's key ever changes
/// (AD-15). A move to where the Task already is writes nothing but still took the locks. Measured by story 2.6's
/// RACE-M1..M8, which hold each side and wait on the other: reading the neighbours before the lock (in 2.6, before the
/// range, or the range without its hints) is caught 3/3 by the read race (RACE-M2); the row's <c>INDEX(1)</c> and its
/// <c>UPDLOCK, HOLDLOCK</c> are each masked 0/3 - the Project's lock already serialises every key placer - and kept as the
/// row lock the Labels edit and the deletion take too. Story 3.4's review dropped <c>HOLDLOCK</c> from every point read:
/// a found row's U lock is held to commit without it, and on a key deleted meanwhile it range-locked up to the next key,
/// which can be another Space's. A Status edit takes no row lock: it re-reads the row under the
/// Project's lock.
/// </para>
/// <para>
/// <b>A move between Projects is the fifth key placer and a writer of a Task's Project.</b> It takes both Projects'
/// Tasks locks in the one sorted order (<see cref="ApplicationLocks.TakeProjectTasksAsync(YelloDbContext, IReadOnlyCollection{Guid}, CancellationToken)"/>),
/// never as two single takes, which would deadlock against the opposite move; then the Task's row on its clustered key,
/// re-read under it - gone, or no longer in the source - is not found; then the destination column's last key; then
/// <c>ProjectId</c>, <c>StatusId</c> and <c>PositionKey</c> in one <c>UPDATE</c>. Because a Task's Project can now change,
/// every writer that locked a Project by the Task's Project re-checks it under the row lock - the deletion here, and the
/// Status edit and the move within a Project by re-reading - and answers not found when the Task left: the lock it holds is
/// no longer the Task's. A Labels edit, an assignment and a title or due-date edit write nothing the move writes, and take
/// no Project lock.
/// </para>
/// <para>
/// <b>A bulk move of one Status between Projects is the sixth key placer and the other writer of a Task's Project.</b> It
/// takes the same two locks through the same sorted helper, then writes every Task of the Status in one set-based statement
/// (<see cref="TaskStatusMigration"/>, which the Status removals share), with no row lock of its own. The writers that re-check
/// a Task's Project under its old Project's lock behave the same against it as against the single move.
/// </para>
/// <para>
/// <b>The edit and move slices take the Project's lock before they check the Status</b> (<see cref="LockProjectAsync"/>),
/// because a Status can leave the set while they wait; the take here is then a re-entry of the same transaction-owned lock,
/// kept so the store stays safe on its own. The lock order is unchanged: the Project's lock, then the Task row, then Labels.
/// </para>
/// <para>
/// <b>Saves its own effect</b>, as every store does, so the idempotency record is the only thing the
/// pipeline flushes after it (<see cref="IdempotencyStore"/>).
/// </para>
/// </remarks>
/// <param name="dbContext">The request's unit of work.</param>
/// <param name="identifiers">Produces the Task's identity (AR-34).</param>
/// <param name="clock">Stamps the creation instant.</param>
/// <param name="changes">Told which Tasks each write changed, for open Boards once the unit of work commits.</param>
internal sealed class TaskStore(YelloDbContext dbContext, IIdentifierGenerator identifiers, TimeProvider clock, ITaskChanges? changes = null)
    : ITaskStore
{
    /// <inheritdoc />
    public async Task<TaskItem?> CreateAsync(
        Guid spaceId,
        Guid projectId,
        Guid statusId,
        string title,
        CancellationToken cancellationToken)
    {
        var visible = await dbContext.Projects
            .AnyAsync(project => project.Id == projectId, cancellationToken)
            .ConfigureAwait(false);

        if (!visible)
        {
            return null;
        }

        var last = await dbContext.Tasks
            .Where(task => task.ProjectId == projectId && task.StatusId == statusId)
            .OrderByDescending(task => task.PositionKey)
            .Select(task => task.PositionKey)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var task = new TaskItem
        {
            Id = identifiers.Next(),
            SpaceId = spaceId,
            ProjectId = projectId,
            StatusId = statusId,
            Title = title,
            PositionKey = PositionKey.After(last),
            CreatedAt = clock.GetUtcNow(),
        };

        dbContext.Tasks.Add(task);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Changed(task.Id);

        return task;
    }

    /// <inheritdoc />
    public Task<TaskItem?> FindAsync(Guid taskId, CancellationToken cancellationToken) =>
        dbContext.Tasks
            .AsNoTracking()
            .SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken);

    /// <inheritdoc />
    public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken) =>
        ApplicationLocks.TakeProjectTasksAsync(dbContext, projectId, cancellationToken);

    /// <inheritdoc />
    public Task LockProjectsAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectIds);

        return ApplicationLocks.TakeProjectTasksAsync(dbContext, projectIds, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ProjectExistsAsync(Guid projectId, CancellationToken cancellationToken) =>
        dbContext.Projects
            .AsNoTracking()
            .AnyAsync(project => project.Id == projectId, cancellationToken);

    /// <inheritdoc />
    public async Task<TaskItem?> MoveToProjectAsync(
        Guid taskId,
        Guid sourceProjectId,
        Guid destinationProjectId,
        Guid statusId,
        CancellationToken cancellationToken)
    {
        // Re-entries of locks the slice already holds, in the same sorted order, so the store stays safe on its own.
        await ApplicationLocks.TakeProjectTasksAsync(dbContext, [sourceProjectId, destinationProjectId], cancellationToken).ConfigureAwait(false);

        var task = await dbContext.Tasks
            .FromSql($"SELECT * FROM dbo.[Task] WITH (UPDLOCK, INDEX(1)) WHERE Id = {taskId}")
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (task is null || task.ProjectId != sourceProjectId)
        {
            return null;
        }

        // The destination column's last key, read only now that its lock is held: never derived from the Task's key in the
        // source, which says nothing about what the destination column holds.
        var last = await dbContext.Database
            .SqlQuery<string?>($"SELECT MAX(PositionKey) AS [Value] FROM dbo.[Task] WHERE ProjectId = {destinationProjectId} AND StatusId = {statusId}")
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);

        task.ProjectId = destinationProjectId;
        task.StatusId = statusId;
        task.PositionKey = PositionKey.After(last);

        return await SavedAsync(task, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<int> CountInStatusAsync(Guid projectId, Guid statusId, CancellationToken cancellationToken) =>
        dbContext.Tasks
            .AsNoTracking()
            .CountAsync(task => task.ProjectId == projectId && task.StatusId == statusId, cancellationToken);

    /// <inheritdoc />
    public async Task<int> MoveStatusToProjectAsync(
        Guid sourceProjectId,
        Guid sourceStatusId,
        Guid destinationProjectId,
        Guid destinationStatusId,
        CancellationToken cancellationToken)
    {
        // Re-entries of locks the slice already holds, in the same sorted order, so the store stays safe on its own.
        await ApplicationLocks.TakeProjectTasksAsync(dbContext, [sourceProjectId, destinationProjectId], cancellationToken).ConfigureAwait(false);

        return await TaskStatusMigration
            .MigrateAsync(dbContext, (sourceProjectId, sourceStatusId), (destinationProjectId, destinationStatusId), changes, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<TaskItem?> EditAsync(Guid taskId, TaskEdit edit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(edit);

        return ApplyAsync(taskId, edit, cancellationToken);
    }

    private async Task<TaskItem?> ApplyAsync(Guid taskId, TaskEdit edit, CancellationToken cancellationToken)
    {
        // A locking read (story 2.9, AC13, open question 18): under READ_COMMITTED_SNAPSHOT a plain read would see the last
        // committed row while a deletion that has already deleted it is uncommitted, and the edit would go on to a 400 or a
        // 0-row UPDATE (a 500). READCOMMITTEDLOCK waits for that writer, as every read did before RCSI, and releases its
        // shared lock at the statement's end, so it adds no lock to the order the key placers keep. A deletion that has
        // locked the row (UPDLOCK, compatible with this read) but not yet deleted it leaves the UPDATE touching no row; the
        // save answers that as not found.
        var task = await dbContext.Tasks
            .FromSql($"SELECT * FROM dbo.[Task] WITH (READCOMMITTEDLOCK) WHERE Id = {taskId}")
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (task is null)
        {
            return null;
        }

        // Any Status named takes the lock, the Task's current one included: the Status read before the lock may
        // be one that a move still uncommitted is about to replace, and this edit, coming after it, must win.
        if (edit.StatusId is { } statusId)
        {
            var last = await LastKeyUnderTheProjectLockAsync(task.ProjectId, statusId, cancellationToken).ConfigureAwait(false);

            // Re-read under the lock: another edit may have moved this Task while this one waited.
            var entry = dbContext.Entry(task);
            await entry.ReloadAsync(cancellationToken).ConfigureAwait(false);

            if (entry.State == EntityState.Detached)
            {
                return null;
            }

            if (task.StatusId != statusId)
            {
                task.StatusId = statusId;
                task.PositionKey = PositionKey.After(last);
            }
        }

        if (edit.Title is { } title)
        {
            task.Title = title;
        }

        if (edit.ChangesDueDate)
        {
            task.DueDate = edit.DueDate;
        }

        return await SavedAsync(task, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<bool> ReplaceLabelsAsync(Guid taskId, IReadOnlyList<Guid> labelIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(labelIds);

        return RecordedAsync(ReplaceAsync(taskId, labelIds, cancellationToken), taskId, replaced => replaced);
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> LabelIdsOfAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        TaskLabelReads.LabelIdsOfAsync(dbContext, taskIds, cancellationToken);

    private async Task<bool> ReplaceAsync(Guid taskId, IReadOnlyList<Guid> labelIds, CancellationToken cancellationToken)
    {
        // Plain reads under both isolation layers first (story 3.4, AC10): a Task or a Label that is missing or another
        // Space's is answered before any lock is taken, because a locking point read on a missing key locks the next key,
        // which can be another Space's.
        if (!await VisibleAsync(taskId, labelIds, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // The Task's own row, under UPDLOCK on its clustered key: two edits of one Task's Labels queue
        // here, so the second reads the first's applications as current and the set stored is exactly one request's -
        // never a merge of two, and never a second DELETE of a row the first already removed (a 500). No HOLDLOCK (story
        // 3.4 review): a found row's U lock is held to commit either way, and on a key deleted since the plain read it
        // would range-lock up to the next key, which can be another Space's.
        var owner = await dbContext.Tasks
            .FromSql($"SELECT * FROM dbo.[Task] WITH (UPDLOCK, INDEX(1)) WHERE Id = {taskId}")
            .AsNoTracking()
            .Select(task => new { task.SpaceId })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (owner is null)
        {
            return false;
        }

        var space = owner.SpaceId;

        if (labelIds.Count > 0)
        {
            // In the server's uniqueidentifier order, so two edits naming the same Labels in different orders lock
            // them in one order and cannot deadlock on each other. UPDLOCK without HOLDLOCK, as the Task's row above.
            var submitted = JsonSerializer.Serialize(labelIds.Order(ServerGuidOrder.Comparer));

            var visible = await dbContext.Labels
                .FromSql($"SELECT * FROM dbo.[Label] WITH (UPDLOCK, INDEX(1)) WHERE Id IN (SELECT CAST([value] AS uniqueidentifier) FROM OPENJSON({submitted}))")
                .AsNoTracking()
                .CountAsync(cancellationToken)
                .ConfigureAwait(false);

            if (visible != labelIds.Count)
            {
                return false;
            }

            // Each Label's applications lock, in the same order, which a deletion of that Label takes after its row lock
            // too: Label rows, then applications locks, in both writers.
            foreach (var labelId in labelIds.Distinct().Order(ServerGuidOrder.Comparer))
            {
                await ApplicationLocks.TakeLabelApplicationsAsync(dbContext, labelId, cancellationToken).ConfigureAwait(false);
            }
        }

        // A locking read (story 2.9, AC13): every writer of this Task's applications holds its row lock, taken above, but a
        // read that waits on an uncommitted application rather than reading past it keeps the set exactly the committed
        // one whatever wrote it - as before READ_COMMITTED_SNAPSHOT.
        var current = await dbContext.Set<TaskLabel>()
            .FromSql($"SELECT * FROM dbo.[TaskLabel] WITH (READCOMMITTEDLOCK) WHERE TaskId = {taskId}")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        dbContext.Set<TaskLabel>().RemoveRange(current.Where(application => !labelIds.Contains(application.LabelId)));

        var now = clock.GetUtcNow();

        dbContext.Set<TaskLabel>().AddRange(labelIds
            .Where(labelId => !current.Exists(application => application.LabelId == labelId))
            .Select(labelId => new TaskLabel { SpaceId = space, TaskId = taskId, LabelId = labelId, AppliedAt = now }));

        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await RecomputeFirstLabelNameAsync(taskId, cancellationToken).ConfigureAwait(false);

        return true;
    }

    /// <summary>
    /// Whether the Task and every submitted Label are visible in the request's Space, read with plain statements that take
    /// no lock (story 3.4, AC10).
    /// </summary>
    private async Task<bool> VisibleAsync(Guid taskId, IReadOnlyList<Guid> labelIds, CancellationToken cancellationToken)
    {
        var task = await dbContext.Tasks
            .AsNoTracking()
            .AnyAsync(candidate => candidate.Id == taskId, cancellationToken)
            .ConfigureAwait(false);

        if (!task)
        {
            return false;
        }

        if (labelIds.Count == 0)
        {
            return true;
        }

        var labels = await dbContext.Labels
            .AsNoTracking()
            .CountAsync(label => labelIds.Contains(label.Id), cancellationToken)
            .ConfigureAwait(false);

        return labels == labelIds.Count;
    }

    /// <summary>
    /// Sets the Task's List View Label sort key (story 2.10, AC13, open question 3 (a)) to the first name, in chip order, of
    /// the Labels it carries now - <c>NULL</c> when it carries none.
    /// </summary>
    /// <remarks>
    /// <b>One statement, after the replace, in the same unit of work</b>: its subquery reads the set this transaction just
    /// wrote, and the Task's row lock taken first in <see cref="ReplaceAsync"/> keeps every other Labels edit of the Task
    /// waiting until this one commits - so the key is always the final set's, never a snapshot from before it (story 2.9:
    /// <c>READ_COMMITTED_SNAPSHOT</c>). The order is <see cref="TaskLabelReads"/>' - name, then id, in the database's
    /// collation - so the first chip is the sort key. Composed through EF, so both isolation layers still narrow it.
    /// </remarks>
    private Task<int> RecomputeFirstLabelNameAsync(Guid taskId, CancellationToken cancellationToken) =>
        dbContext.Tasks
            .Where(task => task.Id == taskId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    task => task.FirstLabelName,
                    task => dbContext.Set<TaskLabel>()
                        .Where(application => application.TaskId == task.Id)
                        .Join(dbContext.Labels, application => application.LabelId, label => label.Id, (_, label) => label)
                        .OrderBy(label => label.Name)
                        .ThenBy(label => label.Id)
                        .Select(label => label.Name)
                        .FirstOrDefault()),
                cancellationToken);

    /// <inheritdoc />
    public async Task<TaskDeletion> DeleteAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var owner = await dbContext.Tasks
            .AsNoTracking()
            .Where(task => task.Id == taskId)
            .Select(task => new { task.ProjectId })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (owner is null)
        {
            return TaskDeletion.NotFound;
        }

        var project = owner.ProjectId;

        // The Project's Tasks lock, the one a creation's bound count takes, so every key placer meets on it.
        await TakeTheProjectRangeAsync(project, cancellationToken).ConfigureAwait(false);

        // The Task's own row, on the clustered key every other Task locker names. Gone by now (deleted while this waited
        // on the Project's lock) is not found - never Deleted, never a 500. No HOLDLOCK (story 3.4 review): on that
        // missing key it would range-lock up to the next key, which can be another Space's.
        var locked = await dbContext.Tasks
            .FromSql($"SELECT * FROM dbo.[Task] WITH (UPDLOCK, INDEX(1)) WHERE Id = {taskId}")
            .AsNoTracking()
            .Select(task => new { task.ProjectId })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // Moved into another Project while this waited on the old one's lock: the lock held is not the Task's any more.
        // Not found rather than a retry on the new Project, which would take a second Tasks lock out of the sorted order.
        if (locked is null || locked.ProjectId != project)
        {
            return TaskDeletion.NotFound;
        }

        var deleted = await dbContext.Tasks
            .Where(task => task.Id == taskId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        if (deleted == 0)
        {
            return TaskDeletion.NotFound;
        }

        Changed(taskId);

        return TaskDeletion.Deleted;
    }

    /// <inheritdoc />
    public Task<TaskMove> MoveAsync(Guid taskId, Guid statusId, Guid? afterTaskId, CancellationToken cancellationToken) =>
        RecordedAsync(MoveUnlessUnavailableAsync(taskId, statusId, afterTaskId, cancellationToken), taskId, move => move.Outcome == TaskMoveOutcome.Moved);

    private async Task<TaskMove> MoveUnlessUnavailableAsync(Guid taskId, Guid statusId, Guid? afterTaskId, CancellationToken cancellationToken)
    {
        var owner = await dbContext.Tasks
            .AsNoTracking()
            .Where(task => task.Id == taskId)
            .Select(task => new { task.ProjectId })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (owner is null)
        {
            return TaskMove.NotFound;
        }

        var project = owner.ProjectId;

        // The Project's lock before the row, as every key placer.
        await TakeTheProjectRangeAsync(project, cancellationToken).ConfigureAwait(false);

        // The Task's own row, on the clustered key every other Task locker names, read again under it: gone by now - or
        // no longer in the Project whose lock this holds - is not found, never Moved. No HOLDLOCK, as the deletion's.
        var task = await dbContext.Tasks
            .FromSql($"SELECT * FROM dbo.[Task] WITH (UPDLOCK, INDEX(1)) WHERE Id = {taskId}")
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (task is null || task.ProjectId != project)
        {
            return TaskMove.NotFound;
        }

        // The neighbours, read only now that the Project's lock is held: nothing in this Project can be placed, moved or
        // deleted until this commits, so the gap read here is the gap written into.
        var (available, lower) = await NeighbourKeyAsync(project, statusId, taskId, afterTaskId, cancellationToken).ConfigureAwait(false);

        if (!available)
        {
            return TaskMove.PositionUnavailable;
        }

        var upper = await SuccessorAsync(project, statusId, taskId, lower, cancellationToken).ConfigureAwait(false);

        // Already there: nothing to write, but the locks were still taken (story 2.6, open question 18).
        if (task.StatusId == statusId && SortsBetween(lower, task.PositionKey, upper))
        {
            return TaskMove.Moved(task);
        }

        if (Placed(lower, upper) is not { } key)
        {
            // No key fits the gap: refused in its own words (story 2.9, AC18), never a renumber of the siblings (AD-15).
            return TaskMove.PositionFull;
        }

        task.StatusId = statusId;
        task.PositionKey = key;

        return await dbContext.SaveUnlessGoneAsync(cancellationToken).ConfigureAwait(false) ? TaskMove.Moved(task) : TaskMove.NotFound;
    }

    private static bool SortsBetween(string? lower, string key, string? upper) =>
        (lower is null || string.CompareOrdinal(lower, key) < 0) && (upper is null || string.CompareOrdinal(key, upper) < 0);

    private static string? Placed(string? lower, string? upper)
    {
        try
        {
            return PositionKey.Between(lower, upper, RandomNumberGenerator.GetInt32);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The key the moved Task lands after: <c>null</c> for the top of the column, or the neighbour's key when it is a Task
    /// of the destination column of the same Project and not the moved Task itself; otherwise not available.
    /// </summary>
    private async Task<(bool Available, string? Key)> NeighbourKeyAsync(
        Guid projectId,
        Guid statusId,
        Guid movedTaskId,
        Guid? afterTaskId,
        CancellationToken cancellationToken)
    {
        if (afterTaskId is not { } after)
        {
            return (true, null);
        }

        var neighbour = await dbContext.Tasks
            .AsNoTracking()
            .Where(candidate => candidate.Id == after && candidate.Id != movedTaskId && candidate.ProjectId == projectId && candidate.StatusId == statusId)
            .Select(candidate => candidate.PositionKey)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return (neighbour is not null, neighbour);
    }

    /// <summary>
    /// The first key in one column of a Project after <paramref name="lower"/> - or the column's first key when it is
    /// <c>null</c> - leaving out the moved Task itself. Compared in the column's own collation (BIN2).
    /// </summary>
    private Task<string?> SuccessorAsync(Guid projectId, Guid statusId, Guid movedTaskId, string? lower, CancellationToken cancellationToken)
    {
        var column = dbContext.Tasks
            .AsNoTracking()
            .Where(task => task.ProjectId == projectId && task.StatusId == statusId && task.Id != movedTaskId);

        if (lower is not null)
        {
            column = column.Where(task => string.Compare(task.PositionKey, lower) > 0);
        }

        return column
            .OrderBy(task => task.PositionKey)
            .Select(task => task.PositionKey)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Takes the Project's Tasks lock, the one a creation's bound count takes (<see cref="BoundCounter"/>), so a deletion
    /// and a move meet a creation and a Status edit on it in one order. Story 2.9 made it an application lock of the
    /// Project's own: the <c>UPDLOCK, HOLDLOCK</c> range it replaced could lock another Space's first key.
    /// </summary>
    private Task TakeTheProjectRangeAsync(Guid projectId, CancellationToken cancellationToken) =>
        ApplicationLocks.TakeProjectTasksAsync(dbContext, projectId, cancellationToken);

    /// <summary>
    /// Takes the Project's Tasks lock - the one a creation's bound count takes - then reads the destination column's last
    /// key in a statement of its own, which sees every placement committed before the lock was granted. The row-level
    /// security policy narrows it to the request's Space; raw SQL lives only in this ring, and every value is a parameter.
    /// </summary>
    private async Task<string?> LastKeyUnderTheProjectLockAsync(Guid projectId, Guid statusId, CancellationToken cancellationToken)
    {
        await ApplicationLocks.TakeProjectTasksAsync(dbContext, projectId, cancellationToken).ConfigureAwait(false);

        return await dbContext.Database
            .SqlQuery<string?>($"SELECT MAX(PositionKey) AS [Value] FROM dbo.[Task] WHERE ProjectId = {projectId} AND StatusId = {statusId}")
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private void Changed(Guid taskId) => changes?.Record([taskId]);

    private async Task<TaskItem?> SavedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!await dbContext.SaveUnlessGoneAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        Changed(task.Id);

        return task;
    }

    private async Task<T> RecordedAsync<T>(Task<T> write, Guid taskId, Func<T, bool> changed)
    {
        var result = await write.ConfigureAwait(false);

        if (changed(result))
        {
            Changed(taskId);
        }

        return result;
    }
}
