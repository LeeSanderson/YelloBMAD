using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace Yello.Host.Sync;

/// <summary>
/// Everything one connection sends, in order, through one loop.
/// </summary>
/// <remarks>
/// <para>
/// A WebSocket throws on concurrent sends, and a broadcast must not make the sender's own loop wait on a slow recipient, so
/// every frame and the close are queued here and sent by a single reader. Only outbound frames are queued; nothing inbound
/// ever is. Once the close is sent, nothing else is.
/// </para>
/// <para>
/// <b>Bounded, but never for the close.</b> The frames are counted against a capacity so a peer that stops reading cannot
/// grow the queue for ever; the close is not counted, because it is what a full queue ends in.
/// </para>
/// <para>
/// <b>A relayed frame waits on a decision under way</b>, in order, and is sent if the lease is re-issued or discarded if it
/// ends: what another editor committed while the lease was pending is neither lost to a lease that stands nor sent to one
/// that ended.
/// </para>
/// </remarks>
/// <param name="socket">The connection's socket.</param>
/// <param name="lease">Checked again before another editor's frame is sent.</param>
/// <param name="capacity">How many frames may wait unsent.</param>
internal sealed class SyncOutbox(WebSocket socket, SyncLease lease, int capacity)
{
    private readonly Channel<Outbound> _queue = Channel.CreateUnbounded<Outbound>(new UnboundedChannelOptions { SingleReader = true });

    private int _waiting;

    /// <summary>
    /// Queues a frame, unless the outbox is full.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="relayed">Whether it is another editor's frame, sent only while the lease stands.</param>
    /// <returns><c>false</c> when the outbox already holds its capacity, so the frame was not queued.</returns>
    internal bool Send(object frame, bool relayed)
    {
        if (Interlocked.Increment(ref _waiting) > capacity)
        {
            Interlocked.Decrement(ref _waiting);

            return false;
        }

        if (!_queue.Writer.TryWrite(new Outbound(frame, relayed, Close: null)))
        {
            Interlocked.Decrement(ref _waiting);
        }

        return true;
    }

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
    /// Waits for the loop to send what it holds; a peer that stopped reading leaves a send blocked for good, so after
    /// <paramref name="limit"/> the socket is aborted, and the connection is always forgotten and its editing leases released.
    /// </summary>
    /// <param name="sending">The running loop.</param>
    /// <param name="limit">How long the peer has to read what is left.</param>
    /// <returns>A task that completes when the loop has ended.</returns>
    internal async Task DrainAsync(Task sending, TimeSpan limit)
    {
        try
        {
            await sending.WaitAsync(limit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            socket.Abort();
            await sending.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends what is queued, in order, until <see cref="Complete"/>.
    /// </summary>
    /// <returns>A task that completes when the queue is drained.</returns>
    internal async Task RunAsync()
    {
        var closed = false;

        await foreach (var item in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (item.Close is null)
            {
                Interlocked.Decrement(ref _waiting);
            }

            if (closed || socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
            {
                continue;
            }

            try
            {
                closed = await SendAsync(item).ConfigureAwait(false);
            }
            // An aborted or torn-down socket fails a send in any of these ways; the loop keeps draining, sending nothing.
            catch (Exception exception) when (exception is WebSocketException or IOException or ObjectDisposedException or OperationCanceledException)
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

        // An ended lease receives nothing relayed, whenever it was queued.
        if (!item.Relayed || await lease.EndedAsync().ConfigureAwait(false) is null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(item.Frame, item.Frame!.GetType(), SyncJson.Options);

            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);
        }

        return false;
    }

    private sealed record CloseFrame(WebSocketCloseStatus Status, string Reason);

    private sealed record Outbound(object? Frame, bool Relayed, CloseFrame? Close);
}
