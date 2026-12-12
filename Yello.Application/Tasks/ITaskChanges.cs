namespace Yello.Application.Tasks;

/// <summary>
/// Collects the Tasks the request's unit of work changed in a way a Board or a List View shows, to tell the Space's open
/// channels once it commits.
/// </summary>
/// <remarks>
/// <b>Told after the commit and only after it</b>, as <see cref="ITaskDeletions"/> is: a write that rolled back tells nobody.
/// A description append records nothing, because no card shows the description.
/// </remarks>
public interface ITaskChanges
{
    /// <summary>
    /// Records that this unit of work changed the Tasks, in the Space it is scoped to. Recording one twice tells it once.
    /// </summary>
    /// <param name="taskIds">The Tasks.</param>
    void Record(IEnumerable<Guid> taskIds);
}

/// <summary>
/// Tasks of one Space whose Board-visible fields a committed unit of work changed.
/// </summary>
/// <param name="SpaceId">The Space.</param>
/// <param name="TaskIds">The Tasks.</param>
public sealed record TasksChanged(Guid SpaceId, IReadOnlyList<Guid> TaskIds);

/// <summary>
/// Receives each <see cref="TasksChanged"/> after its transaction commits, in-process.
/// </summary>
/// <remarks>
/// A subscriber runs on the writing request's thread after the commit, so it must not fail the request or wait on I/O.
/// </remarks>
public interface ITaskChangeSubscriber
{
    /// <summary>
    /// Called once for each committed unit of work that changed any Task's Board-visible fields.
    /// </summary>
    /// <param name="changed">The Space and the Tasks.</param>
    void OnTasksChanged(TasksChanged changed);
}
