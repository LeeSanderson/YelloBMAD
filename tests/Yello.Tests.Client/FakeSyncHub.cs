using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Yello.Contracts.Sync;
using Yello.Merge;

namespace Yello.Tests.Client;

/// <summary>
/// One sync channel shared by several pages, so two editors can edit one Task: one real-strategy replica per Task, editing
/// leases per socket, admitted changes relayed to the other sockets, an injected one-way delay in each direction, and remote
/// edits anywhere in the text.
/// </summary>
/// <remarks>
/// <para>
/// <b>It admits as the Host does</b>: strictly, change by change, answering the refused positions, the version and what the
/// sender lacks, and relaying only what it newly appended. A single page keeps using <see cref="FakeYelloApi"/>'s own
/// channel unchanged; a page opts in with <see cref="ConnectAsync(FakeYelloApi, IPage)"/>.
/// </para>
/// <para>
/// <b>Presence as the Host fans it out</b>: one Task per connection, a full state per Task sent to every page with the
/// page's own Membership left out, a snapshot after the welcome, and people with no page added by
/// <see cref="PresentElsewhere"/>.
/// </para>
/// <para>
/// <b>Latency is the hub's own awaited delay</b>, never a delay in the test: a frame a page sends is served
/// <see cref="Upstream"/> after it was sent, and a frame the hub sends reaches the page <see cref="Downstream"/> after it was
/// sent. Each socket's frames keep their order both ways, and each is served one at a time, as the Host serves them.
/// </para>
/// </remarks>
internal sealed class FakeSyncHub
{
    private static readonly Regex SyncAddress = new("/api/v1/spaces/[0-9a-fA-F-]{36}/sync$", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ITextMergeStrategy _merge = TextMerge.CreateStrategy();

    private readonly Lock _gate = new();

    private readonly Dictionary<Guid, ITextReplica> _replicas = [];

    private readonly Dictionary<Guid, HashSet<Peer>> _editors = [];

    private readonly HashSet<Peer> _peers = [];

    private readonly Dictionary<Peer, Guid> _presentOn = [];

    private readonly Dictionary<Guid, HashSet<Guid>> _presentElsewhere = [];

    private readonly ConcurrentDictionary<Guid, string> _seeds = new();

    private readonly HashSet<IPage> _keptDown = [];

    private bool _refuseNextBatch;

    private bool _failNextBatch;

    private TaskCompletionSource _released = Released();

    private TaskCompletionSource _held = Released();

    private bool _holding;

    /// <summary>
    /// The delay before a frame a page sent reaches the hub.
    /// </summary>
    public TimeSpan Upstream { get; set; }

    /// <summary>
    /// The delay before a frame the hub sends reaches a page.
    /// </summary>
    public TimeSpan Downstream { get; set; }

    /// <summary>
    /// When set, every <c>changes</c> frame is held unanswered until it is cleared, so a case can show typing renders without
    /// the network.
    /// </summary>
    public bool HoldEveryChangesFrame
    {
        get => Volatile.Read(ref _holding);
        set
        {
            lock (_gate)
            {
                _holding = value;

                if (value)
                {
                    if (_released.Task.IsCompleted)
                    {
                        _released = Released();
                        _held = Released();
                    }
                }
                else
                {
                    _released.TrySetResult();
                }
            }
        }
    }

    /// <summary>
    /// When set, every change in the next <c>changes</c> frame is refused, as strict admission refuses a change it cannot
    /// take: nothing is appended and the answer lists every position.
    /// </summary>
    public bool RefuseEveryChangeInTheNextBatch
    {
        get => Volatile.Read(ref _refuseNextBatch);
        set => Volatile.Write(ref _refuseNextBatch, value);
    }

    /// <summary>
    /// When set, the next <c>changes</c> frame is never answered and its socket is dropped, so the page keeps the batch for
    /// its reconnect.
    /// </summary>
    public bool FailTheNextBatch
    {
        get => Volatile.Read(ref _failNextBatch);
        set => Volatile.Write(ref _failNextBatch, value);
    }

    /// <summary>
    /// Completes once a <c>changes</c> frame is being held since <see cref="HoldEveryChangesFrame"/> was last set, so a case
    /// knows a batch is out rather than assuming the flush window has passed.
    /// </summary>
    public Task ChangesFrameHeld
    {
        get
        {
            lock (_gate)
            {
                return _held.Task;
            }
        }
    }

    /// <summary>
    /// Routes <paramref name="page"/>'s sync channel to this hub, with <paramref name="api"/> serving its REST routes and
    /// naming its Role. The Task's text in <paramref name="api"/>'s descriptions seeds the hub's replica the first time the
    /// Task is joined.
    /// </summary>
    /// <param name="api">The page's fake API.</param>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    public Task ConnectAsync(FakeYelloApi api, IPage page) => ConnectAsync(api, page, Guid.NewGuid());

    /// <summary>
    /// As <see cref="ConnectAsync(FakeYelloApi, IPage)"/>, with the Membership the page's person holds in the Space, which is
    /// how the hub names that person to the others in a <c>presence</c> frame and leaves them out of their own.
    /// </summary>
    /// <param name="api">The page's fake API.</param>
    /// <param name="page">The page.</param>
    /// <param name="membershipId">The page's person's Membership.</param>
    /// <returns>A task.</returns>
    public Task ConnectAsync(FakeYelloApi api, IPage page, Guid membershipId)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(page);

        foreach (var (taskId, text) in api.Descriptions)
        {
            _seeds.TryAdd(taskId, text);
        }

        return page.RouteWebSocketAsync(SyncAddress, socket => Serve(api, socket, membershipId, page));
    }

