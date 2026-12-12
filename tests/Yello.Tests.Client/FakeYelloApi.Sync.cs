using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Merge;

namespace Yello.Tests.Client;

/// <summary>
/// The sync channel on the fake: the frames the page sent, the sockets it opened and closed, and the controls a case uses to
/// hold the next <c>changes</c> frame, refuse the next <c>join</c> at the editors-per-Task bound, deliver another editor's
/// change as <c>arrived</c>, or close the socket with a reason.
/// </summary>
/// <remarks>
/// <para>
/// <b>Routed with <c>page.RouteWebSocketAsync</c></b> on every Space's channel address, and served here without a server:
/// <c>join</c>, <c>changes</c> and <c>arrived</c> are backed by the same per-Task replica of the real strategy the REST
/// description routes use, so an editor merges against a true replica and every frame carries real changes. Each socket's
/// frames are served one at a time, in order, as the Host serves them.
/// </para>
/// <para>
/// <b>Frames are recorded as the page sent them</b>, as JSON text, so a case reads their <c>type</c> and payload exactly as
/// the Host would.
/// </para>
/// </remarks>
internal sealed partial class FakeYelloApi
{
    private const int EditorsLimit = 10;

    private static readonly Regex SyncAddress = new("/api/v1/spaces/[0-9a-fA-F-]{36}/sync$", RegexOptions.None, TimeSpan.FromSeconds(1));

    private readonly ConcurrentQueue<string> _syncFrames = new();

    private readonly ConcurrentQueue<string> _syncUrls = new();

    // Playwright calls a route's close handler only for a close the page starts, so a socket the fake closes is counted
    // here, once, whichever side closed it first.
    private readonly ConcurrentDictionary<IWebSocketRoute, byte> _closedSockets = new();

    private readonly ConcurrentQueue<(Guid TaskId, string Text)> _pendingArrivals = new();

    private readonly ConcurrentDictionary<Guid, IWebSocketRoute> _editingLeases = new();

    private TaskEditHold? _changesFrameHold;

    private TaskEditHold? _lastChangesFrameHold;

    private IWebSocketRoute? _openSocket;

    private int _syncSocketsClosed;

    /// <summary>
    /// Every frame the page sent on any socket, in order, as JSON text.
    /// </summary>
    public IReadOnlyList<string> SyncFramesSent => [.. _syncFrames];

    /// <summary>
    /// The URL of every socket the page opened, in order.
    /// </summary>
    public IReadOnlyList<string> SyncUrls => [.. _syncUrls];

    /// <summary>
    /// How many sockets the page has open now.
    /// </summary>
    public int OpenSyncSockets => _syncUrls.Count - SyncSocketsClosed;

    /// <summary>
    /// How many sockets the page opened and then closed, or the fake closed.
    /// </summary>
    public int SyncSocketsClosed => Volatile.Read(ref _syncSocketsClosed);

    /// <summary>
    /// When set, the next <c>join</c> is answered <c>edit-refused</c> at the editors-per-Task bound of 10.
    /// </summary>
    public bool RefuseTheNextJoinAtTheBound { get; set; }

    /// <summary>
    /// When set, the next <c>changes</c> frame is never answered and its socket is closed <c>restarting</c>, so the page keeps
    /// the batch for its reconnect.
    /// </summary>
    public bool DropTheNextChangesFrame { get; set; }

    /// <summary>
    /// The close code a dropped connection ends with: no application reason, so the page treats it as a loss and reconnects.
    /// </summary>
    public const int DroppedCode = 1001;

    /// <summary>
    /// When set, every socket the page opens is closed at once, before any <c>welcome</c>, so the channel stays down until it
    /// is cleared and the page's next attempt connects.
    /// </summary>
    public bool KeepSyncDown { get; set; }

    /// <summary>
    /// When set, the next socket the page opens is closed at once with this code and reason, before any <c>welcome</c>, as
    /// a reconnect that meets a removal or a Session's end.
    /// </summary>
    public (int Code, string Reason)? CloseTheNextSocket { get; set; }

    /// <summary>
    /// When cleared, <c>ping</c> is never answered, so the page meets its own inbound-silence deadline.
    /// </summary>
    public bool AnswerPings { get; set; } = true;

    /// <summary>
    /// When set, the next <c>join</c> is answered <c>refused { not-available }</c>, as for a Task deleted while the page was
    /// away.
    /// </summary>
    public bool RefuseTheNextJoinAsNotAvailable { get; set; }

    /// <summary>
    /// Another editor's text waiting to be delivered as <c>arrived</c> once the Task has an open editing lease.
    /// </summary>
    public IReadOnlyList<(Guid TaskId, string Text)> PendingArrivals => [.. _pendingArrivals];

    /// <summary>
    /// The armed hold on the next <c>changes</c> frame, if any.
    /// </summary>
    public TaskEditHold? ChangesFrameHold => _changesFrameHold;

