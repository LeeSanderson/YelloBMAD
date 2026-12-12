using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Contracts.Sync;
using Yello.Domain.Accounts;
using Yello.Domain.Memberships;
using Yello.Host.Sync;

namespace Yello.Tests.Slices.Sync;

/// <summary>
/// The channel's robustness without a database: another editor's frame relayed while a lease waits on a decision is held
/// in order and delivered if the lease is re-issued, and discarded unread if it ends; a connection accepted after the
/// process began to stop is closed <c>restarting</c> at once; and a peer that stops reading while it floods the channel
/// is closed <c>restarting</c> when the outbox reaches its capacity, rather than growing it without bound.
/// </summary>
/// <remarks>
/// <b>The decision is held, not timed.</b> The registry's one Membership read goes through a resolver that waits on a gate
/// the case opens, so the relay is certain to land while the lease is pending.
/// </remarks>
public sealed partial class SyncLeaseRegistryTests
{
    /// <summary>
    /// The outbox capacity's name on <see cref="SyncOptions"/>: a stand-in, read by reflection until the setting exists.
    /// </summary>
    private const string OutboxCapacityProperty = "OutboxCapacity";

    private const int FloodedPings = 50_000;

    /// <summary>
    /// A relay that lands while the lease is pending a decision is held, and is delivered, in order, ahead of the next
    /// answer once the decision finds nothing changed and re-issues the lease.
    /// </summary>
    [Fact(Skip = "red: AC9 - a relay while the lease is pending is dropped, not held")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-9")]
    [Trait("Priority", "P1")]
    public async Task A_relay_while_the_lease_is_pending_is_delivered_when_the_lease_is_reissued()
    {
        var frames = await RelayDuringADecisionAsync(found: Role.Member);

        Assert.Contains(frames, frame => frame.Contains($"\"type\":\"{SyncFrameTypes.Arrived}\"", StringComparison.Ordinal));
        Assert.True(
            frames.FindIndex(frame => frame.Contains(SyncFrameTypes.Arrived, StringComparison.Ordinal)) < frames.FindIndex(frame => frame.Contains(SyncFrameTypes.Pong, StringComparison.Ordinal)),
            "The held relay was not delivered ahead of the next answer.");
    }

    /// <summary>
    /// A relay that lands while the lease is pending is discarded unread when the decision ends the lease: nothing is sent
    /// before the <c>access-ended</c> close.
    /// </summary>
    /// <remarks>
    /// Green before relays are held (they are dropped), so it stands as a regression gate for the hold.
    /// </remarks>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-9")]
    [Trait("Priority", "P1")]
    public async Task A_relay_while_the_lease_is_pending_is_discarded_when_the_lease_ends()
    {
        var frames = await RelayDuringADecisionAsync(found: null);

        Assert.DoesNotContain(frames, frame => frame.Contains(SyncFrameTypes.Arrived, StringComparison.Ordinal));
        Assert.Equal("close:" + SyncCloseReasons.AccessEnded, frames[^1]);
    }

    /// <summary>
    /// A connection accepted after <c>ApplicationStopping</c> fired is closed <c>4503 restarting</c> at once: it is never
    /// served, so its <c>ping</c> is not answered.
    /// </summary>
    [Fact(Skip = "red: AC9 - the registry does not remember that it is stopping")]
    [Trait("Requirement", "AD-14")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_connection_accepted_after_stopping_began_is_closed_restarting_at_once()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var registry = Registry();
        using var outbound = new TcpClient();
        var (server, client, inbound) = await SocketPairAsync(outbound, cancellationToken);
        var seen = new List<string>();

        registry.EndAll();

        using (inbound)
        using (server)
        using (client)
        {
            var connection = new SyncConnection(server, Lease(), new SyncOptions(), NullLogger.Instance);
            var dispatcher = new SyncFrameDispatcher(Scopes(), registry, NullLogger<SyncFrameDispatcher>.Instance);

            registry.Add(connection);

            var running = connection.RunAsync(dispatcher, TimeProvider.System);

            await client.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"ping\"}"), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            seen.AddRange(await ReadUntilPongOrCloseAsync(client, cancellationToken));

            if (client.State == WebSocketState.CloseReceived)
            {
                await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }
            else
            {
                await client.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }

            await running.WaitAsync(cancellationToken);
        }

        Assert.DoesNotContain(seen, frame => frame.Contains(SyncFrameTypes.Pong, StringComparison.Ordinal));
        Assert.Equal("close:" + SyncCloseReasons.Restarting, seen[^1]);
    }

