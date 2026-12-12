using Yello.Application.Memberships;

namespace Yello.Host.Sync;

internal sealed partial class SyncLeaseRegistry
{
    private readonly List<Suspension> _suspensions = [];

    /// <summary>
    /// Holds every connection the Account has open now while its deletion runs: each lease is marked pending, so a frame
    /// waits and nothing is admitted, and a Membership change published meanwhile - the deletion's own leaves - is owed a
    /// decision rather than decided. The deletion ends the connections <c>session-ended</c> once its erase has committed;
    /// disposing the suspension without that decides what is owed and lets the rest stand again.
    /// </summary>
    /// <param name="accountId">The Account being deleted.</param>
    /// <returns>The suspension, which resumes on disposal.</returns>
    internal IDisposable SuspendAccount(Guid accountId)
    {
        var suspension = new Suspension(this, accountId);

        Guarded(() =>
        {
            foreach (var (key, held) in _connections)
            {
                if (key.AccountId == accountId)
                {
                    suspension.Held.UnionWith(held);
                }
            }

            _suspensions.Add(suspension);
        });

        foreach (var connection in suspension.Held)
        {
            connection.Lease.MarkPending();
        }

        return suspension;
    }

    /// <summary>
    /// The connections a published change is decided for now: those no suspension holds. A held one is recorded as owed by
    /// every suspension holding it, and its lease is already pending.
    /// </summary>
    private List<SyncConnection> OwedUnlessSuspended(IReadOnlyList<SyncConnection> affected)
    {
        List<SyncConnection> deciding = [];

        if (affected.Count == 0)
        {
            return deciding;
        }

        Guarded(() =>
        {
            foreach (var connection in affected)
            {
                var holding = _suspensions.Where(suspension => suspension.Held.Contains(connection)).ToList();

                if (holding.Count == 0)
                {
                    deciding.Add(connection);
                }

                foreach (var suspension in holding)
                {
                    suspension.Owed.Add(connection);
                }
            }
        });

        return deciding;
    }

    private void Resume(Suspension suspension)
    {
        List<SyncConnection> owed = [];
        List<SyncConnection> standing = [];

        Guarded(() =>
        {
            if (!_suspensions.Remove(suspension))
            {
                return;
            }

            foreach (var connection in suspension.Held.Where(connection => !connection.Lease.HasEnded))
            {
                (suspension.Owed.Contains(connection) ? owed : standing).Add(connection);
            }
        });

        foreach (var connection in standing)
        {
            connection.Lease.Reissue();
            Resnapshot(connection);
        }

        // The suspension's own mark is the one each decision answers, so nothing is marked again here.
        foreach (var bySpace in owed.GroupBy(connection => connection.Lease.SpaceId))
        {
            var change = new MembershipChanged(suspension.AccountId, bySpace.Key);
            var affected = bySpace.ToList();

            _ = Task.Run(() => DecideAsync(change, affected, confirmSession: false));
        }
    }

    private sealed class Suspension(SyncLeaseRegistry registry, Guid accountId) : IDisposable
    {
        internal Guid AccountId => accountId;

        internal HashSet<SyncConnection> Held { get; } = [];

        internal HashSet<SyncConnection> Owed { get; } = [];

        public void Dispose() => registry.Resume(this);
    }
}
