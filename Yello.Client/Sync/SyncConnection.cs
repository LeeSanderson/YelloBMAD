using System.Net.WebSockets;
using System.Text.Json;
using Yello.Client.Spaces;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// The tab's one sync channel: a WebSocket to the active Space's sync route, the editors that hold editing leases on it,
/// the application heartbeat and the reconnect. Space-scoped state, purged with the Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Opened for the Space the tab has arrived in</b>, and closed by the Space's purge, which also drops every frame not
/// yet handed to an editor: a frame read for the departed Space finds a later generation and is discarded, so nothing of it
/// renders in the next one.
/// </para>
/// <para>
/// <b>No timer.</b> The heartbeat and the backoff are <see cref="Task.Delay(TimeSpan, CancellationToken)"/> loops; the server
/// ends a silent connection itself.
/// </para>
/// <para>
/// <b>Reconnects after every close but access ending and the Session ending</b>, with backoff, and joins its editors again
/// before anything waiting for the channel goes. It shows nothing while it does: what a disconnection says is not this
/// connection's to decide.
/// </para>
/// <para>
/// <b>Says which one Task the tab has open</b>, again on every new socket: the server holds Presence per connection.
/// </para>
/// </remarks>
internal sealed class SyncConnection : IDisposable
{
    private readonly Uri _hostAddress;

    private readonly ActiveSpaceState _activeSpace;

    private readonly IDisposable _purgeRegistration;

    private readonly TaskPresence _presence;

    private readonly Dictionary<Guid, SyncEditorLink> _editors = [];

    private readonly SemaphoreSlim _sending = new(1, 1);

    private ClientWebSocket? _socket;

    private CancellationTokenSource _lifetime = new();

    private TaskCompletionSource<bool> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Guid? _spaceId;

