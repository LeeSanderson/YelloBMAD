using System.Net.WebSockets;

namespace Yello.Client.Sync;

/// <summary>
/// How the channel learns that access or the Session ended, and who it tells.
/// </summary>
/// <param name="probe">The one read of the active Space after an upgrade fails before its welcome (<see cref="SyncProbe"/>).</param>
internal sealed class SyncEndings(Func<Guid, CancellationToken, Task<SyncEnding>> probe)
{
    /// <summary>
    /// Raised once when the server, or the probe after a refused upgrade, says access or the Session ended. Whoever handles
    /// it ends the Space; with no handler the channel only says it has ended.
    /// </summary>
    internal event EventHandler<SyncEndedEventArgs>? Ended;

    /// <summary>
    /// An attempt that ended before its welcome. Unless the server's close already said why, the active Space is read once,
    /// so a removal is not mistaken for a lost connection.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="socket">The socket, when one was opened, whose close may say why.</param>
    /// <param name="current">Whether the attempt is still the tab's.</param>
    /// <param name="cancellationToken">The connection's token.</param>
    /// <returns>How the attempt ended.</returns>
    internal async Task<SyncOutcome> RefusedAsync(Guid spaceId, WebSocket? socket, Func<bool> current, CancellationToken cancellationToken)
    {
        var said = socket is null ? SyncEnding.None : SyncSockets.EndingOf(socket);
        var ending = said == SyncEnding.None && current()
            ? await probe(spaceId, cancellationToken).ConfigureAwait(false)
            : said;

        return new SyncOutcome(Final: ending != SyncEnding.None || !current(), Welcomed: false, AtOnce: false, ending);
    }

    /// <summary>
    /// How a welcomed socket ended, from the server's close.
    /// </summary>
    /// <param name="socket">The closed socket.</param>
    /// <returns>How it ended.</returns>
    internal static SyncOutcome Closed(WebSocket socket)
    {
        var ending = SyncSockets.EndingOf(socket);

        return new SyncOutcome(Final: ending != SyncEnding.None, Welcomed: true, AtOnce: SyncSockets.ReconnectsAtOnce(socket), ending);
    }

    /// <summary>
    /// The channel ended for good. Access or the Session ending goes to whoever ends the Space, before anything else says
    /// the channel has ended: an editor that saw the state change first would let go of its field before its last
    /// keystrokes were recorded.
    /// </summary>
    /// <param name="ending">What ended.</param>
    /// <param name="status">Where the channel stands.</param>
    internal void Finish(SyncEnding ending, SyncStatus status)
    {
        if (ending == SyncEnding.None || Ended is null)
        {
            status.Ended();
            return;
        }

        Ended?.Invoke(this, new SyncEndedEventArgs(ending));
    }
}
