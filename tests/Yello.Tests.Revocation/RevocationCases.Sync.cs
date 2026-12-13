using System.Net;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;
using Yello.Contracts.Projects;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Merge;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// The sync channel's step on every revocation row: two connections are open on the Space the event acts on, one joined to
/// a Task, before the event. After it, a <c>changes</c> frame on the joined connection is not persisted and not answered,
/// and that connection closes with the stated reason; when the event went through the product, its push closes the other
/// connection too, with nothing sent on it. Here the close is asserted, not its time: <c>RevocationTimingTests</c> holds
/// every pushed row to one second from the act, alone, and <c>VerifyHeldEditAsync</c> carries an edit held unsent across
/// the event.
/// </summary>
/// <remarks>
/// An event made with raw SQL publishes no <c>MembershipChanged</c>, so nothing is pushed: the next frame that writes is
/// what meets the change, under the Memberships lock. That is the correctness the channel rests on, and it is all those
/// rows can show: no live-session time is asserted on them, because nothing would ever close an idle connection.
/// </remarks>
internal static partial class RevocationCases
{
    /// <summary>
    /// After the event, the frame and the close.
    /// </summary>
    /// <param name="Code">The close code the connections end with.</param>
    /// <param name="ByPush">Whether the event was pushed, so the idle connection closes without sending anything.</param>
    private sealed record SyncEnded(int Code, bool ByPush) : NextAnswer($"the next changes frame is dropped unanswered and the channel closes {Code}{(ByPush ? ", pushed" : string.Empty)}")
    {
        public static SyncEnded Pushed(int code) => new(code, ByPush: true);

        public static SyncEnded OnTheNextFrame(int code) => new(code, ByPush: false);

        public override async Task VerifyAsync(RevocationContext context, IsolationSurface surface)
        {
            await using var watch = SyncWatch.Of(context);

            if (ByPush)
            {
                _ = await watch.Watched.DrainToCloseAsync();

                Assert.Equal(Code, watch.Watched.CloseCode);
            }

            var frames = await watch.SendChangeAsync();

            Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == SyncFrameTypes.Answer);
            Assert.Equal(Code, watch.Writer.CloseCode);
            Assert.Equal(0, await context.World.Database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));
        }
    }

    /// <summary>
    /// The event changed nothing: the next <c>changes</c> frame is answered and persisted, and the idle connection still
    /// answers a ping.
    /// </summary>
    private sealed record SyncStillServed() : NextAnswer("the next changes frame is answered and persisted; the channel stays")
    {
        public override async Task VerifyAsync(RevocationContext context, IsolationSurface surface)
        {
            await using var watch = SyncWatch.Of(context);

            var frames = await watch.SendChangeAsync(drain: false);

            Assert.Equal(0, frames[^1].GetProperty("refused").GetArrayLength());
            Assert.Equal(1, await context.World.Database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));

            await watch.Watched.SendAsync(SyncWire.Ping());
            _ = await watch.Watched.ReceiveUntilAsync(SyncFrameTypes.Pong);
        }
    }

    /// <summary>
    /// A Token is no credential for the channel. The upgrade with the Token alone is the no-credential
    /// <c>401</c>, the same as with nothing, and nothing is stamped.
    /// </summary>
    private sealed record SyncTokenRefused() : NextAnswer("the upgrade with a Token alone: 401 = no credential, nothing stamped")
    {
        public override async Task VerifyAsync(RevocationContext context, IsolationSurface surface)
        {
            await using (SyncWatch.Of(context))
            {
                var headers = SyncWire.UpgradeHeaders(SyncWire.ClientOrigin, SyncWire.Protocol);
                var path = SyncRoutes.SyncOf(context.Actor.SpaceId);
                var withToken = await new WireSession(context.World.Host.Client).SendWithTokenAndHeadersAsync(HttpMethod.Get, path, context.Actor.TokenPlaintext, null, headers);
                var withNothing = await new WireSession(context.World.Host.Client).SendWithHeadersAsync(HttpMethod.Get, path, null, headers, withAntiforgeryToken: false);

                Assert.Equal(HttpStatusCode.Unauthorized, withToken.StatusCode);
                Assert.Equal(withNothing.StatusCode, withToken.StatusCode);
                Assert.Equal(withNothing.Body, withToken.Body);
                Assert.Null(await context.World.Database.SessionsValidAfterAsync(context.Actor.AccountId));
            }
        }
    }
}

/// <summary>
/// The two connections a Sync row holds open across its event, on the Space the event acts on, and the Task one of them
/// has joined.
/// </summary>
internal sealed class SyncWatch : IAsyncDisposable
{
    private static readonly ConditionalWeakTable<RevocationContext, SyncWatch> Watches = new();

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private SyncSocket? _watched;

    private SyncSocket? _writer;

    private ITextReplica? _editor;

    private SyncSocket? _holder;

    private ProductActor? _view;

