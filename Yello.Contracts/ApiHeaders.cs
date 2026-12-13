namespace Yello.Contracts;

/// <summary>
/// The HTTP headers the API reads and the headers it promises in its answers, by name.
/// </summary>
/// <remarks>
/// <b>The two lists are the contract</b>: the <c>v1</c> snapshot is generated from them, so a header dropped from either
/// is a breaking change the build reports. A header named elsewhere in this assembly (<see cref="Idempotency.HeaderName"/>,
/// <c>RoleHeader.HeaderName</c>) is listed here by reference, never retyped.
/// </remarks>
public static class ApiHeaders
{
    /// <summary>
    /// Gets the bearer credential a script sends.
    /// </summary>
    public static string Authorization => "Authorization";

    /// <summary>
    /// Gets the seconds a rate-limited client waits before it retries.
    /// </summary>
    public static string RetryAfter => "Retry-After";

    /// <summary>
    /// Gets where a created resource lives.
    /// </summary>
    public static string Location => "Location";

    /// <summary>
    /// Gets when the version a request used was deprecated.
    /// </summary>
    public static string Deprecation => "Deprecation";

    /// <summary>
    /// Gets when the version a request used stops being served.
    /// </summary>
    public static string Sunset => "Sunset";

    /// <summary>
    /// Gets the link to the deprecated version's policy.
    /// </summary>
    public static string Link => "Link";

    /// <summary>
    /// Gets the caching rule every API answer carries.
    /// </summary>
    public static string CacheControl => "Cache-Control";

    /// <summary>
    /// Gets the request headers the API reads.
    /// </summary>
    public static IReadOnlyList<string> Read { get; } = [Authorization, Idempotency.HeaderName];

    /// <summary>
    /// Gets the response headers the API promises.
    /// </summary>
    public static IReadOnlyList<string> Promised { get; } =
        [CacheControl, Deprecation, Link, Location, RetryAfter, Sunset, Spaces.RoleHeader.HeaderName];
}
