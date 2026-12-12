using Yello.Contracts.Sync;
using Yello.Domain;

namespace Yello.Host.Sync;

internal sealed partial class SyncLeaseRegistry
{
    // Every welcomed connection, by Space: the audience a change in who is present is told to.
    private readonly Dictionary<Guid, HashSet<SyncConnection>> _audience = [];

    // Who has each Task open, and under which Membership; a silenced connection is not among them.
    private readonly Dictionary<(Guid SpaceId, Guid TaskId), Dictionary<SyncConnection, Guid>> _present = [];

    // The one Task each connection said it has open, kept while it is silenced so it can come back.
    private readonly Dictionary<SyncConnection, PresenceHold> _holds = [];

    /// <summary>
    /// Sends the welcome and then, for every Task of the Space someone has open, one <c>presence</c> frame, and from then on
    /// tells the connection about every change: in one step, so no change can reach it before the welcome or fall between the
    /// snapshot and the first change after it.
    /// </summary>
    /// <param name="connection">The connection, once its lease is confirmed.</param>
    internal void Welcome(SyncConnection connection)
    {
        var spaceId = connection.Lease.SpaceId;

        Guarded(() =>
        {
            connection.Send(new WelcomeFrame(SyncProtocol.Current, StableCode.Of(connection.Lease.Role)));

            // An end departs under this gate after the lease records it, so an ended lease here has already departed.
            if (connection.Lease.HasEnded)
            {
                return;
            }

            if (!_audience.TryGetValue(spaceId, out var audience))
            {
                _audience[spaceId] = audience = [];
            }

            audience.Add(connection);
            Snapshot(connection);
        });
    }

    /// <summary>
    /// Sends a connection of the audience every Task's state again, once its lease stands after a decision: the states
    /// relayed while it was pending were dropped, and nothing else would send them before the next change on each Task.
    /// </summary>
    /// <param name="connection">The connection whose lease was re-issued.</param>
    internal void Resnapshot(SyncConnection connection) =>
        Guarded(() =>
        {
            if (_audience.TryGetValue(connection.Lease.SpaceId, out var audience) && audience.Contains(connection))
            {
                Snapshot(connection);
            }
        });

    /// <summary>
    /// The connection has the Task open, under the caller's Membership; it leaves any other Task it was present on. Saying it
    /// again for the same Task changes nothing, and answers the sender alone.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="taskId">The Task, read in the lease's Space.</param>
    /// <param name="membershipId">The caller's Membership in that Space.</param>
    internal void Present(SyncConnection connection, Guid taskId, Guid membershipId)
    {
        var key = (connection.Lease.SpaceId, taskId);

        Guarded(() =>
        {
            // A frame still being served when its connection ended must not bring back what the end departed.
            if (connection.Lease.HasEnded)
            {
                return;
            }

            if (_holds.TryGetValue(connection, out var held) && held.TaskId == taskId && !held.Silenced)
            {
                connection.Relay(new PresenceFrame(taskId, OthersFor(connection, _present[key])));
                return;
            }

            Withdraw(connection);

            _holds[connection] = new PresenceHold(taskId, membershipId, Silenced: false);
            Enter(connection, key, membershipId);
        });
    }

    /// <summary>
    /// The connection closed the Task; nothing changes when it was not present on it.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="taskId">The Task.</param>
    internal void Absent(SyncConnection connection, Guid taskId) =>
        Guarded(() =>
        {
            if (_holds.TryGetValue(connection, out var held) && held.TaskId == taskId)
            {
                Withdraw(connection);
            }
        });

    /// <summary>
    /// The connection sent nothing for the Presence silence deadline: its Presence leaves the others, and its connection
    /// stays.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void Silent(SyncConnection connection) =>
        Guarded(() =>
        {
            if (_holds.TryGetValue(connection, out var held) && !held.Silenced)
            {
                _holds[connection] = held with { Silenced = true };
                connection.MarkSilenced(true);
                Leave(connection, (connection.Lease.SpaceId, held.TaskId));
            }
        });

