using Yello.Domain.Tasks;

namespace Yello.Application.Tasks.DeleteTask;

/// <summary>
/// Deletes one Task of the active Space, with the Labels applied to it, immediately and irreversibly. FR-23's request
/// path; story 2.5, AC1, AC3, AC7.
/// </summary>
/// <remarks>
/// <para>
/// <b>No trash and no restore</b> (PRD §6.2): the row is gone when this answers. The Labels stay; only their applications
/// to this Task go, by the database's cascade.
/// </para>
/// <para>
/// <b>No Role, no Space</b> (AR-3): the pipeline resolved the Space and checked <c>ManageTasks</c>. Another Space's Task
/// id matches nothing here, exactly like an id that never existed.
/// </para>
/// <para>
/// <b>A deletion is recorded, not announced</b>: the Task's editors are told only once the unit of work commits.
/// </para>
/// </remarks>
/// <param name="store">Deletes the Task.</param>
/// <param name="deletions">Collects the deletion, to tell the Task's editors after the commit.</param>
public sealed class DeleteTaskHandler(ITaskStore store, ITaskDeletions deletions)
{
    /// <summary>
    /// Deletes the Task.
    /// </summary>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>What the deletion came to.</returns>
    public async Task<TaskDeletion> HandleAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var deletion = await store.DeleteAsync(taskId, cancellationToken).ConfigureAwait(false);

        if (deletion == TaskDeletion.Deleted)
        {
            deletions.Record(taskId);
        }

        return deletion;
    }
}