    private int _generation;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncConnection"/> class.
    /// </summary>
    /// <param name="hostAddress">The Host's address, from which the socket's <c>wss</c> address is derived.</param>
    /// <param name="activeSpace">The active Space, whose arrival opens the channel and whose purge closes it.</param>
    /// <param name="presence">Who else has each Task open, which the channel's <c>presence</c> frames say.</param>
    internal SyncConnection(Uri hostAddress, ActiveSpaceState activeSpace, TaskPresence presence)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);
        ArgumentNullException.ThrowIfNull(presence);

        _hostAddress = hostAddress;
        _activeSpace = activeSpace;
        _presence = presence;
        _purgeRegistration = activeSpace.RegisterPurge(Purge);
        activeSpace.Changed += SpaceChanged;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _activeSpace.Changed -= SpaceChanged;
        _purgeRegistration.Dispose();
        _socket?.Dispose();
        Purge();
        _lifetime.Dispose();
        _sending.Dispose();
    }

    /// <summary>
    /// The tab has a Task open, in place of any it had open before: the server is told, now or on the reconnect.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    internal void Present(Guid taskId)
    {
        if (_presence.Own == taskId)
        {
            return;
        }

        _presence.MarkOwn(taskId);
        _ = SendAsync(SyncSockets.PresenceOf(taskId, present: true));
    }

    /// <summary>
    /// The tab closed a Task. A Task another panel has replaced is not the tab's any more, and says nothing.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    internal void Absent(Guid taskId)
    {
        if (_presence.Own != taskId)
        {
            return;
        }

        _presence.MarkOwn(null);
        _ = SendAsync(SyncSockets.PresenceOf(taskId, present: false));
    }

    /// <summary>
    /// Asks for an editing lease on a Task and waits for the answer.
    /// </summary>
    /// <param name="spaceId">The Space the Task is in.</param>
    /// <param name="join">The join, naming the Task.</param>
    /// <param name="editor">What runs when another editor's committed changes arrive for the Task, or the Task is deleted.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The <c>joined</c> or refusing frame, or <c>null</c> when the channel could not answer.</returns>
    internal async Task<JsonElement?> JoinAsync(Guid spaceId, JoinFrame join, SyncEditorLink.Callbacks editor, CancellationToken cancellationToken)
    {
        if (_spaceId != spaceId || !await SyncSockets.WaitAsync(_opened.Task, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var link = new SyncEditorLink(editor);

        // A panel reopened on the same Task before the last one let go: the newer editor owns the Task's lease now.
        if (_editors.Remove(join.TaskId, out var earlier))
        {
            earlier.Abandon();
        }

        _editors[join.TaskId] = link;

        await SendAsync(join).ConfigureAwait(false);

        return await SyncSockets.WaitAsync(link.Join.Task, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends one batch of changes to a joined Task and waits for what it came to. A batch made while the channel is down
    /// waits for the reconnect, which joins the Task again first.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The <c>answer</c> or <c>refused</c> frame, or <c>null</c> when no answer came, so the batch is kept.</returns>
    internal async Task<JsonElement?> SendChangesAsync(ChangesFrame batch, CancellationToken cancellationToken)
    {
        while (_socket is not { State: WebSocketState.Open })
        {
            if (!_editors.ContainsKey(batch.TaskId) || !await SyncSockets.WaitAsync(_opened.Task, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            await Task.Yield();
        }

        if (!_editors.TryGetValue(batch.TaskId, out var link))
        {
            return null;
        }

        var answer = link.NextAnswerAsync();

        if (!await SendAsync(batch).ConfigureAwait(false))
        {
            link.Settle(null);
        }

        return await SyncSockets.WaitAsync(answer, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases the editing lease on a Task, when the editor asking still holds it.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="editor">The editor's own callbacks, which name its hold.</param>
    internal void Leave(Guid taskId, SyncEditorLink.Callbacks editor)
    {
        if (_editors.TryGetValue(taskId, out var held) && ReferenceEquals(held.Editor, editor) && _editors.Remove(taskId, out var link))
        {
            link.Abandon();
            _ = SendAsync(new LeaveFrame(taskId));
        }
    }

    /// <summary>
    /// Closes the socket and drops everything held for the departed Space, synchronously.
    /// </summary>
    private void Purge()
    {
        _generation++;
        _spaceId = null;

        var ending = _lifetime;

        _lifetime = new CancellationTokenSource();
        ending.Cancel();
        ending.Dispose();

        if (Interlocked.Exchange(ref _socket, null) is { } socket)
        {
            _ = SyncSockets.CloseQuietlyAsync(socket);
        }

        foreach (var link in _editors.Values)
        {
            link.Abandon();
        }

        _editors.Clear();
        _opened.TrySetResult(false);
        _opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void SpaceChanged(object? sender, EventArgs args)
    {
        if (_activeSpace.Current is { } current && current.Id == _activeSpace.SpaceId && _spaceId != current.Id)
        {
            _spaceId = current.Id;
            _ = RunAsync(current.Id, _generation, _lifetime.Token);
        }
    }

    /// <summary>
    /// Connects, reads until the channel closes, and reconnects with backoff unless access or the Session ended.
    /// </summary>
    private async Task RunAsync(Guid spaceId, int generation, CancellationToken lifetime)
    {
        TimeSpan[] backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(30)];
        var attempt = 0;

        while (!lifetime.IsCancellationRequested && generation == _generation)
        {
            var (final, connected) = await ConnectAndReadAsync(spaceId, generation, lifetime).ConfigureAwait(false);

            attempt = connected ? 0 : attempt;

            if (final || lifetime.IsCancellationRequested || generation != _generation)
            {
                return;
            }

            try
            {
                await Task.Delay(backoff[Math.Min(attempt++, backoff.Length - 1)], lifetime).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task<(bool Final, bool Connected)> ConnectAndReadAsync(Guid spaceId, int generation, CancellationToken lifetime)
    {
        var socket = new ClientWebSocket();

        socket.Options.AddSubProtocol(SyncProtocol.Current);

        try
        {
            await socket.ConnectAsync(SyncSockets.AddressOf(_hostAddress, spaceId), lifetime).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or InvalidOperationException)
        {
            socket.Dispose();
            return (Final: false, Connected: false);
        }

        if (generation != _generation)
        {
            _ = SyncSockets.CloseQuietlyAsync(socket);
            return (Final: true, Connected: false);
        }

        // A lease is per connection: the editors that held one join again and keep what they hold meanwhile. The joins go
        // before the socket is published, so no batch can reach the server ahead of its join.
        foreach (var taskId in _editors.Keys.ToList())
        {
            await SyncSockets.SendAsync(socket, _sending, new JoinFrame(taskId)).ConfigureAwait(false);
        }

        // Presence is per connection too: a new one has none until it is said again.
        var said = _presence.Own;

        if (said is { } open)
        {
            await SyncSockets.SendAsync(socket, _sending, SyncSockets.PresenceOf(open, present: true)).ConfigureAwait(false);
        }

        if (generation != _generation)
        {
            _ = SyncSockets.CloseQuietlyAsync(socket);
            return (Final: true, Connected: false);
        }

        _socket = socket;
        _opened.TrySetResult(true);

        CatchUpPresence(said);

        _ = SyncSockets.HeartbeatAsync(socket, () => SendAsync(new PingFrame()), _presence, lifetime);

        await SyncInbound.ReadAsync(socket, () => generation == _generation, frame => SyncInbound.DispatchAsync(frame, _editors, _presence), lifetime).ConfigureAwait(false);

        if (ReferenceEquals(Interlocked.CompareExchange(ref _socket, null, socket), socket))
        {
            _opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        if (generation == _generation)
        {
            _presence.Forget();
        }

        foreach (var link in _editors.Values)
        {
            link.Settle(null);
        }

        var final = SyncSockets.EndsForGood(socket);

        socket.Dispose();

        return (Final: final, Connected: true);
    }

    // A panel opened or closed while the reconnect's sends were awaited found no socket to tell, so it is told now.
    private void CatchUpPresence(Guid? said)
    {
        if (SyncSockets.PresenceSince(said, _presence.Own) is { } missed)
        {
            _ = SendAsync(missed);
        }
    }

    private Task<bool> SendAsync(object frame)
    {
        if (_socket is not { State: WebSocketState.Open } socket)
        {
            return Task.FromResult(false);
        }

        return SyncSockets.SendAsync(socket, _sending, frame);
    }
}
