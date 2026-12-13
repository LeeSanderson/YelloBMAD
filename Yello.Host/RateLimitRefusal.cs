using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Yello.Contracts;
using Yello.Host.ApiTokens;
using Yello.Host.Sessions;

namespace Yello.Host;

/// <summary>
/// The one answer to a request any rate limit refused, and the operator's log line for it.
/// </summary>
/// <remarks>
/// <para>
/// <b>One answer for every limit</b>, because <c>OnRejected</c> is a single slot: <c>429</c>,
/// <c>application/problem+json</c>, the <see cref="ProblemTypes.RateLimited"/> type, the same title, and
/// <c>Retry-After</c> in whole seconds. Nothing names the Token, the Space, the address or what was submitted, and no
/// <c>AccessRefusal</c> is written - no Space boundary was reached.
/// </para>
/// <para>
/// <b>The line is throttled</b> to one per partition per window (<see cref="RefusalLogThrottle"/>), so a script looping
/// past its limit cannot fill the daily log cap and blind the alert that counts these lines.
/// </para>
/// </remarks>
internal static class RateLimitRefusal
{
    /// <summary>
    /// The window a partition's refusal line is written once in: the windows of both limits.
    /// </summary>
    internal static TimeSpan LogWindow { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Answers a refused request and writes its throttled log line.
    /// </summary>
    /// <param name="rejected">The refusal.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>A task.</returns>
    internal static async ValueTask RefuseAsync(OnRejectedContext rejected, CancellationToken cancellationToken)
    {
        var httpContext = rejected.HttpContext;

        var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after)
            ? after
            : TimeSpan.FromSeconds(1);

        LogOnce(httpContext);

        httpContext.Response.Headers[ApiHeaders.RetryAfter] =
            Math.Max(1L, Convert.ToInt64(Math.Ceiling(retryAfter.TotalSeconds))).ToString(CultureInfo.InvariantCulture);

        await Results.Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                type: ProblemTypes.RateLimited,
                title: "Too many requests.")
            .ExecuteAsync(httpContext)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Which limit refused, and the partition it counted in. A credential endpoint admits no Token, so a request with a
    /// Token partition was refused by the per-Token limit and any other by the credential limit.
    /// </summary>
    private static (string Limit, string Partition) RefusedBy(HttpContext httpContext) =>
        TokenRateLimit.PartitionOf(httpContext) is { } tokenId
            ? (TokenRateLimit.LimitName, tokenId)
            : (CredentialHashingRateLimit.PolicyName, CredentialHashingRateLimit.PartitionOf(httpContext));

    private static void LogOnce(HttpContext httpContext)
    {
        var services = httpContext.RequestServices;
        var (limit, partition) = RefusedBy(httpContext);

        if (!services.GetRequiredService<RefusalLogThrottle>().ShouldLog(limit, partition))
        {
            return;
        }

        RateLimitLog.Refused(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RateLimitRefusal).FullName!), limit);
    }
}
