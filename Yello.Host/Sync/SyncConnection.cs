using System.Net.WebSockets;
using Yello.Contracts.Sync;

namespace Yello.Host.Sync;

/// <summary>
/// One open sync channel: its lease, the Tasks it holds editing leases on, and the receive loop that takes one frame at a
/// time.
/// </summary>
/// <remarks>
/// <para>
/// <b>One frame at a time, in order.</b> The receive loop reads a whole message, checks the lease in memory, and hands it
/// to the dispatcher before it reads the next. A frame read while the lease is ended, or pending a decision that ends it,
/// is dropped there and then: it is never queued, persisted or answered.
/// </para>
/// <para>
/// <b>Idle by cancellation, not by timer.</b> Each message's wait is cancelled after the idle limit; the receive itself is
/// left pending, because cancelling a WebSocket receive aborts the socket, and the close must still be sent on it.
/// </para>
/// </remarks>
/// <param name="socket">The accepted socket.</param>
/// <param name="lease">The lease the upgrade issued.</param>
/// <param name="options">The idle limit.</param>
/// <param name="logger">The channel's log.</param>
internal sealed class SyncConnection(WebSocket socket, SyncLease lease, SyncOptions options, ILogger logger)
{
    /// <summary>
    /// A message larger than this closes the connection before its content is judged.
    /// </summary>
    internal const int MostMessageBytes = 1024 * 1024;

    private const int ReceiveBufferBytes = 16 * 1024;

    private readonly SyncOutbox _outbox = new(socket, lease, options.OutboxCapacity);

    // Locked on every touch: the frame loop changes it, and a deleted Task's end reaches it from the deleting request.
    private readonly Dictionary<Guid, Guid> _editing = [];

    private readonly byte[] _buffer = new byte[ReceiveBufferBytes];

    private Task<ValueWebSocketReceiveResult>? _pendingReceive;

    private int _closing;

    private long _closingSince;

    private Task _serving = Task.CompletedTask;

    private SyncLeaseRegistry? _registry;

    private int _silenced;

    internal SyncLease Lease => lease;

    /// <summary>
    /// The Tasks this connection holds editing leases on.
    /// </summary>
    internal IReadOnlyCollection<Guid> EditedTasks
    {
        get
        {
            lock (_editing)
            {
                return [.. _editing.Keys];
            }
        }
    }

    private bool IsClosing => Volatile.Read(ref _closing) == 1;

    /// <summary>
    /// Whether this connection holds an editing lease on the Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>Whether it does.</returns>
    internal bool IsEditing(Guid taskId)
    {
        lock (_editing)
        {
            return _editing.ContainsKey(taskId);
        }
    }

    /// <summary>
    /// Records the editing lease the registry admitted, with the identity the server allocated for it.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="replicaId">The editor's identity.</param>
    internal void Edits(Guid taskId, Guid replicaId)
    {
        lock (_editing)
        {
            _editing[taskId] = replicaId;
        }
    }

    /// <summary>
    /// Forgets the editing lease on the Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    internal void StopsEditing(Guid taskId)
    {
        lock (_editing)
        {
            _editing.Remove(taskId);
        }
    }

    /// <summary>
    /// A Task this connection may be editing was deleted: applied off the caller's thread, once any frame being served is
    /// answered.
    /// </summary>
    /// <param name="taskId">The deleted Task.</param>
    internal void TaskEnded(Guid taskId) => _ = EndTaskAsync(taskId);

    /// <summary>
    /// Forgets the editing lease on a deleted Task and tells the client <c>task-deleted</c>, once; nothing if the lease was
    /// already gone, so the frame loop and the deletion's push never both tell it.
    /// </summary>
    /// <param name="taskId">The deleted Task.</param>
    internal void TellTaskEnded(Guid taskId)
    {
        bool ended;

        lock (_editing)
        {
            ended = _editing.Remove(taskId);
        }

        if (ended)
        {
            SyncLog.TaskEnded(logger, lease.SpaceId, taskId);
            Send(new TaskDeletedFrame(taskId));
        }
    }

    /// <summary>
    /// A Task this connection has open without an editing lease was deleted: it is told, as an editor is, so its panel is
    /// not left open on a Task that is gone. Sent only while the lease stands.
    /// </summary>
    /// <param name="taskId">The deleted Task.</param>
    internal void TellTaskDeletedWhilePresent(Guid taskId) => Relay(new TaskDeletedFrame(taskId));

