using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Yello.Tests.Architecture;

/// <summary>
/// The surface-branch gate's plant: a type downstream of resolution that tells a Token from a Session, once per shape the
/// gate claims to catch. Never called by the product.
/// </summary>
internal static class PlantedSurfaceReader
{
    /// <summary>
    /// Reads the bearer through the header dictionary's own property.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether a bearer was sent.</returns>
    public static bool ReadsTheHeader(HttpRequest request) => request.Headers.Authorization.Count > 0;

    /// <summary>
    /// Reads the bearer by the header's name.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether a bearer was sent.</returns>
    public static bool ReadsTheHeaderByName(HttpRequest request) => request.Headers["Authorization"].Count > 0;

    /// <summary>
    /// Reads the bearer by the framework's header name, a field load rather than a literal.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether a bearer was sent.</returns>
    public static bool ReadsTheHeaderByTheFrameworksName(HttpRequest request) => request.Headers[HeaderNames.Authorization].Count > 0;

    /// <summary>
    /// Reads the raw cookie header through the header dictionary's own property.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether any cookie was sent.</returns>
    public static bool ReadsTheCookieHeader(HttpRequest request) => request.Headers.Cookie.Count > 0;

    /// <summary>
    /// Reads the raw cookie header by the framework's header name.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether any cookie was sent.</returns>
    public static bool ReadsTheCookieHeaderByTheFrameworksName(HttpRequest request) => request.Headers[HeaderNames.Cookie].Count > 0;

    /// <summary>
    /// Reads the Session cookie.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether any cookie was sent.</returns>
    public static bool ReadsTheCookie(HttpRequest request) => request.Cookies.Count > 0;

    /// <summary>
    /// Branches on the identity's authentication type.
    /// </summary>
    /// <param name="principal">The principal.</param>
    /// <returns>The authentication type.</returns>
    public static string? ReadsTheAuthenticationType(ClaimsPrincipal principal) => principal.Identity?.AuthenticationType;

    /// <summary>
    /// Authenticates the request a second time to learn its scheme.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The result.</returns>
    public static Task<AuthenticateResult> AuthenticatesAgainAsync(HttpContext context) => context.AuthenticateAsync();

    /// <summary>
    /// Names the Token scheme, as a branch on it would.
    /// </summary>
    /// <param name="scheme">A scheme name.</param>
    /// <returns>Whether it is the Token's.</returns>
    public static bool NamesTheTokenScheme(string scheme) => string.Equals(scheme, "Yello.ApiToken", StringComparison.Ordinal);

    /// <summary>
    /// Reads the request path and nothing of the credential: the scan's negative control.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The path's length.</returns>
    public static int ReadsNothing(HttpRequest request) => request.Path.Value?.Length ?? 0;
}
