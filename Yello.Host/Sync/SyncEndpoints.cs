using Microsoft.AspNetCore.Authentication;
using Yello.Application.Spaces;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Domain.Memberships;
using Yello.Host.ApiTokens;
using Yello.Host.Sessions;
using Yello.Host.Spaces;

namespace Yello.Host.Sync;

/// <summary>
/// The sync channel's upgrade: <c>GET /api/v1/spaces/{spaceId}/sync</c>, an ordinary Space-scoped request the pipeline
/// resolves, records and bounds, answered by accepting the socket once its unit of work has committed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read capability, Session only.</b> Every Role may hold a lease, a Viewer included; what a frame may do is judged per
/// frame. A Token's socket would outlive the Token's deletion, which publishes nothing, and scripts keep the REST routes.
/// </para>
/// <para>
/// <b>The connection grants nothing by itself.</b> The endpoint only issues the lease from the context the pipeline
/// resolved; the socket is accepted when the result executes, after the pipeline has committed, so no transaction, unit
/// of work or request-scoped state is held for the connection's life.
/// </para>
/// </remarks>
internal static class SyncEndpoints
{
    private static readonly string[] UpgradeMethods = [HttpMethods.Get, HttpMethods.Connect];

    /// <summary>
    /// Registers the upgrade.
    /// </summary>
    /// <remarks>
    /// <c>CONNECT</c> as well as <c>GET</c>: a browser that speaks HTTP/2 to the Host opens a WebSocket with an extended
    /// <c>CONNECT</c> (RFC 8441), which Kestrel accepts. A <c>GET</c>-only route would answer it the fallback <c>404</c>,
    /// and that tab would never connect, so nothing could be pushed to it.
    /// </remarks>
    /// <param name="endpoints">The route builder.</param>
    /// <returns>The registered route.</returns>
    internal static RouteHandlerBuilder MapSync(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapMethods(SyncRoutes.Sync, UpgradeMethods, Upgrade)
            .RequiresCapability(Capability.ReadProjectsAndTasks)
            .SessionOnly()
            .WithMetadata(SyncChannelEndpoint.Instance);

    /// <summary>
    /// Issues the lease and answers with the result that accepts the socket.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    /// <returns>The result.</returns>
    internal static IResult Upgrade(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var context = httpContext.RequestServices.GetRequiredService<ActiveSpaceContext>();
        var ticket = httpContext.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult?.Properties;

        return new SyncSessionResult(SyncLeaseRegistry.Issue(context, ticket?.ExpiresUtc, ticket is null ? null : SessionRevocation.IssuedAt(ticket)));
    }

    /// <summary>
    /// Refuses an upgrade the channel cannot take before any Space is resolved: a request with no upgrade, an <c>Origin</c>
    /// that is absent or not the client's, or one offering no subprotocol the server speaks. Passes every other endpoint.
    /// </summary>
    /// <remarks>
    /// The Origin check stands in for what CORS and anti-forgery give every other route: neither applies to a WebSocket
    /// upgrade, and the Session cookie is <c>SameSite=None</c>. It runs before resolution, so it says nothing about the
    /// Space and is not recorded as an access refusal.
    /// </remarks>
    /// <param name="context">The request.</param>
    /// <param name="next">The rest of the pipeline.</param>
    /// <returns>The refusal, or whatever the rest of the pipeline returns.</returns>
    internal static ValueTask<object?> RefuseUnacceptableUpgradeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var httpContext = context.HttpContext;

        if (httpContext.GetEndpoint()?.Metadata.GetMetadata<SyncChannelEndpoint>() is null)
        {
            return next(context);
        }

        var refusal = RefusalOf(httpContext);

        if (refusal is null)
        {
            return next(context);
        }

        SyncLog.UpgradeRefused(httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SyncEndpoints).FullName!), refusal.Value.Type);

        return ValueTask.FromResult<object?>(Results.Problem(statusCode: refusal.Value.Status, type: refusal.Value.Type, title: refusal.Value.Title));
    }

    private static (int Status, string Type, string Title)? RefusalOf(HttpContext httpContext)
    {
        var configured = httpContext.RequestServices.GetRequiredService<IConfiguration>()[CrossOriginPolicy.OriginConfigurationKey];
        var origin = httpContext.Request.Headers.Origin.ToString();

        if (!httpContext.WebSockets.IsWebSocketRequest)
        {
            return (StatusCodes.Status400BadRequest, ProblemTypes.SyncUpgradeRequired, "The channel is a WebSocket.");
        }

        // Normalised as the CORS policy normalises it, so one configured value admits the same browser on both doors.
        if (string.IsNullOrWhiteSpace(configured)
            || !string.Equals(origin, configured.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            return (StatusCodes.Status403Forbidden, ProblemTypes.SyncOriginRefused, "The channel is opened only from the client.");
        }

        return httpContext.WebSockets.WebSocketRequestedProtocols.Contains(SyncProtocol.Current, StringComparer.Ordinal)
            ? null
            : (StatusCodes.Status400BadRequest, ProblemTypes.SyncProtocolUnsupported, "The channel speaks another protocol version.");
    }
}

/// <summary>
/// Marks the sync upgrade, so the group's early step can find it without naming its route.
/// </summary>
internal sealed class SyncChannelEndpoint
{
    private SyncChannelEndpoint()
    {
    }

    internal static SyncChannelEndpoint Instance { get; } = new();
}

/// <summary>
/// Accepts the socket and runs the connection, once the pipeline has committed the upgrade's unit of work.
/// </summary>
/// <param name="lease">The lease issued from the resolved context.</param>
internal sealed class SyncSessionResult(SyncLease lease) : IResult
{
    /// <inheritdoc />
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        // Split for S4457.
        return RunAsync(httpContext);
    }

    private async Task RunAsync(HttpContext httpContext)
    {
        var services = httpContext.RequestServices;
        var registry = services.GetRequiredService<SyncLeaseRegistry>();
        var dispatcher = services.GetRequiredService<SyncFrameDispatcher>();
        var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SyncOptions>>().Value;
        var logger = services.GetRequiredService<ILogger<SyncSessionResult>>();
        var clock = services.GetRequiredService<TimeProvider>();

        using var socket = await httpContext.WebSockets
            .AcceptWebSocketAsync(new WebSocketAcceptContext { SubProtocol = SyncProtocol.Current })
            .ConfigureAwait(false);

        var connection = new SyncConnection(socket, lease, options, logger);

        registry.Add(connection);
        SyncLog.ConnectionOpened(logger, lease.SpaceId);

        using var sessionExpiry = SyncSessionExpiry.Arm(lease, clock, () => connection.End(SyncEnds.SessionEnded));

        try
        {
            // A sign-out or Membership change that committed after the pipeline resolved the upgrade, but before the
            // registry held this connection, pushed to nobody: one read closes that gap before the welcome is sent.
            if (!connection.Lease.HasEnded)
            {
                await registry.ConfirmAsync(connection).ConfigureAwait(false);
            }

            await connection.RunAsync(dispatcher, clock).ConfigureAwait(false);
        }
        finally
        {
            registry.Remove(connection);
        }
    }
}