    /// <summary>
    /// Queues a frame to send.
    /// </summary>
    /// <param name="frame">The frame.</param>
    internal void Send(object frame) => Queue(frame, relayed: false);

    /// <summary>
    /// Queues another editor's frame, which is sent only if this connection's lease stands: one relayed while the lease
    /// waits on a decision is held until the decision, and goes only if the lease is re-issued.
    /// </summary>
    /// <param name="frame">The frame.</param>
    internal void Relay(object frame)
    {
        // Presence is not held: the re-issue sends every Task's state again, and the stale states would only precede it.
        if (lease.HasEnded || (frame is PresenceFrame && !lease.IsUsable))
        {
            return;
        }

        Queue(frame, relayed: true);
    }

    /// <summary>
    /// Ends the lease and queues the close, once; a later end keeps the first reason.
    /// </summary>
    /// <param name="reason">Why the connection ends.</param>
    internal void End(SyncEnd reason)
    {
        var standing = lease.End(reason);

        // At the end, not at the close's answer: a peer that never answers the close must not stay present meanwhile.
        Volatile.Read(ref _registry)?.Depart(this);

        if (BeginClosing())
        {
            SyncLog.ConnectionClosed(logger, lease.SpaceId, standing.Reason);
            _outbox.Close(standing.Status, standing.Reason);
        }
    }

    /// <summary>
    /// Records whether the registry dropped this connection's Presence for silence, so the next message brings it back
    /// without taking the registry's gate on every frame.
    /// </summary>
    /// <param name="silenced">Whether it is silenced.</param>
    internal void MarkSilenced(bool silenced) => Volatile.Write(ref _silenced, silenced ? 1 : 0);

    /// <summary>
    /// Runs the connection until it closes: the welcome, then one frame at a time through <paramref name="dispatcher"/>.
    /// </summary>
    /// <param name="dispatcher">Judges and serves one text frame.</param>
    /// <param name="clock">Reads the time each frame is checked against the Session's expiry.</param>
    /// <returns>A task that completes when the connection has closed.</returns>
    internal async Task RunAsync(SyncFrameDispatcher dispatcher, TimeProvider clock)
    {
        var sending = Task.Run(_outbox.RunAsync);
        var registry = dispatcher.Registry;

        Volatile.Write(ref _registry, registry);


        // An end that came before the registry was recorded here departed nothing, and must not be welcomed into the audience.
        if (!IsClosing)
        {
            registry.Welcome(this);
        }

        try
        {
            await ReceiveLoopAsync(dispatcher, clock).ConfigureAwait(false);
        }
        finally
        {
            _outbox.Complete();

            await _outbox.DrainAsync(sending, options.IdleLimit).ConfigureAwait(false);
        }
    }

    private bool BeginClosing()
    {
        if (Interlocked.Exchange(ref _closing, 1) != 0)
        {
            return false;
        }

        Volatile.Write(ref _closingSince, SyncOptions.Now);

        return true;
    }

    private async Task ReceiveLoopAsync(SyncFrameDispatcher dispatcher, TimeProvider clock)
    {
        while (true)
        {
            var message = await ReceiveMessageAsync().ConfigureAwait(false);

            switch (message.Kind)
            {
                case MessageKind.Closed:
                    if (BeginClosing())
                    {
                        _outbox.Close(WebSocketCloseStatus.NormalClosure, string.Empty);
                    }

                    return;

                case MessageKind.Idle when IsClosing:
                    // A close was sent and never answered: nothing more will come.
                    return;

                case MessageKind.Idle:
                    End(SyncEnds.Idle);
                    break;

                case MessageKind.Unacceptable:
                    End(SyncEnds.ProtocolError);
                    break;

                default:
                    if (Volatile.Read(ref _silenced) == 1)
                    {
                        dispatcher.Registry.Heard(this);
                    }

                    await ServeAsync(message.Text, dispatcher, clock).ConfigureAwait(false);
                    break;
            }
        }
    }