    /// <summary>
    /// A peer that floods <c>ping</c> without reading fills the outbox; when it reaches the configured capacity the
    /// connection is closed <c>4503 restarting</c>. The close is the assertion: fewer answers than pings arrive before it.
    /// </summary>
    [Fact(Skip = "red: AC9 - the outbox is unbounded and SyncOptions has no capacity")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-14")]
    [Trait("Priority", "P1")]
    public async Task A_peer_that_floods_without_reading_is_closed_restarting_at_the_outbox_capacity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = new SyncOptions();
        var capacity = typeof(SyncOptions).GetProperty(OutboxCapacityProperty, BindingFlags.Public | BindingFlags.Instance);

        Assert.True(capacity is not null, $"SyncOptions declares no {OutboxCapacityProperty} yet.");
        capacity.SetValue(options, 16);

        var registry = Registry();
        using var outbound = new TcpClient { ReceiveBufferSize = 1024 };
        var (server, client, inbound) = await SocketPairAsync(outbound, cancellationToken);
        var pongs = 0;
        string? closed = null;

        using (inbound)
        using (server)
        using (client)
        {
            inbound.SendBufferSize = 1024;

            var connection = new SyncConnection(server, Lease(), options, NullLogger.Instance);
            var dispatcher = new SyncFrameDispatcher(Scopes(), registry, NullLogger<SyncFrameDispatcher>.Instance);

            registry.Add(connection);

            var running = connection.RunAsync(dispatcher, TimeProvider.System);
            var ping = Encoding.UTF8.GetBytes("{\"type\":\"ping\"}");

            for (var index = 0; index < FloodedPings; index++)
            {
                await client.SendAsync(ping, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }

            var buffer = new byte[4096];

            // Read only now: stop at the close, or once every ping has been answered, which is the unbounded outbox.
            while (closed is null && pongs < FloodedPings)
            {
                var received = await client.ReceiveAsync(buffer, cancellationToken);

                if (received.MessageType == WebSocketMessageType.Close)
                {
                    closed = client.CloseStatusDescription;
                }
                else if (received.EndOfMessage)
                {
                    pongs++;
                }
                else
                {
                    // A frame split across reads is counted once, at its end.
                }
            }

            if (client.State == WebSocketState.CloseReceived)
            {
                await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }
            else
            {
                await client.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }

            await running.WaitAsync(cancellationToken);
            registry.Remove(connection);
        }

        Assert.Equal(SyncCloseReasons.Restarting, closed);
        Assert.True(pongs < FloodedPings, $"Every one of {FloodedPings} pings was answered: the outbox grew without bound.");
    }

    /// <summary>
    /// Runs a connection, pushes a Membership change whose decision waits on a gate, relays another editor's frame while
    /// the lease is pending, lets the decision find <paramref name="found"/>, then sends a <c>ping</c>. Answers what the
    /// client read, in order, up to the <c>pong</c> or the close (as <c>close:{reason}</c>).
    /// </summary>
    private static async Task<List<string>> RelayDuringADecisionAsync(Role? found)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lease = Lease();
        var services = new ServiceCollection();

        services.AddScoped<IActiveSpaceResolver>(_ => new GatedResolver(gate.Task, found));
        services.AddScoped<IAccountSessionStore>(_ => new FixedSessions(new SessionStanding(ValidAfter: null)));

        var registry = new SyncLeaseRegistry(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<SyncLeaseRegistry>.Instance);
        using var outbound = new TcpClient();
        var (server, client, inbound) = await SocketPairAsync(outbound, cancellationToken);
        var seen = new List<string>();

        using (inbound)
        using (server)
        using (client)
        {
            var connection = new SyncConnection(server, lease, new SyncOptions(), NullLogger.Instance);
            var dispatcher = new SyncFrameDispatcher(Scopes(), registry, NullLogger<SyncFrameDispatcher>.Instance);

            registry.Add(connection);

            var running = connection.RunAsync(dispatcher, TimeProvider.System);
            var buffer = new byte[4096];

            _ = await client.ReceiveAsync(buffer, cancellationToken);

            registry.Invalidate(new MembershipChanged(lease.AccountId, lease.SpaceId));
            Assert.False(lease.IsUsable);

            connection.Relay(new ArrivedFrame(Guid.NewGuid(), [new byte[] { 1, 2, 3 }]));
            gate.SetResult();

            await client.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"ping\"}"), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            seen.AddRange(await ReadUntilPongOrCloseAsync(client, cancellationToken));

            if (client.State == WebSocketState.CloseReceived)
            {
                await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }
            else
            {
                await client.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken);
            }

            await running.WaitAsync(cancellationToken);
            registry.Remove(connection);
        }

        return seen;
    }

    /// <summary>
    /// The text frames read, in order, up to and including the first <c>pong</c>, or ending <c>close:{reason}</c>.
    /// </summary>
    private static async Task<List<string>> ReadUntilPongOrCloseAsync(WebSocket client, CancellationToken cancellationToken)
    {
        var seen = new List<string>();
        var buffer = new byte[16 * 1024];

        while (true)
        {
            var received = await client.ReceiveAsync(buffer, cancellationToken);

            if (received.MessageType == WebSocketMessageType.Close)
            {
                seen.Add("close:" + client.CloseStatusDescription);
                return seen;
            }

            var text = Encoding.UTF8.GetString(buffer, 0, received.Count);

            seen.Add(text);

            if (text.Contains($"\"type\":\"{SyncFrameTypes.Pong}\"", StringComparison.Ordinal))
            {
                return seen;
            }
        }
    }

    /// <summary>
    /// The registry's one Membership read, held until the case opens the gate.
    /// </summary>
    private sealed class GatedResolver(Task gate, Role? found) : IActiveSpaceResolver
    {
        public async Task<IActiveSpaceUnitOfWork?> BeginAsync(Guid accountId, Guid spaceId, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

            return found is { } role ? new ReadOnlyUnit(new ActiveSpaceContext(accountId, spaceId, role)) : null;
        }
    }
}
