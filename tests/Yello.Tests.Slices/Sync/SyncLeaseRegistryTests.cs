using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Contracts.Sync;
using Yello.Domain.Accounts;
using Yello.Domain.Bounds;
using Yello.Domain.Memberships;
using Yello.Host.Sync;

namespace Yello.Tests.Slices.Sync;

/// <summary>
/// The lease registry without a database or a Host process: the editors-per-Task count and admission are one step, so two
/// joins racing at the limit cannot both be admitted; and a process that begins to stop ends every connection
/// <c>restarting</c>, so a client reconnects to the next process and is authorised again.
/// </summary>
/// <remarks>
/// <b>The race is forced, not timed.</b> The registry runs <see cref="SyncLeaseRegistry.BeforeAdmission"/> between the
/// count and the admission; the case starts the second join there and waits until it is queued on the registry's gate (or,
/// were the step not atomic, finished) before letting the first admit. A Host process stops by being killed in the wire
/// suites, which sends no close, so the <c>restarting</c> close is held here, over a real socket on loopback.
/// </remarks>
[Trait("Suite", "Slices")]
[Trait("Priority", "P0")]
public sealed partial class SyncLeaseRegistryTests
{
    private static readonly Guid SpaceId = Guid.NewGuid();

    /// <summary>
    /// At one below the limit, a join paused between its count and its admission holds the gate: the second join queues
    /// behind it and is refused at the bound once the first is admitted.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-25")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AR-30")]
    public async Task Two_joins_racing_at_the_limit_admit_exactly_one()
    {
        var registry = Registry();
        var taskId = Guid.NewGuid();
        var limit = BoundRegistry.For(Bound.ConcurrentEditorsPerTask).Limit;

        for (var index = 0; index < limit - 1; index++)
        {
            Assert.True(registry.TryJoin(Connection(), taskId, out _));
        }

        var (first, second) = (Connection(), Connection());
        Task<bool>? racing = null;
        BoundEntry? refusedAt = null;

        registry.BeforeAdmission = () =>
        {
            registry.BeforeAdmission = null;
            racing = Task.Run(() => registry.TryJoin(second, taskId, out refusedAt));

            // Waits on the condition, never on the clock: the second join is either queued on the gate or done.
            SpinWait.SpinUntil(() => registry.Contending == 1 || racing.IsCompleted);
        };

        var firstAdmitted = registry.TryJoin(first, taskId, out _);
        var secondAdmitted = await racing!;

        Assert.True(firstAdmitted);
        Assert.False(secondAdmitted);
        Assert.Equal(limit, refusedAt?.Limit);
    }

    /// <summary>
    /// Below the limit the same pause admits both joins: the case above refuses because of the bound, not the hook.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-25")]
    public async Task Two_joins_racing_below_the_limit_are_both_admitted()
    {
        var registry = Registry();
        var taskId = Guid.NewGuid();
        var (first, second) = (Connection(), Connection());
        Task<bool>? racing = null;

        registry.BeforeAdmission = () =>
        {
            registry.BeforeAdmission = null;
            racing = Task.Run(() => registry.TryJoin(second, taskId, out _));
            SpinWait.SpinUntil(() => registry.Contending == 1 || racing.IsCompleted);
        };

        Assert.True(registry.TryJoin(first, taskId, out _));
        Assert.True(await racing!);
    }

    /// <summary>
    /// Ending a deleted Task frees every editor's place at once: with the Task at the bound, after the end as many new
    /// editors are admitted as the bound allows, and one more is refused. Over the wire the place cannot be observed, because
    /// any join of a deleted Task is refused as not available.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-25")]
    public void Ending_a_deleted_Task_frees_every_editors_place()
    {
        var registry = Registry();
        var taskId = Guid.NewGuid();
        var limit = BoundRegistry.For(Bound.ConcurrentEditorsPerTask).Limit;

        for (var index = 0; index < limit; index++)
        {
            Assert.True(registry.TryJoin(Connection(), taskId, out _));
        }

        Assert.False(registry.TryJoin(Connection(), taskId, out _));

        registry.EndTask(SpaceId, taskId);

        for (var index = 0; index < limit; index++)
        {
            Assert.True(registry.TryJoin(Connection(), taskId, out _), $"Join {index + 1} after the end was refused.");
        }

        Assert.False(registry.TryJoin(Connection(), taskId, out _));
    }

    /// <summary>
    /// A connection is present on one Task at a time: saying it has another open leaves the first, and saying it closed a
    /// Task it is not on changes nothing.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    public void A_connection_is_present_on_one_Task_at_a_time()
    {
        var registry = Registry();
        var connection = Connection();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var membershipId = Guid.NewGuid();

        registry.Present(connection, first, membershipId);

        Assert.Equal([membershipId], registry.PresentOn(SpaceId, first));

        registry.Present(connection, second, membershipId);
        registry.Absent(connection, first);

        Assert.Empty(registry.PresentOn(SpaceId, first));
        Assert.Equal([membershipId], registry.PresentOn(SpaceId, second));
    }

