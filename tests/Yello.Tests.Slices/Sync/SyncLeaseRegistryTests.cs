using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Yello.Contracts.Sync;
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
public sealed class SyncLeaseRegistryTests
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

    private static SyncLeaseRegistry Registry() => new(Scopes(), NullLogger<SyncLeaseRegistry>.Instance);

    private static IServiceScopeFactory Scopes() =>
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static SyncLease Lease() => new(Guid.NewGuid(), SpaceId, Role.Member, sessionExpires: null);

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
}