    /// <summary>
    /// A silenced connection was heard from again, so the Task it still has open counts it again.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void Heard(SyncConnection connection) =>
        Guarded(() =>
        {
            connection.MarkSilenced(false);

            if (_holds.TryGetValue(connection, out var held) && held.Silenced)
            {
                _holds[connection] = held with { Silenced = false };
                Enter(connection, (connection.Lease.SpaceId, held.TaskId), held.MembershipId);
            }
        });

    /// <summary>
    /// The Memberships counted on a Task now, for the cases that hold the registry without a socket to read frames from.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The Memberships, one per connection present.</returns>
    internal IReadOnlyList<Guid> PresentOn(Guid spaceId, Guid taskId)
    {
        IReadOnlyList<Guid> present = [];

        Guarded(() => present = _present.TryGetValue((spaceId, taskId), out var connections) ? [.. connections.Values] : []);

        return present;
    }

    /// <summary>
    /// The connection's lease ended or it closed: it leaves the Task it was present on and hears no more changes.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void Depart(SyncConnection connection) => Guarded(() => DepartGuarded(connection));

    // Every connection with the Task open, a silenced one included: silence drops it from the count, not from the panel.
    private IEnumerable<SyncConnection> PresentOnGuarded(Guid spaceId, Guid taskId) =>
        _holds.Where(pair => pair.Value.TaskId == taskId && pair.Key.Lease.SpaceId == spaceId).Select(pair => pair.Key);

    private void DepartGuarded(SyncConnection connection)
    {
        var spaceId = connection.Lease.SpaceId;

        if (_audience.TryGetValue(spaceId, out var audience) && audience.Remove(connection) && audience.Count == 0)
        {
            _audience.Remove(spaceId);
        }

        Withdraw(connection);
    }

    private void Withdraw(SyncConnection connection)
    {
        if (!_holds.Remove(connection, out var held))
        {
            return;
        }

        connection.MarkSilenced(false);

        if (!held.Silenced)
        {
            Leave(connection, (connection.Lease.SpaceId, held.TaskId));
        }
    }

    private void Snapshot(SyncConnection connection)
    {
        var spaceId = connection.Lease.SpaceId;

        foreach (var ((space, taskId), present) in _present)
        {
            if (space == spaceId)
            {
                connection.Relay(new PresenceFrame(taskId, OthersFor(connection, present)));
            }
        }
    }

    private void Enter(SyncConnection connection, (Guid SpaceId, Guid TaskId) key, Guid membershipId)
    {
        if (!_present.TryGetValue(key, out var present))
        {
            _present[key] = present = [];
        }

        present[connection] = membershipId;
        Tell(key, present);
    }

    private void Leave(SyncConnection connection, (Guid SpaceId, Guid TaskId) key)
    {
        if (!_present.TryGetValue(key, out var present) || !present.Remove(connection))
        {
            return;
        }

        if (present.Count == 0)
        {
            _present.Remove(key);
        }

        Tell(key, present);
    }

    /// <summary>
    /// Queues the Task's full state to every welcomed connection of its Space, each with its own <c>others</c>. Queued under
    /// the gate, so each connection receives the states in the order they happened and the last one it reads is the current
    /// one; a queued frame is only written later, by that connection's own send loop.
    /// </summary>
    private void Tell((Guid SpaceId, Guid TaskId) key, Dictionary<SyncConnection, Guid> present)
    {
        if (!_audience.TryGetValue(key.SpaceId, out var audience))
        {
            return;
        }

        foreach (var recipient in audience)
        {
            recipient.Relay(new PresenceFrame(key.TaskId, OthersFor(recipient, present)));
        }
    }

    /// <summary>
    /// The distinct Memberships present, but the recipient's own Account in any of its tabs: nobody is "someone else" to
    /// themselves, and a recipient's other tabs are not news to it.
    /// </summary>
    private static Guid[] OthersFor(SyncConnection recipient, Dictionary<SyncConnection, Guid> present) =>
        [.. present
            .Where(pair => pair.Key.Lease.AccountId != recipient.Lease.AccountId)
            .Select(pair => pair.Value)
            .Distinct()
            .Order()];

    private sealed record PresenceHold(Guid TaskId, Guid MembershipId, bool Silenced);
}
