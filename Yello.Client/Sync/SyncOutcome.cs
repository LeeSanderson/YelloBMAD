namespace Yello.Client.Sync;

/// <summary>
/// How one connection ended.
/// </summary>
/// <param name="Final">Access or the Session ended, or the Space was left: reconnecting cannot help.</param>
/// <param name="Welcomed">The socket was welcomed before it ended.</param>
/// <param name="AtOnce">The server asked for a reconnect without the backoff.</param>
/// <param name="Ending">What ended, when access or the Session did.</param>
internal readonly record struct SyncOutcome(bool Final, bool Welcomed, bool AtOnce, SyncEnding Ending = SyncEnding.None);
