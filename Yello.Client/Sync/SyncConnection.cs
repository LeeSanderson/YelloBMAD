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
/// renders in the next one. A socket's teardown touches nothing once its generation has passed.
/// </para>
/// <para>
/// <b>No timer.</b> The heartbeat, the silence and answer deadlines, the backoff and the reconnection window are
/// <see cref="Task.Delay(TimeSpan, CancellationToken)"/> loops and timeouts on awaited tasks.
/// </para>
/// <para>
/// <b>Reconnects after every close but access ending and the Session ending</b> (<see cref="SyncReconnect"/>). Each new
/// socket joins the editors again, with the identity and version each holds, before anything waiting for the channel goes.
/// </para>
/// <para>
/// <b>Says which one Task the tab has open</b>, again on every new socket: the server holds Presence per connection. A
/// hidden tab says it has none.
/// </para>
/// </remarks>
internal sealed class SyncConnection : IDisposable
{
    private readonly Uri _hostAddress;

    private readonly ActiveSpaceState _activeSpace;

    private readonly IDisposable _purgeRegistration;

    private readonly TaskPresence _presence;

    private readonly TaskChanges _changes;


    private readonly SyncReconnect _reconnect = new();

    private readonly Dictionary<Guid, SyncEditorLink> _editors = [];

    private readonly SemaphoreSlim _sending = new(1, 1);

    private ClientWebSocket? _socket;

    private CancellationTokenSource? _connection;

    private CancellationTokenSource _lifetime = new();

    private TaskCompletionSource<bool> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TaskCompletionSource _heard = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Guid? _spaceId;

