using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Yello.Host.Sessions;

namespace Yello.Tests.Slices.Deployment;

/// <summary>
/// Stand-ins for the product members the per-Token rate limit adds, so the red-phase scaffolds compile before the
/// product has them. Every member throws until the dev phase points it at the product, or replaces the call site with
/// the product call and deletes the stand-in.
/// </summary>
/// <remarks>
/// <para>
/// <b>The names are proposals</b>: <c>ApiTokenPrincipal.TokenIdOf</c>, <c>TokenRateLimit</c> (<c>PartitionOf</c>,
/// <c>ReadPermitsSetting</c>, <c>DefaultPermitsPerWindow</c>, <c>Window</c>) and a throttle for the refusal line. A
/// different product name is a local correction here.
/// </para>
/// <para>
/// <b>The values are the proposed defaults</b>: 120 requests per one-minute fixed window per Token, read from
/// <c>RateLimiting:TokenPermitsPerWindow</c>, and one refusal line per partition per window.
/// </para>
/// </remarks>
internal static class TokenRateLimitStandIns
{
    /// <summary>
    /// Where the per-Token permits are configured.
    /// </summary>
    internal const string ConfigurationKey = "RateLimiting:TokenPermitsPerWindow";

    /// <summary>
    /// The same key as an environment variable, the spelling a started Host reads.
    /// </summary>
    internal const string EnvironmentSetting = "RateLimiting__TokenPermitsPerWindow";

    /// <summary>
    /// The credential limit's setting, as an environment variable.
    /// </summary>
    internal const string CredentialEnvironmentSetting = "RateLimiting__PermitsPerWindow";

    /// <summary>
    /// The proposed default permits per window.
    /// </summary>
    internal const int RecommendedPermits = 120;

    /// <summary>
    /// The name the refusal line gives the per-Token limit.
    /// </summary>
    internal const string TokenLimitName = "api-token";

    /// <summary>
    /// The name the refusal line gives the credential limit.
    /// </summary>
    internal const string CredentialLimitName = "credential-hashing";

    /// <summary>
    /// The marker the AR-39 log alert counts.
    /// </summary>
    internal const string RefusedMarker = "RateLimitRefused";

    /// <summary>
    /// The proposed window, fixed at one minute.
    /// </summary>
    internal static TimeSpan RecommendedWindow { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Replace with <c>ApiTokenPrincipal.TokenIdOf(principal)</c>.
    /// </summary>
    /// <param name="principal">The request's principal.</param>
    /// <returns>The Token's id, or <c>null</c> when the principal is not an authenticated Token carrying one.</returns>
    internal static Guid? TokenIdOf(ClaimsPrincipal? principal) => throw Pending("ApiTokenPrincipal.TokenIdOf", principal);

    /// <summary>
    /// Replace with the product's partition function (<c>TokenRateLimit.PartitionOf(context)</c>).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The partition key - the Token id - or <c>null</c> for "no limiter".</returns>
    internal static string? PartitionOf(HttpContext context) => throw Pending("TokenRateLimit.PartitionOf", context);

    /// <summary>
    /// Replace with <c>TokenRateLimit.ReadPermitsSetting(configured)</c>, ideally the helper the credential limit shares.
    /// </summary>
    /// <param name="configured">The configured value.</param>
    /// <returns>The permits to use, and the problem with the configured value when there is one.</returns>
    internal static PermitsSetting ReadPermitsSetting(string? configured) => throw Pending("TokenRateLimit.ReadPermitsSetting", configured);

    /// <summary>
    /// Replace with <c>TokenRateLimit.DefaultPermitsPerWindow</c>.
    /// </summary>
    /// <returns>The default.</returns>
    internal static int DefaultPermitsPerWindow() => throw Pending("TokenRateLimit.DefaultPermitsPerWindow", argument: null);

    /// <summary>
    /// Replace with <c>TokenRateLimit.Window</c>.
    /// </summary>
    /// <returns>The window.</returns>
    internal static TimeSpan Window() => throw Pending("TokenRateLimit.Window", argument: null);

    /// <summary>
    /// Replace with the product's refusal-line throttle, built on the given clock and window.
    /// </summary>
    /// <param name="time">The clock the throttle reads the current instant from.</param>
    /// <param name="window">The window a partition is logged once in.</param>
    /// <returns>The throttle.</returns>
    internal static IRefusalLogThrottle Throttle(TimeProvider time, TimeSpan window) => throw Pending("the refusal-line throttle", (time, window));

    private static NotSupportedException Pending(string member, object? argument) =>
        new($"red: {member} does not exist yet. Called with {argument?.GetType().Name ?? "nothing"}.");
}

/// <summary>
/// The shape the scaffolds expect of the refusal-line throttle. Replace with the product's type.
/// </summary>
internal interface IRefusalLogThrottle
{
    /// <summary>
    /// Gets how many partition-windows the throttle currently remembers.
    /// </summary>
    int Tracked { get; }

    /// <summary>
    /// Whether a refusal in this partition of this limit is the first in its window, and so is logged.
    /// </summary>
    /// <param name="limit">The limit's name.</param>
    /// <param name="partition">The partition, which never reaches the log.</param>
    /// <returns><c>true</c> for the first refusal of the partition in the current window.</returns>
    bool ShouldLog(string limit, string partition);
}

/// <summary>
/// A clock the test moves by hand, so a window can end without waiting for it.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>
    /// Moves the clock forward.
    /// </summary>
    /// <param name="by">How far.</param>
    public void Advance(TimeSpan by) => _now += by;
}
