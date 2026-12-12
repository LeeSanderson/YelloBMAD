using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Domain.Accounts;
using Yello.Domain.Bounds;

namespace Yello.Host.Sync;

/// <summary>
/// Every open sync connection in this process, by Account and Space, and every editing lease, by Space and Task. A named
/// member of the request pipeline: it issues the lease from the context the pipeline resolved, counts editors against the
/// bound, and decides what a pushed <c>MembershipChanged</c> means for the leases it names.
/// </summary>
/// <remarks>
/// <para>
/// <b>Process-local and cache-only.</b> It holds leases and connections, never a description; every editor rebuilds from
/// the log when it joins. One replica, so nothing is shared across processes (no backplane, no sticky routing), and a
/// restart drops every lease with the process. During a revision swap each process counts its own editors.
/// </para>
/// <para>
/// <b>The editors-per-Task count and the admission are one step under one gate</b>, so two joins racing at the limit
/// cannot both be admitted. An editing lease is not a row, so the count lives here rather than in a transaction.
/// </para>
/// <para>
/// <b>Invalidation never waits on the publisher.</b> The affected leases are marked pending on the publishing request's
/// thread, before any I/O; the one Membership read that decides each pair, and the closes, run off it.
/// </para>
/// <para>
/// <b>Presence is counted here too, not in a row</b>: which Task each connection has open, unbounded by the editors bound,
/// so a Viewer or a refused editor is present. A restart loses it, and each client says <c>present</c> again on reconnect.
/// </para>
/// </remarks>
/// <param name="scopes">Opens the scope each invalidation decision reads in.</param>
/// <param name="logger">The channel's log.</param>
internal sealed partial class SyncLeaseRegistry(IServiceScopeFactory scopes, ILogger<SyncLeaseRegistry> logger)
{
    private readonly Lock _gate = new();

    private readonly Dictionary<(Guid AccountId, Guid SpaceId), HashSet<SyncConnection>> _connections = [];

    private readonly Dictionary<(Guid SpaceId, Guid TaskId), HashSet<SyncConnection>> _editors = [];

    private int _contending;

    private bool _stopping;

    /// <summary>
    /// Runs between the editors count and the admission, inside the gate. For the registry's own race test only.
    /// </summary>
    internal Action? BeforeAdmission { get; set; }

    /// <summary>
    /// How many callers are entering or waiting on the gate, so a test can tell a join is queued behind another.
    /// </summary>
    internal int Contending => Volatile.Read(ref _contending);

    /// <summary>
    /// Issues the lease for a connection from the context the pipeline resolved at the upgrade.
    /// </summary>
    /// <param name="context">The resolved context.</param>
    /// <param name="sessionExpires">When the Session expires, if it does.</param>
    /// <param name="sessionIssued">When the Session was issued.</param>
    /// <returns>The lease.</returns>
    internal static SyncLease Issue(ActiveSpaceContext context, DateTimeOffset? sessionExpires, DateTimeOffset? sessionIssued) =>
        new(context.AccountId, context.SpaceId, context.Role, sessionExpires, sessionIssued);

    /// <summary>
    /// Holds a connection until <see cref="Remove"/>. Once the process has begun to stop, the connection is ended
    /// <c>restarting</c> at once: the stop already ended everything it found, and this one came after.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void Add(SyncConnection connection)
    {
        var key = (connection.Lease.AccountId, connection.Lease.SpaceId);
        var stopping = false;

        // Read under the gate the stop sets it under, so a connection is either among those the stop ends or sees the flag.
        Guarded(() =>
        {
            if (!_connections.TryGetValue(key, out var held))
            {
                _connections[key] = held = [];
            }

            held.Add(connection);
            stopping = _stopping;
        });

        if (stopping)
        {
            connection.End(SyncEnds.Restarting);
        }
    }

    /// <summary>
    /// Forgets a closed connection, every editing lease it held and its Presence.
    /// </summary>
    /// <param name="connection">The connection.</param>
    internal void Remove(SyncConnection connection)
    {
        var key = (connection.Lease.AccountId, connection.Lease.SpaceId);

        Guarded(() =>
        {
            if (_connections.TryGetValue(key, out var held) && held.Remove(connection) && held.Count == 0)
            {
                _connections.Remove(key);
            }

            foreach (var taskId in connection.EditedTasks)
            {
                ReleaseEditor(connection, taskId);
            }

            DepartGuarded(connection);
        });
    }

