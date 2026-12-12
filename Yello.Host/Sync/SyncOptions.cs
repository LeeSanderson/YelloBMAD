namespace Yello.Host.Sync;

/// <summary>
/// The sync channel's settings, under <c>Sync</c>.
/// </summary>
public sealed class SyncOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public static string SectionName => "Sync";

    /// <summary>
    /// How long a connection may send nothing before it is closed <c>idle</c>. The client pings every 30 s, so a live tab
    /// never meets it; the ingress severs an idle connection at 240 s, so this ends one well before that. Tests lower it.
    /// </summary>
    public TimeSpan IdleLimit { get; set; } = TimeSpan.FromSeconds(75);

    /// <summary>
    /// How long a connection may send nothing before its Presence is dropped; the connection itself stays until the idle
    /// limit. A tab with a Task open pings every 3 s, so a live one never meets it, and a tab that vanished without closing
    /// leaves the others well inside the 10 s a departure may take. Tests lower it.
    /// </summary>
    public TimeSpan PresenceSilence { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How many frames one connection's outbox may hold unsent before the connection is closed <c>restarting</c>: a peer that
    /// stops reading must not grow the Host's memory without bound. Well above what ten editors typing and a Space's
    /// Presence fan-out queue for a client that is merely slow; the client reconnects and reconciles. Tests lower it.
    /// </summary>
    public int OutboxCapacity { get; set; } = 4096;

    /// <summary>
    /// A monotonic instant, in milliseconds, for measuring within one process.
    /// </summary>
    internal static long Now => Environment.TickCount64;

    /// <summary>
    /// What is left of the idle limit since <paramref name="since"/>, never less than nothing.
    /// </summary>
    /// <param name="since">An instant read from <see cref="Now"/>.</param>
    /// <returns>The time left.</returns>
    internal TimeSpan IdleLimitLeftSince(long since) =>
        TimeSpan.FromMilliseconds(Math.Max(0, IdleLimit.TotalMilliseconds - (Now - since)));
}
