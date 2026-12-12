using Microsoft.Extensions.Logging;
using Yello.Application.Tasks;
using Yello.Infrastructure.Persistence;

namespace Yello.Infrastructure.Tasks;

/// <summary>
/// Collects the request's Board-visible Task changes and tells them in-process, as one set, once its unit of work has
/// committed.
/// </summary>
/// <remarks>
/// The <see cref="TaskDeletionPublisher"/> shape: told <see cref="Committed"/> after the transaction commits and
/// <see cref="Discarded"/> when it ends without committing. Scoped with the request.
/// </remarks>
/// <param name="spaceScope">The request's Space scope, which names the Space every change in it was made in.</param>
/// <param name="subscribers">Every registered subscriber.</param>
/// <param name="logger">The publish log.</param>
internal sealed partial class TaskChangePublisher(
    SpaceScope spaceScope,
    IEnumerable<ITaskChangeSubscriber> subscribers,
    ILogger<TaskChangePublisher> logger)
    : ITaskChanges
{
    private readonly HashSet<Guid> _pending = [];

    private Guid? _spaceId;

    /// <inheritdoc />
    public void Record(IEnumerable<Guid> taskIds)
    {
        ArgumentNullException.ThrowIfNull(taskIds);

        // Only a Space-scoped unit of work writes a Task, so the scope is narrowed whenever this is called.
        if (spaceScope.SpaceId is not { } spaceId)
        {
            return;
        }

        _spaceId = spaceId;

        _pending.UnionWith(taskIds);
    }

    /// <summary>
    /// The unit of work has committed: tell what it recorded, once.
    /// </summary>
    internal void Committed()
    {
        if (_spaceId is not { } spaceId || _pending.Count == 0)
        {
            return;
        }

        var changed = new TasksChanged(spaceId, [.. _pending]);

        _pending.Clear();

        foreach (var subscriber in subscribers)
        {
            try
            {
                subscriber.OnTasksChanged(changed);
            }
            // The write is committed: a subscriber's unforeseen failure must neither reach the request's answer nor stop the
            // other subscribers.
#pragma warning disable S2221 // "Catch a list of specific exception subtype or use exception filters"
            catch (Exception exception) when (exception is not OutOfMemoryException)
#pragma warning restore S2221
            {
                SubscriberFailed(logger, spaceId, changed.TaskIds.Count, exception);
            }
        }
    }

    /// <summary>
    /// The unit of work ended without committing: what it recorded never happened.
    /// </summary>
    internal void Discarded() => _pending.Clear();

    [LoggerMessage(
        EventId = 1061,
        Level = LogLevel.Warning,
        Message = "A Task change subscriber failed for {Count} Tasks in Space {SpaceId}; the change itself is committed.")]
    private static partial void SubscriberFailed(ILogger logger, Guid spaceId, int count, Exception exception);
}
