namespace Yello.Client.Sync;

/// <summary>
/// Where the tab's sync channel stands.
/// </summary>
public enum SyncState
{
    /// <summary>
    /// The Space was just entered and the first socket is not yet welcomed.
    /// </summary>
    Opening,

    /// <summary>
    /// The socket is open and its <c>welcome</c> was read.
    /// </summary>
    Connected,

    /// <summary>
    /// The channel was lost and is reconnecting with backoff.
    /// </summary>
    Down,

    /// <summary>
    /// The reconnection window ran out; only Try again attempts again.
    /// </summary>
    Failed,

    /// <summary>
    /// Access or the Session ended; nothing reconnects.
    /// </summary>
    Ended,
}
