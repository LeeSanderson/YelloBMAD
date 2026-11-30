using Microsoft.Extensions.Logging;
using Yello.Application.Tasks;
using Yello.Infrastructure.Persistence;

namespace Yello.Infrastructure.Tasks;

/// <summary>
/// Collects the request's Task deletions and tells them in-process once its unit of work has committed.
/// </summary>
/// <remarks>
/// <para>
/// <b>The <c>MembershipChangePublisher</c> shape</b>: the Space-scoped unit of work calls <see cref="Committed"/> after its
/// transaction has committed and <see cref="Discarded"/> when it ends without committing, so a deletion that rolled back
/// tells nobody. Scoped with the request; nothing outlives it.
/// </para>
/// <para>
/// <b>A subscriber that throws is logged and the rest still run</b>: the deletion is already committed, and the request's
/// answer must say so.
/// </para>
/// </remarks>
/// <param name="spaceScope">The request's Space scope, which names the Space every deletion in it was made in.</param>
/// <param name="subscribers">Every registered subscriber.</param>
/// <param name="logger">The publish log.</param>
internal sealed partial class TaskDeletionPublisher(
    SpaceScope spaceScope,
    IEnumerable<ITaskDeletionSubscriber> subscribers,
    ILogger<TaskDeletionPublisher> logger)
    : ITaskDeletions
{
    private readonly List<TaskDeleted> _pending = [];

    /// <inheritdoc />
    public void Record(Guid taskId)
    {
        // Only a Space-scoped unit of work deletes a Task, so the scope is narrowed whenever this is called.
        if (spaceScope.SpaceId is not { } spaceId)
        {
            return;
        }

        var deleted = new TaskDeleted(spaceId, taskId);

        if (!_pending.Contains(deleted))
        {
            _pending.Add(deleted);
        }
    }

    /// <summary>
    /// The unit of work has committed: tell what it recorded, once.
    /// </summary>
    internal void Committed()
    {
        var told = _pending.ToList();

        _pending.Clear();

        foreach (var deleted in told)
        {
            foreach (var subscriber in subscribers)
            {
                Deliver(subscriber, deleted);
            }
        }
    }

    /// <summary>
    /// The unit of work ended without committing: what it recorded never happened.
    /// </summary>
    internal void Discarded() => _pending.Clear();

    [LoggerMessage(
        EventId = 1059,
        Level = LogLevel.Warning,
        Message = "A Task deletion subscriber failed for Task {TaskId} in Space {SpaceId}; the deletion itself is committed.")]
    private static partial void SubscriberFailed(ILogger logger, Guid taskId, Guid spaceId, Exception exception);

    private void Deliver(ITaskDeletionSubscriber subscriber, TaskDeleted deleted)
    {
        try
        {
            subscriber.OnTaskDeleted(deleted);
        }
        // The deletion is committed: a subscriber's unforeseen failure must neither reach the request's answer nor stop the
        // other subscribers, as in MembershipChangePublisher.
#pragma warning disable S2221 // "Catch a list of specific exception subtype or use exception filters"
        catch (Exception exception) when (exception is not OutOfMemoryException)
#pragma warning restore S2221
        {
            SubscriberFailed(logger, deleted.TaskId, deleted.SpaceId, exception);
        }
    }
}
