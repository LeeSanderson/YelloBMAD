using Yello.Application.Memberships;
using Yello.Application.Tasks;

namespace Yello.Host.Sync;

/// <summary>
/// Registers the sync channel.
/// </summary>
internal static class SyncServices
{
    /// <summary>
    /// The registry and dispatcher (one per process), the <c>MembershipChanged</c>, Task deletion and Task change subscribers,
    /// the Account-wide end and the settings.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the settings are read from.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSync(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SyncOptions>(configuration.GetSection(SyncOptions.SectionName));
        services.AddSingleton<SyncLeaseRegistry>();
        services.AddSingleton<SyncFrameDispatcher>();
        services.AddSingleton<ISyncSessions, SyncSessions>();
        services.AddScoped<IMembershipChangeSubscriber, SyncLeaseInvalidation>();
        services.AddScoped<ITaskDeletionSubscriber, SyncTaskEnd>();
        services.AddScoped<ITaskChangeSubscriber, SyncTasksChanged>();

        return services;
    }

    /// <summary>
    /// Accepts WebSocket upgrades, and ends every connection <c>restarting</c> when the process begins to stop.
    /// </summary>
    /// <param name="app">The application.</param>
    internal static void UseSync(this WebApplication app)
    {
        // The application heartbeat keeps a live connection alive, so the protocol's own pings are off.
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.Zero });

        var registry = app.Services.GetRequiredService<SyncLeaseRegistry>();

        app.Lifetime.ApplicationStopping.Register(registry.EndAll);
    }
}