    /// <summary>
    /// The encoded changes a <c>changes</c> frame carried, as the base64 strings the page sent.
    /// </summary>
    /// <param name="frame">The frame, as JSON text.</param>
    /// <returns>The changes.</returns>
    public static IReadOnlyList<string> ChangesInFrame(string frame)
    {
        using var document = JsonDocument.Parse(frame);

        return document.RootElement.TryGetProperty("changes", out var changes) && changes.ValueKind == JsonValueKind.Array
            ? [.. changes.EnumerateArray().Select(change => change.GetString() ?? string.Empty)]
            : [];
    }

    /// <summary>
    /// The frames of one <c>type</c> the page sent, in order.
    /// </summary>
    /// <param name="type">The frame type.</param>
    /// <returns>The frames, as JSON text.</returns>
    public IReadOnlyList<string> SyncFramesOfType(string type) =>
        [.. _syncFrames.Where(frame => frame.Contains($"\"type\":\"{type}\"", StringComparison.Ordinal))];

    /// <summary>
    /// Holds the <b>next</b> <c>changes</c> frame unanswered until <see cref="ReleaseChangesFrame"/>.
    /// </summary>
    /// <returns>A task that completes when the held frame has arrived.</returns>
    public Task HoldChangesFrameAsync()
    {
        var hold = new TaskEditHold();

        _changesFrameHold = hold;
        _lastChangesFrameHold = hold;

        return hold.Arrived.Task;
    }

    /// <summary>
    /// Lets the held <c>changes</c> frame be answered.
    /// </summary>
    public void ReleaseChangesFrame() => _lastChangesFrameHold?.Released.TrySetResult(TaskEditOutcome.Admitted);

    /// <summary>
    /// Another editor inserts <paramref name="text"/> at the start of the Task's description: the change is admitted to the
    /// Task's replica and delivered as an <c>arrived</c> frame to the page's editing lease on it, now or once it joins.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="text">The other editor's text.</param>
    public void ArriveFromAnotherEditor(Guid taskId, string text)
    {
        _pendingArrivals.Enqueue((taskId, text));
        DeliverArrivals(taskId);
    }

