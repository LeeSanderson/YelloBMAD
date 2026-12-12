namespace Yello.Host.Sync;

/// <summary>
/// Ends a connection when the Session that opened it expires, whether or not a frame arrives: an in-memory deadline armed
/// once at the upgrade, which reads nothing. The check on each frame stays, for a Session that outlives the longest
/// deadline that can be armed.
/// </summary>
internal static class SyncSessionExpiry
{
    // The furthest a cancellation deadline can be armed is about 49 days.
    private static readonly TimeSpan LongestDeadline = TimeSpan.FromDays(40);

    /// <summary>
    /// Arms the deadline, or nothing for a lease whose Session does not expire.
    /// </summary>
    /// <param name="lease">The connection's lease.</param>
    /// <param name="clock">The clock the deadline runs on.</param>
    /// <param name="end">Ends the connection <c>session-ended</c>; at once when the Session has already expired.</param>
    /// <returns>The deadline, to dispose when the connection ends.</returns>
    internal static CancellationTokenSource? Arm(SyncLease lease, TimeProvider clock, Action end)
    {
        if (lease.SessionExpires is not { } expires)
        {
            return null;
        }

        var left = expires - clock.GetUtcNow();

        if (left < TimeSpan.Zero)
        {
            left = TimeSpan.Zero;
        }

        var deadline = new CancellationTokenSource(left < LongestDeadline ? left : LongestDeadline, clock);

        deadline.Token.Register(end);

        return deadline;
    }
}