    /// <summary>
    /// A connection gone silent leaves the Task's count and keeps what it had open, so being heard again counts it again; a
    /// closed connection leaves for good.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-3")]
    public void Silence_drops_Presence_until_the_connection_is_heard_and_closing_drops_it_for_good()
    {
        var registry = Registry();
        var connection = Connection();
        var taskId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();

        registry.Present(connection, taskId, membershipId);
        registry.Silent(connection);

        Assert.Empty(registry.PresentOn(SpaceId, taskId));

        registry.Heard(connection);

        Assert.Equal([membershipId], registry.PresentOn(SpaceId, taskId));

        registry.Remove(connection);
        registry.Heard(connection);

        Assert.Empty(registry.PresentOn(SpaceId, taskId));
    }

    /// <summary>
    /// A <c>present</c> still being served when its connection ended - a removed Member, say - does not bring back the
    /// Presence the end took away.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    public void A_present_served_after_its_connection_ended_changes_nothing()
    {
        var registry = Registry();
        var connection = Connection();
        var taskId = Guid.NewGuid();

        connection.End(SyncEnds.AccessEnded);
        registry.Present(connection, taskId, Guid.NewGuid());

        Assert.Empty(registry.PresentOn(SpaceId, taskId));
    }

    /// <summary>
    /// When the process begins to stop, every open connection is closed <c>4503 restarting</c>.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-14")]
    public async Task A_stopping_process_closes_every_connection_restarting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var registry = Registry();
        using var outbound = new TcpClient();
        var (server, client, inbound) = await SocketPairAsync(outbound, cancellationToken);

        using (inbound)
        using (server)
        using (client)
        {
            var connection = new SyncConnection(server, Lease(), new SyncOptions(), NullLogger.Instance);
            var dispatcher = new SyncFrameDispatcher(Scopes(), registry, NullLogger<SyncFrameDispatcher>.Instance);

            registry.Add(connection);

            var running = connection.RunAsync(dispatcher, TimeProvider.System);
            var buffer = new byte[4096];
            var welcome = await client.ReceiveAsync(buffer, cancellationToken);

            Assert.Contains(SyncFrameTypes.Welcome, Encoding.UTF8.GetString(buffer, 0, welcome.Count), StringComparison.Ordinal);

            registry.EndAll();

            var closed = await client.ReceiveAsync(buffer, cancellationToken);

            Assert.Equal(WebSocketMessageType.Close, closed.MessageType);
            Assert.Equal(SyncCloseReasons.RestartingCode, Convert.ToInt32(client.CloseStatus, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(SyncCloseReasons.Restarting, client.CloseStatusDescription);

            await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            await running.WaitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Two pushes for one lease are two decisions: the first finding nothing changed does not let frames through while
    /// the second is still under way.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-9")]
    public async Task A_lease_marked_by_two_changes_stands_again_only_once_both_are_decided()
    {
        var lease = Lease();

        lease.MarkPending();
        lease.MarkPending();
        lease.Reissue();

        var waiting = lease.EndedAsync();

        Assert.False(lease.IsUsable);
        Assert.False(waiting.IsCompleted);

        lease.Reissue();

        Assert.True(lease.IsUsable);
        Assert.Null(await waiting);
    }

    /// <summary>
    /// A pushed <c>MembershipChanged</c> is decided by one Membership read: the same Role keeps the connection (a frame
    /// sent after the push is served once the decision is in), another Role closes it <c>role-changed</c>, and no
    /// Membership closes it <c>access-ended</c>.
    /// </summary>
    /// <param name="found">The Role the read finds, or <c>null</c> for no Membership.</param>
    /// <param name="closed">The close reason expected, or <c>null</c> when the connection is kept.</param>
    [Theory]
    [InlineData(Role.Member, null)]
    [InlineData(Role.Viewer, "role-changed")]
    [InlineData(null, "access-ended")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "NFR-2")]
    public async Task A_pushed_change_keeps_or_ends_the_connection_by_the_Membership_it_finds(Role? found, string? closed)
    {
        var lease = Lease();
        var registry = Registry(found, new SessionStanding(ValidAfter: null));

        await ServeOneFrameAsync(registry, lease, TimeProvider.System, _ => registry.Invalidate(new MembershipChanged(lease.AccountId, lease.SpaceId)), closed);
    }

    /// <summary>
    /// A connection registered after a sign-out it never heard about is closed <c>session-ended</c> by the one read made
    /// when it registers; a Session issued after the Account's last sign-out keeps it.
    /// </summary>
    /// <param name="signedOutAfterIssue">Whether the Account signed out after the Session was issued.</param>
    /// <param name="closed">The close reason expected, or <c>null</c> when the connection is kept.</param>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "session-ended")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "NFR-2")]
    public async Task A_connection_confirmed_after_registering_is_closed_by_a_sign_out_it_missed(bool signedOutAfterIssue, string? closed)
    {
        var issued = DateTimeOffset.UtcNow;
        var lease = new SyncLease(Guid.NewGuid(), SpaceId, Role.Member, sessionExpires: null, sessionIssued: issued);
        var registry = Registry(Role.Member, new SessionStanding(signedOutAfterIssue ? issued.AddSeconds(1) : issued.AddSeconds(-1)));

        await ServeOneFrameAsync(registry, lease, TimeProvider.System, connection => _ = registry.ConfirmAsync(connection), closed);
    }

    /// <summary>
    /// A frame that arrives after the Session's captured expiry closes the connection <c>session-ended</c> and is not
    /// answered.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-8")]
    public async Task A_frame_after_the_Session_expires_closes_session_ended()
    {
        var now = DateTimeOffset.UtcNow;
        var lease = new SyncLease(Guid.NewGuid(), SpaceId, Role.Member, sessionExpires: now.AddSeconds(-1), sessionIssued: null);

        await ServeOneFrameAsync(Registry(), lease, new FixedClock(now), _ => { }, "session-ended");
    }

    /// <summary>
    /// Runs a connection on <paramref name="lease"/> over a real socket pair, applies <paramref name="before"/>, sends one
    /// <c>ping</c>, and expects a <c>pong</c> when <paramref name="closed"/> is <c>null</c>, or that close reason.
    /// </summary>
    private static async Task ServeOneFrameAsync(SyncLeaseRegistry registry, SyncLease lease, TimeProvider clock, Action<SyncConnection> before, string? closed)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var outbound = new TcpClient();
        var (server, client, inbound) = await SocketPairAsync(outbound, cancellationToken);

        using (inbound)
        using (server)
        using (client)
        {
            var connection = new SyncConnection(server, lease, new SyncOptions(), NullLogger.Instance);
            var dispatcher = new SyncFrameDispatcher(Scopes(), registry, NullLogger<SyncFrameDispatcher>.Instance);

            registry.Add(connection);

            var running = connection.RunAsync(dispatcher, clock);
            var buffer = new byte[4096];

            _ = await client.ReceiveAsync(buffer, cancellationToken);

            before(connection);

            await client.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"ping\"}"), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);

            var received = await client.ReceiveAsync(buffer, cancellationToken);

            if (closed is null)
            {
                Assert.Equal(WebSocketMessageType.Text, received.MessageType);
                Assert.Contains(SyncFrameTypes.Pong, Encoding.UTF8.GetString(buffer, 0, received.Count), StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(WebSocketMessageType.Close, received.MessageType);
                Assert.Equal(closed, client.CloseStatusDescription);
            }

            await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            await running.WaitAsync(cancellationToken);
            registry.Remove(connection);
        }
    }