    private async Task ServeAsync(ReadOnlyMemory<byte> text, SyncFrameDispatcher dispatcher, TimeProvider clock)
    {
        if (IsClosing)
        {
            return;
        }

        // A decision under way is waited for here, holding only this one frame; an end drops it unanswered.
        if (await lease.EndedAsync().ConfigureAwait(false) is { } ended)
        {
            End(ended);
            return;
        }

        if (lease.SessionExpires is { } expires && clock.GetUtcNow() >= expires)
        {
            End(SyncEnds.SessionEnded);
            return;
        }

        try
        {
            var serving = dispatcher.DispatchAsync(this, text);

            Volatile.Write(ref _serving, serving);
            await serving.ConfigureAwait(false);
        }
        // A frame the server could not serve - the database unavailable, a defect - ends the connection rather than the
        // process, with the reason a client reconnects after; nothing of the frame was answered.
#pragma warning disable S2221 // "Catch a list of specific exception subtype or use exception filters"
        catch (Exception exception) when (exception is not OutOfMemoryException)
#pragma warning restore S2221
        {
            SyncLog.FrameFailed(logger, lease.SpaceId, exception);
            End(SyncEnds.Restarting);
        }
    }

    private void Silence() => Volatile.Read(ref _registry)?.Silent(this);

    private void Queue(object frame, bool relayed)
    {
        // Off the caller's thread: a fan-out queues under the registry's gate, which the end's departure takes too.
        if (!_outbox.Send(frame, relayed))
        {
            _ = Task.Run(() => End(SyncEnds.Restarting));
        }
    }

    private async Task EndTaskAsync(Guid taskId)
    {
        // A change already being served committed before the deletion that queued behind it, so its answer goes first.
        // WhenAny, because how that frame ended is its own loop's business.
        await Task.WhenAny(Volatile.Read(ref _serving)).ConfigureAwait(false);

        TellTaskEnded(taskId);
    }

    private async Task<Message> ReceiveMessageAsync()
    {
        using var idle = new CancellationTokenSource();

        // Once the close is sent the peer has one idle limit in all to answer it, however much else it sends meanwhile.
        idle.CancelAfter(IsClosing ? options.IdleLimitLeftSince(Volatile.Read(ref _closingSince)) : options.IdleLimit);

        // The same mechanism, re-armed by every message, but it only drops Presence: a tab that vanished without closing
        // leaves the others long before the idle limit ends its connection.
        using var silence = new CancellationTokenSource();

        silence.CancelAfter(options.PresenceSilence);

        using var silent = silence.Token.Register(Silence);

        using var assembled = new MemoryStream();
        var acceptable = true;

        while (true)
        {
            var (received, interrupted) = await ReceiveFragmentAsync(idle.Token).ConfigureAwait(false);

            if (interrupted is { } kind)
            {
                return new Message(kind, ReadOnlyMemory<byte>.Empty);
            }

            acceptable &= received.MessageType == WebSocketMessageType.Text && assembled.Length + received.Count <= MostMessageBytes;

            // An unacceptable message is still read to its end, so the client's send completes and it can read the close.
            if (acceptable)
            {
                await assembled.WriteAsync(_buffer.AsMemory(0, received.Count), CancellationToken.None).ConfigureAwait(false);
            }

            if (received.EndOfMessage)
            {
                return acceptable
                    ? new Message(MessageKind.Text, assembled.ToArray())
                    : new Message(MessageKind.Unacceptable, ReadOnlyMemory<byte>.Empty);
            }
        }
    }

    private async Task<(ValueWebSocketReceiveResult Received, MessageKind? Interrupted)> ReceiveFragmentAsync(CancellationToken idle)
    {
        _pendingReceive ??= socket.ReceiveAsync(_buffer.AsMemory(), CancellationToken.None).AsTask();

        try
        {
            var received = await _pendingReceive.WaitAsync(idle).ConfigureAwait(false);

            _pendingReceive = null;

            return (received, received.MessageType == WebSocketMessageType.Close ? MessageKind.Closed : null);
        }
        catch (OperationCanceledException)
        {
            // The receive stays pending for the next wait; only the wait was cancelled.
            return (default, MessageKind.Idle);
        }
        catch (WebSocketException)
        {
            _pendingReceive = null;

            return (default, MessageKind.Closed);
        }
    }

    private enum MessageKind
    {
        Text,
        Closed,
        Idle,
        Unacceptable,
    }

    private readonly record struct Message(MessageKind Kind, ReadOnlyMemory<byte> Text);
}