    private (byte[] Change, byte[] Version)? _held;

    /// <summary>
    /// The text of the edit held unsent across the event, on a third connection with a replica of its own, so it never
    /// depends on a change the writer sends. Never printed in a failure message.
    /// </summary>
    public string HeldText { get; } = "held across the event " + Guid.NewGuid().ToString("N");

    /// <summary>
    /// The text of the change the writer sends at the act, whose answer is not read before the event.
    /// </summary>
    public string InFlightText { get; } = "in flight at the event " + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Whether this run holds an unsent edit and, at the act, sends one in flight.
    /// </summary>
    public bool HoldsEdits { get; private set; }

    /// <summary>
    /// The <see cref="System.Diagnostics.Stopwatch"/> timestamp taken immediately before the event's mutating request, or
    /// <c>null</c> when the event never marked its act.
    /// </summary>
    public long? ActStarted { get; private set; }

    /// <summary>
    /// What <see cref="Watched"/> had sent when the act started.
    /// </summary>
    public int? WatchedSentAtAct { get; private set; }

    /// <summary>
    /// A Member of the Space who remains after the event, who reads the description over REST; <c>null</c> on the rows
    /// where nobody remains.
    /// </summary>
    public ProductActor? RemainingReader { get; private set; }

    /// <summary>
    /// The actor the watch is open as, seen from the Space the event acts on.
    /// </summary>
    public ProductActor View => _view ?? throw new InvalidOperationException("The watch was never opened.");

    /// <summary>
    /// The connection that holds the unsent edit.
    /// </summary>
    public SyncSocket Holder => _holder ?? throw new InvalidOperationException("The watch holds no edit.");

    /// <summary>
    /// The connection that sends nothing after the event.
    /// </summary>
    public SyncSocket Watched => _watched ?? throw new InvalidOperationException("The watch was never opened.");

    /// <summary>
    /// The connection joined to <see cref="TaskId"/>.
    /// </summary>
    public SyncSocket Writer => _writer ?? throw new InvalidOperationException("The watch was never opened.");

    /// <summary>
    /// The Space both connections are open on.
    /// </summary>
    public Guid SpaceId { get; private set; }

    /// <summary>
    /// The Task the writer joined.
    /// </summary>
    public Guid TaskId { get; private set; }

    /// <summary>
    /// Starts a watch for the row's run on the channel, open on the actor's own Space.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns>A task.</returns>
    public static async Task StartAsync(RevocationContext context)
    {
        var watch = new SyncWatch();

        Watches.AddOrUpdate(context, watch);
        await watch.OpenAsync(context.World, context.Actor);
    }

    /// <summary>
    /// Moves a running watch onto the Space an event is about to act on; does nothing on the HTTP surfaces.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="view">The actor, seen from that Space.</param>
    /// <returns>A task.</returns>
    public static Task BeforeActAsync(RevocationContext context, ProductActor view) =>
        Watches.TryGetValue(context, out var watch) ? watch.OpenAsync(context.World, view) : Task.CompletedTask;

    /// <summary>
    /// The run's watch.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns>The watch.</returns>
    public static SyncWatch Of(RevocationContext context) =>
        Watches.TryGetValue(context, out var watch) ? watch : throw new InvalidOperationException("The Sync run started no watch.");

    /// <summary>
    /// Makes the run's watch hold an unsent edit across the event, now and on every reopen.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns>A task.</returns>
    public static Task HoldEditsAcrossAsync(RevocationContext context)
    {
        var watch = Of(context);

        watch.HoldsEdits = true;

        return watch.OpenHolderAsync(context.World, watch.View);
    }

