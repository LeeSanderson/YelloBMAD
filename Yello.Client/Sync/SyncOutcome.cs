namespace Yello.Client.Sync;

/// <summary>
/// How one connection ended.
/// </summary>
/// <param name="Final">Access or the Session ended: reconnecting cannot help.</param>
/// <param name="Welcomed">The socket was welcomed before it ended.</param>
/// <param name="AtOnce">The server asked for a reconnect without the backoff.</param>
internal readonly record struct SyncOutcome(bool Final, bool Welcomed, bool AtOnce);
