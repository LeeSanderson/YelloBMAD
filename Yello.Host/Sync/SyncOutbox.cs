using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace Yello.Host.Sync;

/// <summary>
/// Everything one connection sends, in order, through one loop.
/// </summary>
/// <remarks>
/// A WebSocket throws on concurrent sends, and a broadcast must not make the sender's own loop wait on a slow recipient, so
/// every frame and the close are queued here and sent by a single reader. Only outbound frames are queued; nothing inbound
/// ever is. Once the close is sent, nothing else is.
/// </remarks>
/// <param name="socket">The connection's socket.</param>
/// <param name="lease">Checked again before another editor's frame is sent.</param>
internal sealed class SyncOutbox(WebSocket socket, SyncLease lease)
{
    private readonly Channel<Outbound> _queue = Channel.CreateUnbounded<Outbound>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>
    /// Queues a frame.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="relayed">Whether it is another editor's change, sent only while the lease stands.</param>
    internal void Send(object frame, bool relayed) => _queue.Writer.TryWrite(new Outbound(frame, relayed, Close: null));

    /// <summary>
    /// Queues the close.
    /// </summary>
    /// <param name="status">The close code.</param>
    /// <param name="reason">The close reason.</param>
    internal void Close(WebSocketCloseStatus status, string reason) =>
        _queue.Writer.TryWrite(new Outbound(null, Relayed: false, new CloseFrame(status, reason)));

    /// <summary>
    /// Stops taking frames; the loop finishes what it holds.
    /// </summary>
    internal void Complete() => _queue.Writer.TryComplete();

    /// <summary>
    /// Sends what is queued, in order, until <see cref="Complete"/>.
    /// </summary>
    /// <returns>A task that completes when the queue is drained.</returns>
    internal async Task RunAsync()
    {
        var closed = false;

        await foreach (var item in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (closed || socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
            {
                continue;
            }

            try
            {
                closed = await SendAsync(item).ConfigureAwait(false);
            }
            catch (WebSocketException)
            {
                closed = true;
            }
        }
    }

    private async Task<bool> SendAsync(Outbound item)
    {
        if (item.Close is { } close)
        {
            await socket.CloseOutputAsync(close.Status, close.Reason, CancellationToken.None).ConfigureAwait(false);

            return true;
        }

        // Another editor's change queued before this lease ended: an ended lease receives nothing.
        if (!item.Relayed || lease.IsUsable)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(item.Frame, item.Frame!.GetType(), SyncJson.Options);

            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);
        }

        return false;
    }

    private sealed record CloseFrame(WebSocketCloseStatus Status, string Reason);

    private sealed record Outbound(object? Frame, bool Relayed, CloseFrame? Close);
}