    private static SyncLeaseRegistry Registry() => new(Scopes(), NullLogger<SyncLeaseRegistry>.Instance);

    private static SyncLeaseRegistry Registry(Role? found, SessionStanding standing)
    {
        var services = new ServiceCollection();

        services.AddScoped<IActiveSpaceResolver>(_ => new FixedResolver(found));
        services.AddScoped<IAccountSessionStore>(_ => new FixedSessions(standing));

        return new(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<SyncLeaseRegistry>.Instance);
    }

    private static IServiceScopeFactory Scopes() =>
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static SyncLease Lease() => new(Guid.NewGuid(), SpaceId, Role.Member, sessionExpires: null, sessionIssued: null);

    private static SyncConnection Connection() =>
        new(WebSocket.CreateFromStream(Stream.Null, new WebSocketCreationOptions { IsServer = true }), Lease(), new SyncOptions(), NullLogger.Instance);

    /// <summary>
    /// A server and a client WebSocket over a real loopback connection.
    /// </summary>
    private static async Task<(WebSocket Server, WebSocket Client, TcpClient Inbound)> SocketPairAsync(TcpClient outbound, CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);

        listener.Start();

        try
        {
            var accepting = listener.AcceptTcpClientAsync(cancellationToken);
            var port = (listener.LocalEndpoint as IPEndPoint)?.Port ?? throw new InvalidOperationException("The listener has no port.");

            await outbound.ConnectAsync(IPAddress.Loopback, port, cancellationToken);

            var inbound = await accepting;
            var keepAlive = TimeSpan.Zero;

            return (
                WebSocket.CreateFromStream(inbound.GetStream(), new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = keepAlive }),
                WebSocket.CreateFromStream(outbound.GetStream(), new WebSocketCreationOptions { IsServer = false, KeepAliveInterval = keepAlive }),
                inbound);
        }
        finally
        {
            listener.Stop();
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedResolver(Role? found) : IActiveSpaceResolver
    {
        public Task<IActiveSpaceUnitOfWork?> BeginAsync(Guid accountId, Guid spaceId, CancellationToken cancellationToken) =>
            Task.FromResult<IActiveSpaceUnitOfWork?>(found is { } role ? new ReadOnlyUnit(new ActiveSpaceContext(accountId, spaceId, role)) : null);
    }

    private sealed class ReadOnlyUnit(ActiveSpaceContext context) : IActiveSpaceUnitOfWork
    {
        public ActiveSpaceContext Context => context;

        public Task CompleteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FixedSessions(SessionStanding standing) : IAccountSessionStore
    {
        public Task<SessionStanding?> FindAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult<SessionStanding?>(standing);

        public Task EndSessionsAsync(Guid accountId, DateTimeOffset at, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
