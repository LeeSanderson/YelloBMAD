namespace Yello.Application.Tasks;

/// <summary>
/// Collects the Tasks the request's unit of work deletes, to tell the sync channel once it commits, so every editor of a
/// deleted Task is told and its editing lease ends.
/// </summary>
/// <remarks>
/// <b>Told after the commit and only after it</b>, in-process, to every registered <see cref="ITaskDeletionSubscriber"/>:
/// a deletion that rolled back tells nobody. Never called from a handler's return path alone, because the pipeline commits
/// after the endpoint returns, and an editor told before the commit could be told of a deletion that never happened.
/// </remarks>
public interface ITaskDeletions
{
    /// <summary>
    /// Records that this unit of work deleted the Task, in the Space it is scoped to. Recording it twice tells once.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    void Record(Guid taskId);
}

/// <summary>
/// A Task was deleted: the Space and the Task.
/// </summary>
/// <param name="SpaceId">The Space.</param>
/// <param name="TaskId">The Task.</param>
public sealed record TaskDeleted(Guid SpaceId, Guid TaskId);

/// <summary>
/// Receives each <see cref="TaskDeleted"/> after its transaction commits, in-process.
/// </summary>
/// <remarks>
/// A subscriber runs on the deleting request's thread after the commit, so it must not fail the request or wait on I/O.
/// </remarks>
public interface ITaskDeletionSubscriber
{
    /// <summary>
    /// Called once for each Task the committed unit of work deleted.
    /// </summary>
    /// <param name="deleted">The deleted Task.</param>
    void OnTaskDeleted(TaskDeleted deleted);
}
