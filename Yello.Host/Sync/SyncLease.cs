using System.Net.WebSockets;
using Yello.Domain.Memberships;

namespace Yello.Host.Sync;

/// <summary>
/// What an open connection may do: an Account's Membership in one Space at one Role, as the pipeline resolved it at the
/// upgrade. Checked in memory before every frame.
/// </summary>
/// <remarks>
/// <para>
/// <b>No time-to-live and no periodic revalidation.</b> A lease that expired on a timer would need a database read per
/// connection per interval to renew, which no timer may do and an auto-paused database cannot afford. It is held
/// until a <c>MembershipChanged</c> push or a Session's end invalidates it, or the connection ends; every frame that writes
/// re-reads the Membership under the Memberships lock anyway, so correctness never rests on the push arriving.
/// </para>
/// <para>
/// <b>Invalidation is two steps.</b> The push marks the lease pending at once, on the publishing request's thread, so a
/// frame that arrives meanwhile waits for the decision rather than acting on authority that may be gone; the decision
/// (one Membership read) then ends the lease with a reason, or re-issues it when nothing it carries changed.
/// </para>
/// </remarks>
internal sealed class SyncLease
{
    private readonly Lock _gate = new();

    private SyncEnd? _end;

    private TaskCompletionSource<SyncEnd?>? _pending;

    private int _undecided;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncLease"/> class.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="role">The Role the pipeline resolved at the upgrade.</param>
    /// <param name="sessionExpires">When the Session that opened the connection expires, if it does.</param>
    /// <param name="sessionIssued">When that Session was issued, compared once with the Account's sign-outs after connect.</param>
    internal SyncLease(Guid accountId, Guid spaceId, Role role, DateTimeOffset? sessionExpires, DateTimeOffset? sessionIssued)
    {
        AccountId = accountId;
        SpaceId = spaceId;
        Role = role;
        SessionExpires = sessionExpires;
        SessionIssued = sessionIssued;
    }

    internal Guid AccountId { get; }

    internal Guid SpaceId { get; }

    internal Role Role { get; }

    internal DateTimeOffset? SessionExpires { get; }

    internal DateTimeOffset? SessionIssued { get; }

    /// <summary>
    /// Marks the lease pending a decision, unless it has already ended. Each mark is answered by one
    /// <see cref="Reissue"/> or by an end, and the lease stands again only once every mark has been answered.
    /// </summary>
    internal void MarkPending()
    {
        lock (_gate)
        {
            if (_end is null)
            {
                _undecided++;
                _pending ??= new TaskCompletionSource<SyncEnd?>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    /// <summary>
    /// Ends the lease with <paramref name="reason"/>, unless it ended already; the first end wins.
    /// </summary>
    /// <param name="reason">Why it ended.</param>
    /// <returns>The end that stands.</returns>
    internal SyncEnd End(SyncEnd reason)
    {
        TaskCompletionSource<SyncEnd?>? pending;
        SyncEnd standing;

        lock (_gate)
        {
            standing = _end ??= reason;
            pending = _pending;
            _pending = null;
            _undecided = 0;
        }

        pending?.TrySetResult(standing);

        return standing;
    }

    /// <summary>
    /// One decision found nothing changed: the lease stands as it was once no other decision is under way.
    /// </summary>
    internal void Reissue()
    {
        TaskCompletionSource<SyncEnd?>? pending = null;
        SyncEnd? standing;

        lock (_gate)
        {
            standing = _end;
            _undecided = Math.Max(0, _undecided - 1);

            if (_undecided == 0 || _end is not null)
            {
                pending = _pending;
                _pending = null;
            }
        }

        pending?.TrySetResult(standing);
    }

    /// <summary>
    /// How the lease ended, waiting for a decision under way. <c>null</c> while it stands.
    /// </summary>
    /// <returns>The end, or <c>null</c>.</returns>
    internal Task<SyncEnd?> EndedAsync()
    {
        lock (_gate)
        {
            return _end is not null || _pending is null ? Task.FromResult(_end) : _pending.Task;
        }
    }

    /// <summary>
    /// Whether the lease has ended, read without waiting; a pending decision is not an end.
    /// </summary>
    internal bool HasEnded
    {
        get
        {
            lock (_gate)
            {
                return _end is not null;
            }
        }
    }

    /// <summary>
    /// Whether the lease has ended or is waiting on a decision, read without waiting.
    /// </summary>
    internal bool IsUsable
    {
        get
        {
            lock (_gate)
            {
                return _end is null && _pending is null;
            }
        }
    }
}

/// <summary>
/// Why a connection ends: the close code and reason sent, from the contract.
/// </summary>
/// <param name="Code">The WebSocket close code.</param>
/// <param name="Reason">The stable reason.</param>
internal sealed record SyncEnd(int Code, string Reason)
{
    /// <summary>
    /// The code as the socket sends it.
    /// </summary>
#pragma warning disable MA0181 // The application range 4000-4999 has no named member to convert to.
    internal WebSocketCloseStatus Status => (WebSocketCloseStatus)Code;
#pragma warning restore MA0181
}