    private int _generation;

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncConnection"/> class.
    /// </summary>
    /// <param name="hostAddress">The Host's address, from which the socket's <c>wss</c> address is derived.</param>
    /// <param name="activeSpace">The active Space, whose arrival opens the channel and whose purge closes it.</param>
    /// <param name="presence">Who else has each Task open, which the channel's <c>presence</c> frames say.</param>
    /// <param name="status">Where the channel stands, for the surfaces that say so.</param>
    /// <param name="changes">Other people's Task changes, which the channel's <c>tasks-changed</c> frames name.</param>
    /// <param name="endings">How the channel learns that access or the Session ended, and who it tells.</param>
    internal SyncConnection(Uri hostAddress, ActiveSpaceState activeSpace, TaskPresence presence, SyncStatus status, TaskChanges changes, SyncEndings endings)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);
        ArgumentNullException.ThrowIfNull(presence);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(changes);

        _hostAddress = hostAddress;
        _activeSpace = activeSpace;
        _presence = presence;
        Status = status;
        _changes = changes;
        Endings = endings;
        _purgeRegistration = activeSpace.RegisterPurge(Purge);
        activeSpace.Changed += SpaceChanged;
    }

    /// <summary>
    /// Gets how the channel learns that access or the Session ended, and who it tells.
    /// </summary>
    internal SyncEndings Endings { get; }

    /// <summary>
    /// Gets where the channel stands.
    /// </summary>
    internal SyncStatus Status { get; }

    /// <summary>
    /// Stops handing frames to anyone, at once: a frame already read, or a continuation still to run, finds a later
    /// generation and is dropped. The Space's purge closes the socket after.
    /// </summary>
    internal void Stop() => _generation++;

    /// <inheritdoc />
    public void Dispose()
    {
        _activeSpace.Changed -= SpaceChanged;
        _purgeRegistration.Dispose();
        _socket?.Dispose();
        Purge();
        _connection?.Dispose();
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

        if (!_presence.Hidden)
        {
            _ = SendAsync(SyncSockets.PresenceOf(taskId, present: true));
        }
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

        if (!_presence.Hidden)
        {
            _ = SendAsync(SyncSockets.PresenceOf(taskId, present: false));
        }
    }

    /// <summary>
    /// Asks for an editing lease on a Task and waits for the answer. While the channel is down the editor is held for the
    /// reconnect, which joins it, and nothing is waited for.
    /// </summary>
    /// <param name="spaceId">The Space the Task is in.</param>
    /// <param name="join">The join, naming the Task.</param>
    /// <param name="editor">What runs for the editor's events.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The <c>joined</c> or refusing frame, or <c>null</c> when the channel could not answer.</returns>
    internal async Task<JsonElement?> JoinAsync(Guid spaceId, JoinFrame join, SyncEditorLink.Callbacks editor, CancellationToken cancellationToken)
    {
        if (_spaceId != spaceId)
        {
            return null;
        }

        if (Status.State == SyncState.Opening)
        {
            await SyncSockets.WaitAsync(_opened.Task, cancellationToken).ConfigureAwait(false);
        }

        if (_spaceId != spaceId || Status.State == SyncState.Ended)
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

        if (Status.State != SyncState.Connected || !await SendAsync(join).ConfigureAwait(false))
        {
            return null;
        }

        return await SyncSockets.WaitAsync(link.Join.Task, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Joins a Task the editor already holds again, on this connection, for the server's whole state: its answer goes to
    /// the editor's <see cref="SyncEditorLink.Callbacks.Rejoined"/>.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="editor">The editor's own callbacks, which name its hold.</param>
    /// <param name="join">The join, with the identity and version the editor holds.</param>
    /// <returns>Whether the join was sent.</returns>
    internal async Task<bool> RejoinAsync(Guid taskId, SyncEditorLink.Callbacks editor, JoinFrame join)
    {
        if (Status.State != SyncState.Connected || !_editors.TryGetValue(taskId, out var link) || !ReferenceEquals(link.Editor, editor) || link.Rejoining)
        {
            return false;
        }

        link.Rejoining = true;

        if (await SendAsync(join).ConfigureAwait(false))
        {
            return true;
        }

        link.Rejoining = false;

        return false;
    }

    /// <summary>
    /// Sends one batch of changes to a joined Task and waits for what it came to. Nothing is sent, and nothing waited for,
    /// while the channel is not connected or the Task's join on this connection is unanswered; a batch that gets no answer
    /// within the answer deadline takes the connection as lost, so the reconnect sends it again.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The <c>answer</c> or <c>refused</c> frame, or <c>null</c> when no answer came, so the batch is kept.</returns>
    internal async Task<JsonElement?> SendChangesAsync(ChangesFrame batch, CancellationToken cancellationToken)
    {
        if (Status.State != SyncState.Connected || !_editors.TryGetValue(batch.TaskId, out var link) || link.Rejoining)
        {
            return null;
        }

        var answer = link.NextAnswerAsync();

        if (!await SendAsync(batch).ConfigureAwait(false))
        {
            link.Settle(null);
        }

        var (answered, late) = await SyncSockets.AnswerWithinAsync(answer, Status.Timings.Answer, cancellationToken).ConfigureAwait(false);

        if (late)
        {
            Lost();
        }

        return answered;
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
    /// The person asked to try again: one attempt, now.
    /// </summary>
    internal void TryAgain() => _reconnect.Wake();

    /// <summary>
    /// A hidden tab is not here on any Task: it says so, and takes up the slow beat; shown again, it says where it is and
    /// checks the connection at once.
    /// </summary>
    /// <param name="hidden">Whether the tab is now hidden.</param>
    internal void Visibility(bool hidden)
    {
        if (_presence.Hidden == hidden)
        {
            return;
        }

        _presence.Hide(hidden);

        if (_presence.Own is { } open)
        {
            _ = SendAsync(SyncSockets.PresenceOf(open, present: !hidden));
        }

        if (!hidden)
        {
            _ = CheckAsync();
        }
    }

    /// <summary>
    /// The browser's network events bring detection forward: offline ends the connection now, and online ends the backoff.
    /// </summary>
    /// <param name="isOnline">Whether the browser is now online.</param>
    internal void Online(bool isOnline)
    {
        if (!isOnline)
        {
            Lost();
        }
        else if (Status.State == SyncState.Down)
        {
            _reconnect.Wake();
        }
        else
        {
            // Connected, or waiting for the person's Try again: nothing to bring forward.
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

        var socket = _socket;

        _socket = null;

        if (socket is not null)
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
            var spaceId = current.Id;
            var generation = _generation;
            var lifetime = _lifetime.Token;

            _spaceId = spaceId;
            _ = _reconnect.RunAsync(
                () => ConnectAndReadAsync(spaceId, generation, lifetime),
                () => !lifetime.IsCancellationRequested && generation == _generation,
                Status,
                () => _opened.TrySetResult(false),
                Endings,
                lifetime);
        }
    }

    private async Task<SyncOutcome> ConnectAndReadAsync(Guid spaceId, int generation, CancellationToken lifetime)
    {
        var connection = CancellationTokenSource.CreateLinkedTokenSource(lifetime);

        try
        {
            return await ConnectAndReadAsync(spaceId, generation, connection).ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(_connection, connection))
            {
                _connection = null;
            }

            // Cancelled first, so the socket's heartbeat ends with it.
            await connection.CancelAsync().ConfigureAwait(false);
            connection.Dispose();
        }
    }

    private async Task<SyncOutcome> ConnectAndReadAsync(Guid spaceId, int generation, CancellationTokenSource connection)
    {
        var (opened, welcomed, role) = await SyncSockets.OpenAsync(_hostAddress, spaceId, Status.Timings.Answer, connection.Token).ConfigureAwait(false);

        if (opened is not { } socket)
        {
            return await Endings.RefusedAsync(spaceId, socket: null, () => generation == _generation, connection.Token).ConfigureAwait(false);
        }

        // The welcome says the Role held now, and it is applied before the editors rejoin: one lowered while the tab was away,
        // or the reason for a role-changed close, is narrated and reaches the page first, so an editor the lower Role may not
        // hold lets go of its lease rather than rejoining to be refused.
        if (welcomed && role is not null)
        {
            await _activeSpace.ReconcileFromChannelAsync(spaceId, role, connection.Token).ConfigureAwait(false);
        }

        if (!welcomed || generation != _generation || !await OpenAsync(socket, generation).ConfigureAwait(false))
        {
            _ = SyncSockets.CloseQuietlyAsync(socket);

            return await Endings.RefusedAsync(spaceId, socket, () => generation == _generation, connection.Token).ConfigureAwait(false);
        }

        _connection = connection;

        _ = SyncSockets.HeartbeatAsync(socket, () => SendAsync(SyncSockets.Ping()), NextHeardAsync, _presence, Status.Timings, Lost, connection.Token);

        await SyncInbound.ReadAsync(socket, () => generation == _generation, Heard, frame => SyncInbound.DispatchAsync(frame, _editors, _presence, _changes), connection.Token).ConfigureAwait(false);

        if (ReferenceEquals(_socket, socket))
        {
            _socket = null;
        }

        // A socket whose Space has been left touches nothing of the next one's.
        if (generation == _generation)
        {
            _presence.Forget();

            foreach (var link in _editors.Values)
            {
                link.Rejoining = false;
                link.Settle(null);
            }
        }

        // Only a welcomed socket's close may skip the backoff: a server that refuses every new socket at once must not be
        // asked again in a tight loop.
        var outcome = SyncEndings.Closed(socket);

        // A socket the tab gave up on (silence, a late answer, offline) is still open: it is closed, not only disposed, so the
        // server is told and does not hold it until its own deadline.
        _ = SyncSockets.CloseQuietlyAsync(socket);

        return outcome;
    }

    /// <summary>
    /// Joins every editor again and says which Task the tab has open, before the socket is published, so no batch can reach
    /// the server ahead of its join; then publishes it.
    /// </summary>
    /// <returns>Whether the socket is still the tab's.</returns>
    private async Task<bool> OpenAsync(ClientWebSocket socket, int generation)
    {
        foreach (var link in _editors.Values.ToList())
        {
            link.Rejoining = true;
            await SyncSockets.SendAsync(socket, _sending, link.Editor.Rejoin()).ConfigureAwait(false);
        }

        // Presence is per connection too: a new one has none until it is said again.
        var said = _presence.Hidden ? null : _presence.Own;

        if (said is { } open)
        {
            await SyncSockets.SendAsync(socket, _sending, SyncSockets.PresenceOf(open, present: true)).ConfigureAwait(false);
        }

        if (generation != _generation)
        {
            return false;
        }

        _socket = socket;
        Status.Connected();
        _opened.TrySetResult(true);

        CatchUpPresence(said);

        // The server sends its Presence snapshot straight after the welcome, so the answer to a ping sent now comes after it.
        await SyncSockets.SendAsync(socket, _sending, SyncSockets.Ping()).ConfigureAwait(false);

        return true;
    }

    // A panel opened or closed while the reconnect's sends were awaited found no socket to tell, so it is told now.
    private void CatchUpPresence(Guid? said)
    {
        if (SyncSockets.PresenceSince(said, _presence.Hidden ? null : _presence.Own) is { } missed)
        {
            _ = SendAsync(missed);
        }
    }

    private void Heard() => _heard.TrySetResult();

    private Task NextHeardAsync()
    {
        _heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        return _heard.Task;
    }

    /// <summary>
    /// Ends the connection as lost: the read ends, and the reconnect begins.
    /// </summary>
    private void Lost()
    {
        // Closed before the read is cancelled: a cancelled read aborts the browser's socket without telling the server,
        // which would hold it until its own deadline.
        if (_socket is { State: WebSocketState.Open } socket)
        {
            _ = SyncSockets.CloseOutputQuietlyAsync(socket);
        }

        _connection?.Cancel();
    }

    private async Task CheckAsync()
    {
        if (Status.State == SyncState.Connected && !await SendAsync(SyncSockets.Ping()).ConfigureAwait(false))
        {
            Lost();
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