    /// <summary>
    /// Admits an editing lease on the Task unless the editors-per-Task bound is reached; the count and the admission are
    /// one step. A connection already editing the Task is admitted without counting again.
    /// </summary>
    /// <param name="connection">The connection asking.</param>
    /// <param name="taskId">The Task.</param>
    /// <param name="refusedAt">The bound, when the lease was refused.</param>
    /// <returns>Whether it was admitted.</returns>
    internal bool TryJoin(SyncConnection connection, Guid taskId, out BoundEntry? refusedAt)
    {
        var key = (connection.Lease.SpaceId, taskId);
        var bound = BoundRegistry.For(Bound.ConcurrentEditorsPerTask);
        var admitted = false;

        Guarded(() =>
        {
            if (!_editors.TryGetValue(key, out var editors))
            {
                editors = [];
            }

            if (!editors.Contains(connection) && editors.Count >= bound.Limit)
            {
                return;
            }

            BeforeAdmission?.Invoke();

            editors.Add(connection);
            _editors[key] = editors;
            admitted = true;
        });

        refusedAt = admitted ? null : bound;

        return admitted;
    }

    /// <summary>
    /// Releases the connection's editing lease on the Task.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="taskId">The Task.</param>
    internal void Leave(SyncConnection connection, Guid taskId) =>
        Guarded(() => ReleaseEditor(connection, taskId));

    /// <summary>
    /// The other connections holding an editing lease on the Task.
    /// </summary>
    /// <param name="connection">The connection whose change it is.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The others.</returns>
    internal IReadOnlyList<SyncConnection> OtherEditorsOf(SyncConnection connection, Guid taskId)
    {
        IReadOnlyList<SyncConnection> others = [];

        Guarded(() =>
        {
            if (_editors.TryGetValue((connection.Lease.SpaceId, taskId), out var editors))
            {
                others = [.. editors.Where(editor => editor != connection)];
            }
        });

        return others;
    }

    /// <summary>
    /// Marks every lease of the Account in the Space pending at once, then decides each off the caller's thread with one
    /// Membership read: gone ends it <c>access-ended</c>, a different Role ends it <c>role-changed</c>, the same Role
    /// re-issues it.
    /// </summary>
    /// <param name="change">The committed change.</param>
    internal void Invalidate(MembershipChanged change)
    {
        var affected = ConnectionsOf(key => key.AccountId == change.AccountId && key.SpaceId == change.SpaceId);
        var deciding = OwedUnlessSuspended(affected);

        if (deciding.Count == 0)
        {
            return;
        }

        foreach (var connection in deciding)
        {
            connection.Lease.MarkPending();
        }

        _ = Task.Run(() => DecideAsync(change, deciding, confirmSession: false));
    }

    /// <summary>
    /// Decides a newly registered connection's lease as a push would, and also checks its Session against the Account's
    /// sign-outs, because either could have committed between the upgrade's resolution and the registration.
    /// </summary>
    /// <param name="connection">The connection just added.</param>
    /// <returns>A task that completes once the lease is decided.</returns>
    internal Task ConfirmAsync(SyncConnection connection)
    {
        connection.Lease.MarkPending();

        return DecideAsync(new MembershipChanged(connection.Lease.AccountId, connection.Lease.SpaceId), [connection], confirmSession: true);
    }

    /// <summary>
    /// Ends every connection of the Account, in every Space, <c>session-ended</c>.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    internal void EndAccount(Guid accountId)
    {
        foreach (var connection in ConnectionsOf(key => key.AccountId == accountId))
        {
            EndWithLog(connection, SyncEnds.SessionEnded);
        }
    }

    /// <summary>
    /// Ends every editing lease on a deleted Task: the places are freed at once, and each connection is told
    /// <c>task-deleted</c> off the caller's thread, after any frame it is serving. A connection present on the Task without
    /// an editing lease - a Viewer, or an editor that never joined - is told too, so no open panel is left on a Task that is
    /// gone. The connections stay open: a Task's end is per Task, not per connection.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The deleted Task.</param>
    internal void EndTask(Guid spaceId, Guid taskId)
    {
        List<SyncConnection> editors = [];
        List<SyncConnection> present = [];

        Guarded(() =>
        {
            if (_editors.Remove((spaceId, taskId), out var held))
            {
                editors.AddRange(held);
            }

            present.AddRange(PresentOnGuarded(spaceId, taskId).Where(connection => !editors.Contains(connection)));
        });

        foreach (var connection in editors)
        {
            connection.TaskEnded(taskId);
        }

        foreach (var connection in present)
        {
            connection.TellTaskDeletedWhilePresent(taskId);
        }
    }

