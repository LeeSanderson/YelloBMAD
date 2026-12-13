using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Yello.Host.Sessions;

namespace Yello.Host.ApiTokens;

/// <summary>
/// The rate limit on every request an API Token authenticated: a fixed window per Token, counted before anything about
/// the Space is read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Partitioned by the Token's id claim</b>, which the authentication handler wrote from the Token's row. Never the
/// bearer value, which reaches no limiter key and no log. A request no Token authenticated - a Session, an anonymous
/// request, a bearer that matched nothing - meets no limiter here.
/// </para>
/// <para>
/// <b>Chained into the one global limiter</b>, beside the credential concurrency limit, so a route added later is counted
/// because a Token reached it, with nothing to declare. The limit is in memory, so it is exact on one replica and
/// multiplied by the replica count if the Host is ever scaled out.
/// </para>
/// </remarks>
internal static class TokenRateLimit
{
    /// <summary>
    /// The name the refusal line gives this limit.
    /// </summary>
    internal const string LimitName = "api-token";

    /// <summary>
    /// Where the permits per Token per window are configured - <c>RateLimiting__TokenPermitsPerWindow</c> as an
    /// environment variable.
    /// </summary>
    internal const string PermitsPerWindowConfigurationKey = "RateLimiting:TokenPermitsPerWindow";

    /// <summary>
    /// Two requests a second sustained: generous for a script, and a ceiling on what one Token can make the single
    /// replica do. A starting point chosen without traffic evidence; configuration changes it without a release.
    /// </summary>
    internal const int DefaultPermitsPerWindow = 120;

    /// <summary>
    /// The window the permits are counted over, which also bounds <c>Retry-After</c>.
    /// </summary>
    internal static TimeSpan Window { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Reads the configured permits per window, by the credential limit's rules.
    /// </summary>
    /// <param name="configured">The configured value, or <c>null</c>/blank when none is set.</param>
    /// <returns>The permits to use, and the problem with the configured value when there is one.</returns>
    internal static PermitsSetting ReadPermitsSetting(string? configured) => PermitsSetting.Read(configured, DefaultPermitsPerWindow);

    /// <summary>
    /// The partition a request is counted in.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The Token's id, or <c>null</c> when no Token authenticated the request.</returns>
    internal static string? PartitionOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return ApiTokenPrincipal.TokenIdOf(context.User)?.ToString("D", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Adds the per-Token limit to the global limiter already configured, which keeps working as the chain's first member.
    /// </summary>
    /// <param name="options">The rate limiter's options.</param>
    /// <param name="permitsPerWindow">The permits per Token per window.</param>
    internal static void Chain(RateLimiterOptions options, int permitsPerWindow)
    {
        ArgumentNullException.ThrowIfNull(options);

        var perToken = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            PartitionOf(context) is { } tokenId
                ? RateLimitPartition.GetFixedWindowLimiter(tokenId, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitsPerWindow,
                    Window = Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                })
                : RateLimitPartition.GetNoLimiter(string.Empty));

        options.GlobalLimiter = options.GlobalLimiter is { } existing
            ? PartitionedRateLimiter.CreateChained(existing, perToken)
            : perToken;
    }
}