    /// <summary>
    /// Closes the page's open socket with a code and its stable reason.
    /// </summary>
    /// <param name="code">The WebSocket close status.</param>
    /// <param name="reason">The reason.</param>
    public void CloseSync(int code, string reason)
    {
        if (Interlocked.Exchange(ref _openSocket, null) is { } socket)
        {
            Closed(socket);
            _ = socket.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason });
        }
    }

    /// <summary>
    /// Ends the page's open socket as a lost connection ends: <see cref="DroppedCode"/>, no reason.
    /// </summary>
    public void DropSync() => CloseSync(DroppedCode, string.Empty);

    /// <summary>
    /// Sends <paramref name="text"/> as it is on the page's open socket, for a frame the contract never sends.
    /// </summary>
    /// <param name="text">The message.</param>
    public void SendRawSync(string text) => _openSocket?.Send(text);

    /// <summary>
    /// Sends <c>tasks-changed { taskIds }</c> on the page's open socket, as the Host does after a Board-visible write.
    /// </summary>
    /// <param name="taskIds">The Tasks that changed.</param>
    public void SendTasksChanged(params Guid[] taskIds)
    {
        if (_openSocket is { } socket)
        {
            Send(socket, new TasksChangedFrame(taskIds));
        }
    }

    /// <summary>
    /// Routes every Space's sync channel to this fake.
    /// </summary>
    private Task RouteSyncAsync(IPage page) => page.RouteWebSocketAsync(SyncAddress, ServeSync);

    private void ServeSync(IWebSocketRoute socket)
    {
        var spaceId = Guid.Parse(socket.Url.Split('/')[^2]);
        var serving = new SemaphoreSlim(1, 1);

        _syncUrls.Enqueue(socket.Url);

        if (KeepSyncDown || CloseTheNextSocket is not null)
        {
            var (code, reason) = CloseTheNextSocket ?? (DroppedCode, string.Empty);

            CloseTheNextSocket = null;
            Closed(socket);
            _ = socket.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason });

            return;
        }

        _openSocket = socket;

        socket.OnClose((_, _) =>
        {
            Closed(socket);
            Interlocked.CompareExchange(ref _openSocket, null, socket);

            foreach (var lease in _editingLeases.Where(lease => ReferenceEquals(lease.Value, socket)).ToList())
            {
                _editingLeases.TryRemove(lease.Key, out _);
            }
        });

        socket.OnMessage(frame =>
        {
            var text = frame.Text ?? string.Empty;

            _syncFrames.Enqueue(text);

            // One frame at a time, in order: a held frame holds the ones behind it, as the Host's receive loop does.
            _ = ServeInOrderAsync(serving, () => ServeFrameAsync(socket, spaceId, text));
        });

        Send(socket, new WelcomeFrame(SyncProtocol.Current, Roles.TryGetValue(spaceId, out var role) ? role : "owner"));
    }

    private void Closed(IWebSocketRoute socket)
    {
        if (_closedSockets.TryAdd(socket, 0))
        {
            Interlocked.Increment(ref _syncSocketsClosed);
        }
    }

    private static async Task ServeInOrderAsync(SemaphoreSlim serving, Func<Task> serve)
    {
        await serving.WaitAsync().ConfigureAwait(false);

        try
        {
            await serve().ConfigureAwait(false);
        }
        finally
        {
            serving.Release();
        }
    }

    private async Task ServeFrameAsync(IWebSocketRoute socket, Guid spaceId, string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var type = root.GetProperty("type").GetString();
        var taskId = root.TryGetProperty("taskId", out var named) ? named.GetGuid() : Guid.Empty;

        if (type == SyncFrameTypes.Ping)
        {
            if (AnswerPings)
            {
                Send(socket, new PongFrame());
            }
        }
        else if (type == SyncFrameTypes.Join)
        {
            // A rejoin offers the identity the page holds; the Host reuses it, so the fake does too.
            Join(socket, spaceId, taskId, root.TryGetProperty("replicaId", out var held) && held.ValueKind == JsonValueKind.String ? held.GetGuid() : null);
        }
        else if (type == SyncFrameTypes.Leave)
        {
            _editingLeases.TryRemove(taskId, out _);
        }
        else if (type == SyncFrameTypes.Changes)
        {
            await ChangesAsync(socket, taskId, text).ConfigureAwait(false);
        }
        else if (type == SyncFrameTypes.Present || type == SyncFrameTypes.Absent)
        {
            // Recorded with every frame; who else is present is the case's to say, through SendPresence.
        }
        else
        {
            Send(socket, new RefusedFrame(null, ProblemTypes.InvalidSyncFrame));
        }
    }

    private void Join(IWebSocketRoute socket, Guid spaceId, Guid taskId, Guid? replicaId)
    {
        if (Roles.TryGetValue(spaceId, out var role) && role == "viewer")
        {
            Send(socket, new RefusedFrame(taskId, ProblemTypes.InsufficientRole));
            return;
        }

        if (RefuseTheNextJoinAsNotAvailable)
        {
            RefuseTheNextJoinAsNotAvailable = false;
            Send(socket, new RefusedFrame(taskId, ProblemTypes.NotAvailable));
            return;
        }

        if (RefuseTheNextJoinAtTheBound)
        {
            RefuseTheNextJoinAtTheBound = false;
            Send(socket, new EditRefusedFrame(taskId, ProblemTypes.BoundReached, "concurrent-editors-per-task", EditorsLimit));
            return;
        }

        lock (_descriptionLock)
        {
            var replica = ReplicaOf(taskId);

            Send(socket, new JoinedFrame(taskId, replicaId ?? Guid.NewGuid(), replica.EncodeState(), replica.Version.Encoded));
        }

        _editingLeases[taskId] = socket;
        DeliverArrivals(taskId);
    }

    private async Task ChangesAsync(IWebSocketRoute socket, Guid taskId, string text)
    {
        if (Interlocked.Exchange(ref _changesFrameHold, null) is { } hold)
        {
            hold.Arrived.TrySetResult();
            await hold.Released.Task.ConfigureAwait(false);
        }

        if (DropTheNextChangesFrame)
        {
            DropTheNextChangesFrame = false;
            Closed(socket);
            await socket.CloseAsync(new WebSocketRouteCloseOptions { Code = SyncCloseReasons.RestartingCode, Reason = SyncCloseReasons.Restarting }).ConfigureAwait(false);

            return;
        }

        var (_, body) = Apply(taskId, text);
        var answer = JsonSerializer.Deserialize<Yello.Contracts.Tasks.TaskDescriptionChangesResponse>(body, JsonOptions)!;

        Send(socket, new AnswerFrame(taskId, answer.Refused, answer.Version, answer.Missing));
    }

    /// <summary>
    /// Delivers the Task's queued arrivals to its open editing lease, each admitted to the Task's replica first.
    /// </summary>
    private void DeliverArrivals(Guid taskId)
    {
        if (!_editingLeases.TryGetValue(taskId, out var socket))
        {
            return;
        }

        var waiting = _pendingArrivals.Count;

        for (var index = 0; index < waiting && _pendingArrivals.TryDequeue(out var arrival); index++)
        {
            if (arrival.TaskId != taskId)
            {
                _pendingArrivals.Enqueue(arrival);
                continue;
            }

            TextChange change;

            lock (_descriptionLock)
            {
                var replica = ReplicaOf(taskId);
                var other = TextMerge.CreateStrategy().LoadReplica(new ReplicaId(Guid.NewGuid()), replica.EncodeState().Span).Value!;

                change = other.Insert(0, arrival.Text);
                replica.Apply(TextMerge.CreateStrategy().DecodeChange(change.Encoded.Span).Value!);
                Descriptions[taskId] = replica.Text;
            }

            Send(socket, new ArrivedFrame(taskId, [change.Encoded]));
        }
    }

    private static void Send(IWebSocketRoute socket, object frame) =>
        socket.Send(JsonSerializer.Serialize(frame, frame.GetType(), JsonOptions));
}
