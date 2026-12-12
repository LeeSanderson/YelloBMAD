namespace Yello.Client.Spaces;

/// <summary>
/// The Tasks this tab has written to since the last time other people's changes were counted: the server tells every
/// connection of the Space about a write, the writer's own included, and the tab's own write is not news to it.
/// </summary>
public sealed class OwnTaskWrites
{
    private readonly HashSet<Guid> _written = [];

    /// <summary>
    /// The tab is writing to a Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    public void Writing(Guid taskId) => _written.Add(taskId);

    /// <summary>
    /// The Tasks written to since the last call, which forgets them.
    /// </summary>
    /// <returns>The Tasks.</returns>
    public IReadOnlyCollection<Guid> Take()
    {
        var written = _written.ToList();

        _written.Clear();

        return written;
    }

    /// <summary>
    /// The Task a state-changing request is about, when its path or its answer's location names one.
    /// </summary>
    /// <param name="path">The request's path.</param>
    /// <param name="location">The answer's location, when it has one.</param>
    /// <returns>The Task, or <c>null</c>.</returns>
    internal static Guid? TaskOf(string path, Uri? location) =>
        IdAfterTasks(path) ?? (location is null ? null : IdAfterTasks(location.OriginalString));

    private static Guid? IdAfterTasks(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var at = Array.IndexOf(segments, "tasks");

        return at >= 0 && at + 1 < segments.Length && Guid.TryParse(segments[at + 1], out var taskId) ? taskId : null;
    }
}
