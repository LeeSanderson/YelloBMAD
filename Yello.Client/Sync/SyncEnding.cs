namespace Yello.Client.Sync;

/// <summary>
/// Why the channel ended for good, when the server or the probe after a refused upgrade said so.
/// </summary>
internal enum SyncEnding
{
    /// <summary>
    /// Nothing said: the channel was lost, or the Space was left.
    /// </summary>
    None,

    /// <summary>
    /// The Account no longer belongs to the Space, or the Space is gone.
    /// </summary>
    AccessEnded,

    /// <summary>
    /// The Session ended.
    /// </summary>
    SessionEnded,
}