    /// <summary>
    /// Ends every connection <c>restarting</c>, when the process is stopping: leases never outlive it, and each client
    /// reconnects to the next process and is authorised again.
    /// </summary>
    internal void EndAll()
    {
        Guarded(() => _stopping = true);

        foreach (var connection in ConnectionsOf(_ => true))
        {
            connection.End(SyncEnds.Restarting);
        }
    }

    private async Task DecideAsync(MembershipChanged change, IReadOnlyList<SyncConnection> affected, bool confirmSession)
    {
        try
        {
            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                if (confirmSession && !await SessionStandsAsync(scope.ServiceProvider, affected).ConfigureAwait(false))
                {
                    return;
                }

                var unitOfWork = await scope.ServiceProvider.GetRequiredService<IActiveSpaceResolver>()
                    .BeginAsync(change.AccountId, change.SpaceId, CancellationToken.None)
                    .ConfigureAwait(false);

                var role = unitOfWork?.Context.Role;

                if (unitOfWork is not null)
                {
                    // Read only: disposed without completing.
                    await unitOfWork.DisposeAsync().ConfigureAwait(false);
                }

                foreach (var connection in affected)
                {
                    if (role is null)
                    {
                        EndWithLog(connection, SyncEnds.AccessEnded);
                    }
                    else if (role != connection.Lease.Role)
                    {
                        EndWithLog(connection, SyncEnds.RoleChanged);
                    }
                    else
                    {
                        connection.Lease.Reissue();
                        Resnapshot(connection);
                    }
                }
            }
        }
        // Fire-and-forget off the publishing request: whatever failed, the leases it marked must not stand on authority
        // nobody confirmed, so each is ended - with the reason a client reconnects after, because the failure says nothing
        // about whether access stands, and the reconnect is authorised afresh.
#pragma warning disable S2221 // "Catch a list of specific exception subtype or use exception filters"
        catch (Exception exception) when (exception is not OutOfMemoryException)
#pragma warning restore S2221
        {
            SyncLog.InvalidationFailed(logger, change.SpaceId, exception);

            foreach (var connection in affected)
            {
                EndWithLog(connection, SyncEnds.Restarting);
            }
        }
    }

    private async Task<bool> SessionStandsAsync(IServiceProvider services, IReadOnlyList<SyncConnection> affected)
    {
        var lease = affected[0].Lease;
        var standing = await services.GetRequiredService<IAccountSessionStore>()
            .FindAsync(lease.AccountId, CancellationToken.None)
            .ConfigureAwait(false);

        if (standing is not null && standing.Admits(lease.SessionIssued))
        {
            return true;
        }

        foreach (var connection in affected)
        {
            EndWithLog(connection, SyncEnds.SessionEnded);
        }

        return false;
    }

    private void EndWithLog(SyncConnection connection, SyncEnd end)
    {
        SyncLog.LeaseInvalidated(logger, connection.Lease.SpaceId, end.Reason);
        connection.End(end);
    }

    private List<SyncConnection> ConnectionsOf(Func<(Guid AccountId, Guid SpaceId), bool> matches)
    {
        List<SyncConnection> found = [];

        Guarded(() =>
        {
            foreach (var (key, held) in _connections)
            {
                if (matches(key))
                {
                    found.AddRange(held);
                }
            }
        });

        return found;
    }

    private void ReleaseEditor(SyncConnection connection, Guid taskId)
    {
        var key = (connection.Lease.SpaceId, taskId);

        if (_editors.TryGetValue(key, out var editors) && editors.Remove(connection) && editors.Count == 0)
        {
            _editors.Remove(key);
        }
    }

    private void Guarded(Action action)
    {
        Interlocked.Increment(ref _contending);

        lock (_gate)
        {
            Interlocked.Decrement(ref _contending);
            action();
        }
    }
}
