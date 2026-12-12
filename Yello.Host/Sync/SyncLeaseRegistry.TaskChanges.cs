using Yello.Contracts.Sync;

namespace Yello.Host.Sync;

internal sealed partial class SyncLeaseRegistry
{
    /// <summary>
    /// Tells every welcomed connection of the Space which of its Tasks changed, the writer's own included: another tab of the
    /// same person must not be left showing a stale Board. Each goes through <see cref="SyncConnection.Relay"/>, so a lease
    /// waiting on a decision holds it and an ended one never sends it. A connection of another Space is never in the
    /// audience it is read from.
    /// </summary>
    /// <param name="spaceId">The Space the write committed in.</param>
    /// <param name="taskIds">The Tasks.</param>
    internal void TasksChanged(Guid spaceId, IReadOnlyList<Guid> taskIds)
    {
        List<SyncConnection> audience = [];

        Guarded(() =>
        {
            if (_audience.TryGetValue(spaceId, out var held))
            {
                audience.AddRange(held);
            }
        });

        var frame = new TasksChangedFrame(taskIds);

        foreach (var connection in audience)
        {
            connection.Relay(frame);
        }

        SyncLog.TasksChanged(logger, spaceId, SyncFrameTypes.TasksChanged, taskIds.Count, audience.Count);
    }
}