    /// <summary>
    /// Ends every socket <paramref name="page"/> has open as a lost connection ends: no application reason, so the page
    /// reconnects.
    /// </summary>
    /// <param name="page">The page.</param>
    public void Drop(IPage page)
    {
        List<Peer> dropped;

        lock (_gate)
        {
            dropped = [.. _peers.Where(peer => ReferenceEquals(peer.Page, page))];
        }

        foreach (var peer in dropped)
        {
            peer.Drop();
        }
    }

    /// <summary>
    /// Keeps <paramref name="page"/>'s channel down: its open sockets are dropped, and every socket it opens until
    /// <see cref="BringUp"/> is closed before any <c>welcome</c>, as an upgrade that never completes.
    /// </summary>
    /// <param name="page">The page.</param>
    public void KeepDown(IPage page)
    {
        lock (_gate)
        {
            _keptDown.Add(page);
        }

        Drop(page);
    }

    /// <summary>
    /// Closes every socket <paramref name="page"/> has open with a code and its stable reason, as the Host closes a
    /// connection whose access ended. The close follows every frame already sent to the page, in order, so a case can send
    /// a burst and close behind it.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="code">The WebSocket close status.</param>
    /// <param name="reason">The reason.</param>
    public void Close(IPage page, int code, string reason)
    {
        List<Peer> closing;

        lock (_gate)
        {
            closing = [.. _peers.Where(peer => ReferenceEquals(peer.Page, page))];
        }

        foreach (var peer in closing)
        {
            peer.Close(code, reason);
        }
    }

    /// <summary>
    /// Lets <paramref name="page"/>'s next connection attempt through.
    /// </summary>
    /// <param name="page">The page.</param>
    public void BringUp(IPage page)
    {
        lock (_gate)
        {
            _keptDown.Remove(page);
        }
    }

    /// <summary>
    /// Sends <c>tasks-changed { taskIds }</c> to every page, as the Host does after a Board-visible write.
    /// </summary>
    /// <param name="taskIds">The Tasks that changed.</param>
    public void TasksChanged(params Guid[] taskIds)
    {
        lock (_gate)
        {
            foreach (var peer in _peers)
            {
                peer.Send(new TasksChangedFrame(taskIds));
            }
        }
    }

    /// <summary>
    /// Another editor types <paramref name="first"/> and then <paramref name="second"/> at the start of the Task's text; both
    /// are admitted, but only the second is relayed. The merge holds a change that arrives before its cause, so a page
    /// converges once the cause reaches it in an answer's missing changes.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="first">The change that is never relayed.</param>
    /// <param name="second">The change relayed ahead of what it depends on.</param>
    public void RelayAheadOfItsCause(Guid taskId, string first, string second)
    {
        lock (_gate)
        {
            var replica = ReplicaOf(taskId);
            var other = _merge.LoadReplica(new ReplicaId(Guid.NewGuid()), replica.EncodeState().Span).Value!;
            var cause = other.Insert(0, first);
            var effect = other.Insert(first.Length, second);

            replica.Apply(_merge.DecodeChange(cause.Encoded.Span).Value!);
            replica.Apply(_merge.DecodeChange(effect.Encoded.Span).Value!);
            Relay(taskId, new ArrivedFrame(taskId, [effect.Encoded]), except: null);
        }
    }

