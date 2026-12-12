namespace Yello.Client.Sync;

/// <summary>
/// The channel ended for good, and why.
/// </summary>
/// <param name="ending">What ended.</param>
internal sealed class SyncEndedEventArgs(SyncEnding ending) : EventArgs
{
    /// <summary>
    /// Gets what ended.
    /// </summary>
    internal SyncEnding Ending { get; } = ending;
}
