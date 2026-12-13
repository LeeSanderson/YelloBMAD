using System.Diagnostics;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Yello.Contracts.Spaces;
using Yello.Domain.Memberships;
using Yello.Host;
using Yello.Host.Spaces;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The real Host's route table, read from the Host's own endpoint data source (story 1.9 Q4 (a)).
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing is hand-listed and nothing is added to the product.</b> The Host's entry point runs
/// in-process - <c>Program.cs</c> exactly as it ships, Production environment, an http loopback port -
/// and the host it builds is captured from the <c>Microsoft.Extensions.Hosting</c> diagnostic events,
/// the same hook <c>dotnet ef</c> uses to reach a minimal-API application's services. Once the
/// application has started, every endpoint <c>Program.cs</c> mapped is in its
/// <see cref="EndpointDataSource"/>; the routes are read and the application is stopped.
/// </para>
/// <para>
/// <b>Why not the <c>Yello.Contracts</c> constants (Q4 (b)).</b> A route mapped without a constant
/// would be invisible to a reflection scan, and that is the route the gap gate most needs to see.
/// </para>
/// </remarks>
internal static class HostRouteTable
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>
    /// Every endpoint's methods and raw route pattern.
    /// </summary>
    /// <returns>The route table.</returns>
    public static async Task<IReadOnlyList<(string Method, string Pattern)>> ReadAsync() =>
        [.. (await ReadEndpointsAsync()).Select(endpoint => (endpoint.Method, endpoint.Pattern))];

    /// <summary>
    /// Every endpoint's methods and raw route pattern, with the metadata the Token and the capability check read: the one
    /// capability it declares, and whether it carries the Session-only or the Account-scoped marker.
    /// </summary>
    /// <returns>The endpoints, one entry per method.</returns>
    public static async Task<IReadOnlyList<HostEndpoint>> ReadEndpointsAsync() =>
        [.. (await ReadRouteEndpointsAsync()).Select(read => read.Entry)];

    /// <summary>
    /// Every endpoint as <see cref="ReadEndpointsAsync"/> reads it, with the framework's own endpoint beside it, so a gate can
    /// run the Host's own predicates on the endpoint a request would be routed to.
    /// </summary>
    /// <returns>The endpoints, one entry per method.</returns>
    public static async Task<IReadOnlyList<(HostEndpoint Entry, RouteEndpoint Endpoint)>> ReadRouteEndpointsAsync()
    {
        await OneAtATime.WaitAsync();

        try
        {
            return await ReadCoreAsync();
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private static async Task<IReadOnlyList<(HostEndpoint Entry, RouteEndpoint Endpoint)>> ReadCoreAsync()
    {
        var built = new TaskCompletionSource<IHost>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var observer = new HostingObserver(built);
        using var subscription = DiagnosticListener.AllListeners.Subscribe(observer);

        var entryPoint = typeof(AssemblyMarker).Assembly.EntryPoint
            ?? throw new InvalidOperationException("Yello.Host has no entry point.");

        var resourceKey = HostProcess.ConnectionStringKey.Replace("__", ":", StringComparison.Ordinal);
        string[] arguments =
        [
            "--environment", "Production",
            "--urls", "http://127.0.0.1:0",
            $"--{resourceKey}", "Server=127.0.0.1,1;Database=unused;User ID=sa;Password=Not$Used1;TrustServerCertificate=true",

            // Story 4.1: the Host refuses to start with no email sender; nothing is sent from here.
            "--Email:DropFolder", MailDrop.Unread,
            "--Email:Sender", MailDrop.Sender,
        ];

        var run = Task.Factory.StartNew(
            () => entryPoint.Invoke(null, [arguments]),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        // Bounded: an entry point that neither builds a host nor returns must fail the gate, not hang it.
        var host = await Task.WhenAny(built.Task, run).WaitAsync(Window) == built.Task
            ? await built.Task
            : throw new InvalidOperationException("Yello.Host's entry point returned before it built a host.", run.Exception);

        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        List<(HostEndpoint Entry, RouteEndpoint Endpoint)> routes;

        try
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
            {
                if (await Task.WhenAny(started.Task, run).WaitAsync(Window) != started.Task)
                {
                    throw new InvalidOperationException("Yello.Host's entry point returned before the application started.", run.Exception);
                }
            }

            routes = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>()
                .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])
                    .Select(method => (HostEndpoint.Of(method, endpoint), endpoint)))
                .ToList();
        }
        finally
        {
            // Stopped whatever happened above, so a failed read never leaves a Host running in the
            // test process.
            lifetime.StopApplication();
        }

        await run.WaitAsync(Window);

        return routes;
    }

    /// <summary>
    /// Captures the host <c>Program.cs</c> builds, from the hosting diagnostic events.
    /// </summary>
    private sealed class HostingObserver(TaskCompletionSource<IHost> built)
        : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];

        public void OnNext(DiagnosticListener value)
        {
            if (string.Equals(value.Name, "Microsoft.Extensions.Hosting", StringComparison.Ordinal))
            {
                _subscriptions.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (string.Equals(value.Key, "HostBuilt", StringComparison.Ordinal) && value.Value is IHost host)
            {
                built.TrySetResult(host);
            }
        }

        public void OnCompleted()
        {
            // Nothing to do: the listeners outlive this read.
        }

        public void OnError(Exception error) => built.TrySetException(error);

        public void Dispose()
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
        }
    }
}

/// <summary>
/// One mapped endpoint and method, with the metadata a Token's admission and the capability check read.
/// </summary>
/// <param name="Method">The HTTP method, or <c>*</c> for any.</param>
/// <param name="Pattern">The raw route pattern.</param>
/// <param name="Capability">The one capability the endpoint declares, or <c>null</c> when it declares none.</param>
/// <param name="SessionOnly">Whether it carries the Session-only marker, which a Token never passes.</param>
/// <param name="AccountScoped">Whether it carries the Account-scoped marker.</param>
/// <param name="SpaceScoped">Whether the pattern carries the Space parameter, which is what makes the Host resolve a Space.</param>
internal sealed record HostEndpoint(string Method, string Pattern, Capability? Capability, bool SessionOnly, bool AccountScoped, bool SpaceScoped)
{
    // Both markers are internal to the Host, which this suite has no friend access to, so they are matched by name.
    private const string SessionOnlyMarker = "Yello.Host.ApiTokens.SessionOnlyEndpoint";

    private const string AccountScopedMarker = "Yello.Host.Spaces.AccountScopedEndpoint";

    /// <summary>
    /// Whether a Token authenticates on it: Space-scoped and not Session-only, the Host's own admission rule.
    /// </summary>
    public bool AdmitsTokens => SpaceScoped && !SessionOnly;

    /// <summary>
    /// Reads one method of a route endpoint.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The entry.</returns>
    public static HostEndpoint Of(string method, RouteEndpoint endpoint)
    {
        var declared = endpoint.Metadata.GetOrderedMetadata<RequiredCapability>();

        return new(
            method,
            endpoint.RoutePattern.RawText ?? string.Empty,
            declared.Count == 1 ? declared[0].Capability : null,
            endpoint.Metadata.Any(item => string.Equals(item.GetType().FullName, SessionOnlyMarker, StringComparison.Ordinal)),
            endpoint.Metadata.Any(item => string.Equals(item.GetType().FullName, AccountScopedMarker, StringComparison.Ordinal)),
            endpoint.RoutePattern.GetParameter(SpaceRoutes.SpaceIdParameter) is not null);
    }
}