    /// <summary>
    /// Another editor types <paramref name="text"/> at the start of the Task's text, admitted and never relayed; what every
    /// page joined to the Task receives instead is a change it cannot read, so it can converge only by re-bootstrapping
    /// from the hub's whole state.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="text">The change that is admitted but never relayed.</param>
    public void RelayACorruptChange(Guid taskId, string text)
    {
        lock (_gate)
        {
            var replica = ReplicaOf(taskId);
            var other = _merge.LoadReplica(new ReplicaId(Guid.NewGuid()), replica.EncodeState().Span).Value!;
            var change = other.Insert(0, text);

            replica.Apply(_merge.DecodeChange(change.Encoded.Span).Value!);
            Relay(taskId, new ArrivedFrame(taskId, [new byte[] { 0xFF, 0x00, 0xFF }]), except: null);
        }
    }

    /// <summary>
    /// People with no page in the test have the Task open: <paramref name="membershipIds"/> replaces who is present on it from
    /// elsewhere, and every page hears the Task's new state, as the Host fans it out.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="membershipIds">The Memberships present from elsewhere; none to clear them.</param>
    public void PresentElsewhere(Guid taskId, params Guid[] membershipIds)
    {
        lock (_gate)
        {
            _presentElsewhere[taskId] = [.. membershipIds];
            FanOutPresence(taskId);
        }
    }