    /// <summary>
    /// Marks the act: called by an event immediately before its mutating request, after its setup and anchors, so the
    /// live-session clock measures the act alone. When the run holds edits, the writer first sends a change whose answer is
    /// not read. Does nothing on the HTTP surfaces.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns>A task.</returns>
    public static async Task ActStartingAsync(RevocationContext context)
    {
        if (!Watches.TryGetValue(context, out var watch))
        {
            return;
        }

        if (watch.HoldsEdits)
        {
            await watch.SendInFlightAsync();
        }

        watch.WatchedSentAtAct = watch.Watched.SentCount;
        watch.ActStarted = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// Names the Member who remains in the Space after the event. Does nothing on the HTTP surfaces.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="reader">The remaining Member, seen from that Space.</param>
    public static void RemainsAfter(RevocationContext context, ProductActor reader)
    {
        if (Watches.TryGetValue(context, out var watch))
        {
            watch.RemainingReader = reader;
        }
    }

    /// <summary>
    /// Sends the held edit on <see cref="Holder"/> and reads what comes back: to the close, or to the answer.
    /// </summary>
    /// <param name="drain">Whether to read to the close rather than to the answer.</param>
    /// <returns>The frames received.</returns>
    public async Task<IReadOnlyList<JsonElement>> SendHeldAsync(bool drain = true)
    {
        try
        {
            await Holder.SendAsync(HeldFrame());
        }
        catch (WebSocketException)
        {
            // The server had closed it already: the frame never left, which is the same outcome.
        }

        return drain ? await Holder.DrainToCloseAsync() : await Holder.ReceiveUntilAsync(SyncFrameTypes.Answer);
    }

    /// <summary>
    /// The held edit as a <c>changes</c> frame, the same bytes whichever connection carries it.
    /// </summary>
    /// <returns>The frame.</returns>
    public string HeldFrame()
    {
        var (change, version) = _held ?? throw new InvalidOperationException("The watch holds no edit.");

        return SyncWire.Changes(TaskId, [change], version);
    }

    /// <summary>
    /// Sends one insert to the joined Task on the writer and reads what comes back: to the close, or to the answer.
    /// </summary>
    /// <param name="drain">Whether to read to the close rather than to the answer.</param>
    /// <returns>The frames received.</returns>
    public async Task<IReadOnlyList<JsonElement>> SendChangeAsync(bool drain = true)
    {
        var editor = _editor ?? throw new InvalidOperationException("The watch was never opened.");
        var change = editor.Insert(0, "written by a revocation case");

        try
        {
            await Writer.SendAsync(SyncWire.Changes(TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
        }
        catch (WebSocketException)
        {
            // The server had closed it already: the frame never left, which is the same outcome.
        }

        return drain ? await Writer.DrainToCloseAsync() : await Writer.ReceiveUntilAsync(SyncFrameTypes.Answer);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var socket in new[] { _watched, _writer, _holder })
        {
            if (socket is not null)
            {
                await socket.DisposeAsync();
            }
        }

        (_watched, _writer, _holder, _held) = (null, null, null, null);
    }

    /// <summary>
    /// A Project and a Task created in the view's Space through the product, by its Session.
    /// </summary>
    /// <param name="view">The actor, seen from the Space.</param>
    /// <returns>The Task's id.</returns>
    internal static async Task<Guid> TaskInAsync(ProductActor view)
    {
        var project = IdIn(await view.SendAsync(IsolationSurface.Session, HttpMethod.Post, ProjectRoutes.ListIn(view.SpaceId)));

        return IdIn(await view.SendAsync(
            IsolationSurface.Session,
            HttpMethod.Post,
            TaskRoutes.CreateIn(view.SpaceId, project),
            System.Net.Http.Json.JsonContent.Create(new CreateTaskRequest("A Task the channel edits"), options: JsonOptions),
            headers: null));
    }

    /// <summary>
    /// Joins <paramref name="taskId"/> on <paramref name="socket"/> and loads the replica the server handed out.
    /// </summary>
    /// <param name="socket">An open connection.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The joined replica.</returns>
    internal static async Task<ITextReplica> JoinAsync(SyncSocket socket, Guid taskId)
    {
        await socket.SendAsync(SyncWire.Join(taskId));

        var joined = (await socket.ReceiveUntilAsync(SyncFrameTypes.Joined))[^1];
        var loaded = TextMerge.CreateStrategy().LoadReplica(new ReplicaId(Guid.Parse(SyncWire.StringIn(joined, "replicaId")!)), SyncWire.BytesIn(joined, "state") ?? []);

        return loaded.Value ?? throw new InvalidOperationException("The joined state did not load.");
    }

    private async Task OpenHolderAsync(RevocationWorld world, ProductActor view)
    {
        _holder = await view.ConnectSyncAsync(world.Host.Client, view.SpaceId);

        var replica = await JoinAsync(_holder, TaskId);
        var change = replica.Insert(0, HeldText);

        _held = (change.Encoded.ToArray(), replica.Version.Encoded.ToArray());
    }

    private async Task SendInFlightAsync()
    {
        var editor = _editor ?? throw new InvalidOperationException("The watch was never opened.");
        var change = editor.Insert(0, InFlightText);

        await Writer.SendAsync(SyncWire.Changes(TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
    }

    private async Task OpenAsync(RevocationWorld world, ProductActor view)
    {
        await DisposeAsync();

        _view = view;
        SpaceId = view.SpaceId;
        TaskId = await TaskInAsync(view);

        _watched = await view.ConnectSyncAsync(world.Host.Client, view.SpaceId);
        _ = await _watched.ReceiveUntilAsync(SyncFrameTypes.Welcome);

        _writer = await view.ConnectSyncAsync(world.Host.Client, view.SpaceId);
        _editor = await JoinAsync(_writer, TaskId);

        if (HoldsEdits)
        {
            await OpenHolderAsync(world, view);
        }
    }

    private static Guid IdIn(WireResponse created)
    {
        Assert.True(created.StatusCode == HttpStatusCode.Created, $"Seeding through the product: {created.StatusCode} {created.Body}");

        using var document = JsonDocument.Parse(created.Body);

        return document.RootElement.GetProperty("id").GetGuid();
    }
}