    /// <summary>
    /// The Task a page's connection is present on, by its person's Membership, or <c>null</c>.
    /// </summary>
    /// <param name="membershipId">The page's person's Membership.</param>
    /// <returns>The Task, or <c>null</c>.</returns>
    public Guid? PresentOn(Guid membershipId)
    {
        lock (_gate)
        {
            foreach (var (peer, taskId) in _presentOn)
            {
                if (peer.MembershipId == membershipId)
                {
                    return taskId;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Another editor inserts <paramref name="text"/> at a UTF-16 index of the Task's text. Relayed, it reaches every page
    /// joined to the Task as <c>arrived</c>; not relayed, it waits in the Task's replica for the next answer's <c>missing</c>.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="index">Where in the hub's text.</param>
    /// <param name="text">The text.</param>
    /// <param name="relay">Whether to relay it now.</param>
    public void Insert(Guid taskId, int index, string text, bool relay = true) =>
        AnotherEditor(taskId, other => other.Insert(index, text), relay);

    /// <summary>
    /// Another editor deletes a UTF-16 range of the Task's text, relayed to every page joined to the Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="index">Where the range starts.</param>
    /// <param name="length">How long it is.</param>
    public void Delete(Guid taskId, int index, int length) =>
        AnotherEditor(taskId, other => other.Delete(index, length), relay: true);

    /// <summary>
    /// Sends <c>task-deleted { taskId }</c> to every page joined to the Task and releases their leases.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    public void EndTask(Guid taskId)
    {
        List<Peer> editors;

        lock (_gate)
        {
            editors = _editors.Remove(taskId, out var held) ? [.. held] : [];
        }

        foreach (var editor in editors)
        {
            editor.Send(new TaskDeletedFrame(taskId));
        }
    }

    /// <summary>
    /// The Task's text in the hub's replica.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>The text.</returns>
    public string TextOf(Guid taskId)
    {
        lock (_gate)
        {
            return ReplicaOf(taskId).Text;
        }
    }

    private static TaskCompletionSource Released() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Serve(FakeYelloApi api, IWebSocketRoute socket, Guid membershipId, IPage page)
    {
        var spaceId = Guid.Parse(socket.Url.Split('/')[^2]);
        var peer = new Peer(socket, this, membershipId, page);

        lock (_gate)
        {
            if (_keptDown.Contains(page))
            {
                peer.Drop();
                return;
            }
        }

        socket.OnClose((_, _) =>
        {
            lock (_gate)
            {
                foreach (var editors in _editors.Values)
                {
                    editors.Remove(peer);
                }

                _peers.Remove(peer);

                if (_presentOn.Remove(peer, out var left))
                {
                    FanOutPresence(left);
                }
            }
        });

        socket.OnMessage(frame => peer.Receive(frame.Text ?? string.Empty));

        lock (_gate)
        {
            peer.Send(new WelcomeFrame(SyncProtocol.Current, api.Roles.TryGetValue(spaceId, out var role) ? role : "owner"));
            _peers.Add(peer);

            // The snapshot: one frame per Task anyone has open, straight after the welcome.
            foreach (var taskId in _presentOn.Values.Concat(_presentElsewhere.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key)).Distinct())
            {
                peer.Send(PresenceFor(taskId, peer));
            }
        }
    }

    /// <summary>
    /// Under the gate: every page hears who else is on the Task, never its own person.
    /// </summary>
    private void FanOutPresence(Guid taskId)
    {
        foreach (var peer in _peers)
        {
            peer.Send(PresenceFor(taskId, peer));
        }
    }

    /// <summary>
    /// Under the gate: the Task's full state for one recipient, its own Membership left out.
    /// </summary>
    private object PresenceFor(Guid taskId, Peer recipient)
    {
        var others = _presentOn.Where(pair => pair.Value == taskId).Select(pair => pair.Key.MembershipId)
            .Concat(_presentElsewhere.GetValueOrDefault(taskId) ?? [])
            .Where(membershipId => membershipId != recipient.MembershipId)
            .Distinct()
            .ToArray();

        return new PresenceFrame(taskId, others);
    }

    private void Present(Peer peer, Guid taskId)
    {
        lock (_gate)
        {
            var moved = _presentOn.TryGetValue(peer, out var previous) && previous != taskId;

            _presentOn[peer] = taskId;

            if (moved)
            {
                FanOutPresence(previous);
            }

            FanOutPresence(taskId);
        }
    }

    private void Absent(Peer peer, Guid taskId)
    {
        lock (_gate)
        {
            if (_presentOn.TryGetValue(peer, out var on) && on == taskId)
            {
                _presentOn.Remove(peer);
                FanOutPresence(taskId);
            }
        }
    }

    private async Task ServeFrameAsync(Peer peer, string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var type = root.GetProperty("type").GetString();
        var taskId = root.TryGetProperty("taskId", out var named) ? named.GetGuid() : Guid.Empty;

        if (type == SyncFrameTypes.Ping)
        {
            peer.Send(new PongFrame());
        }
        else if (type == SyncFrameTypes.Join)
        {
            // A rejoin offers the identity the page holds; the Host reuses it, so the hub does too.
            Join(peer, taskId, root.TryGetProperty("replicaId", out var held) && held.ValueKind == JsonValueKind.String ? held.GetGuid() : null);
        }
        else if (type == SyncFrameTypes.Leave)
        {
            lock (_gate)
            {
                _editors.GetValueOrDefault(taskId)?.Remove(peer);
            }
        }
        else if (type == SyncFrameTypes.Changes)
        {
            await ChangesAsync(peer, taskId, root).ConfigureAwait(false);
        }
        else if (type == SyncFrameTypes.Present)
        {
            Present(peer, taskId);
        }
        else if (type == SyncFrameTypes.Absent)
        {
            Absent(peer, taskId);
        }
        else
        {
            peer.Send(new RefusedFrame(null, Yello.Contracts.ProblemTypes.InvalidSyncFrame));
        }
    }

    private void Join(Peer peer, Guid taskId, Guid? replicaId)
    {
        lock (_gate)
        {
            var replica = ReplicaOf(taskId);

            if (!_editors.TryGetValue(taskId, out var editors))
            {
                _editors[taskId] = editors = [];
            }

            editors.Add(peer);
            peer.Send(new JoinedFrame(taskId, replicaId ?? Guid.NewGuid(), replica.EncodeState(), replica.Version.Encoded));
        }
    }

    private async Task ChangesAsync(Peer peer, Guid taskId, JsonElement root)
    {
        Task released;

        lock (_gate)
        {
            released = _holding ? _released.Task : Task.CompletedTask;

            if (_holding)
            {
                _held.TrySetResult();
            }
        }

        await released.ConfigureAwait(false);

        if (Interlocked.Exchange(ref _failNextBatch, false))
        {
            peer.Drop();
            return;
        }

        var refuseAll = Interlocked.Exchange(ref _refuseNextBatch, false);
        var sent = root.GetProperty("changes").EnumerateArray().Select(change => change.GetBytesFromBase64()).ToList();
        var client = _merge.DecodeVersion(root.GetProperty("version").GetBytesFromBase64()).Value;

        lock (_gate)
        {
            if (_editors.GetValueOrDefault(taskId)?.Contains(peer) != true)
            {
                peer.Send(new RefusedFrame(taskId, Yello.Contracts.ProblemTypes.SyncNotJoined));
                return;
            }

            var replica = ReplicaOf(taskId);
            var before = replica.Version;
            var refused = new List<int>();
            var admitted = new List<TextChange>();

            for (var position = 0; position < sent.Count; position++)
            {
                if (!refuseAll
                    && _merge.DecodeChange(sent[position]) is { Admission: ChangeAdmission.Admitted, Value: { } change }
                    && replica.Admit(change) == ChangeAdmission.Admitted)
                {
                    admitted.Add(change);
                }
                else
                {
                    refused.Add(position);
                }
            }

            var fresh = replica.ChangesMissingFrom(before).Select(change => change.Id).ToHashSet();
            var appended = admitted.Where(change => fresh.Remove(change.Id)).Select(change => change.Encoded).ToList();
            IReadOnlyList<ReadOnlyMemory<byte>> missing = client is { } version ? [.. replica.ChangesMissingFrom(version).Select(change => change.Encoded)] : [];

            peer.Send(new AnswerFrame(taskId, refused, replica.Version.Encoded, missing));

            if (appended.Count > 0)
            {
                Relay(taskId, new ArrivedFrame(taskId, appended), except: peer);
            }
        }
    }

    private void AnotherEditor(Guid taskId, Func<ITextReplica, TextChange> edit, bool relay)
    {
        lock (_gate)
        {
            var replica = ReplicaOf(taskId);
            var other = _merge.LoadReplica(new ReplicaId(Guid.NewGuid()), replica.EncodeState().Span).Value!;
            var change = edit(other);

            replica.Apply(_merge.DecodeChange(change.Encoded.Span).Value!);

            if (relay)
            {
                Relay(taskId, new ArrivedFrame(taskId, [change.Encoded]), except: null);
            }
        }
    }

    /// <summary>
    /// Under the gate.
    /// </summary>
    private void Relay(Guid taskId, ArrivedFrame arrived, Peer? except)
    {
        foreach (var editor in _editors.GetValueOrDefault(taskId) ?? [])
        {
            if (!ReferenceEquals(editor, except))
            {
                editor.Send(arrived);
            }
        }
    }

    /// <summary>
    /// Under the gate: the Task's replica, made the first time from the seeded text under the Task's own identity.
    /// </summary>
    private ITextReplica ReplicaOf(Guid taskId)
    {
        if (!_replicas.TryGetValue(taskId, out var replica))
        {
            replica = _merge.CreateReplica(new ReplicaId(taskId));

            if (_seeds.TryGetValue(taskId, out var text) && text.Length > 0)
            {
                replica.Insert(0, text);
            }

            _replicas[taskId] = replica;
        }

        return replica;
    }

    /// <summary>
    /// One page's socket: what it sent is served in order after the upstream delay, and what is sent to it arrives in order
    /// after the downstream delay.
    /// </summary>
    private sealed class Peer(IWebSocketRoute socket, FakeSyncHub hub, Guid membershipId, IPage page)
    {
        internal Guid MembershipId => membershipId;

        internal IPage Page => page;

        /// <summary>
        /// Closes the socket as a lost connection ends, with no application reason.
        /// </summary>
        internal void Drop() => _ = socket.CloseAsync(new WebSocketRouteCloseOptions { Code = FakeYelloApi.DroppedCode, Reason = string.Empty });

        /// <summary>
        /// Closes the socket with a code and reason once every frame already sent to it has gone.
        /// </summary>
        internal void Close(int code, string reason)
        {
            lock (_order)
            {
                _outbound = _outbound.ContinueWith(
                    async _ =>
                    {
                        try
                        {
                            await socket.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason }).ConfigureAwait(false);
                        }
                        catch (PlaywrightException)
                        {
                            // The page went first.
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default).Unwrap();
            }
        }

        private readonly Lock _order = new();

        private Task _inbound = Task.CompletedTask;

        private Task _outbound = Task.CompletedTask;

        internal void Receive(string text)
        {
            var due = DateTimeOffset.UtcNow + hub.Upstream;

            lock (_order)
            {
                _inbound = _inbound.ContinueWith(
                    async _ =>
                    {
                        await UntilAsync(due).ConfigureAwait(false);
                        await hub.ServeFrameAsync(this, text).ConfigureAwait(false);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default).Unwrap();
            }
        }

        internal void Send(object frame)
        {
            var due = DateTimeOffset.UtcNow + hub.Downstream;
            var json = JsonSerializer.Serialize(frame, frame.GetType(), JsonOptions);

            lock (_order)
            {
                _outbound = _outbound.ContinueWith(
                    async _ =>
                    {
                        await UntilAsync(due).ConfigureAwait(false);

                        try
                        {
                            socket.Send(json);
                        }
                        catch (PlaywrightException)
                        {
                            // The page went while the frame was on its way.
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default).Unwrap();
            }
        }

        private static Task UntilAsync(DateTimeOffset due)
        {
            var wait = due - DateTimeOffset.UtcNow;

            return wait > TimeSpan.Zero ? Task.Delay(wait) : Task.CompletedTask;
        }
    }
}
