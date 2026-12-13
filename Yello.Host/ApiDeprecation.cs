using System.Globalization;
using Yello.Contracts;

namespace Yello.Host;

/// <summary>
/// Every answer under a deprecated API version announces it: <c>Deprecation</c> (RFC 9745), <c>Sunset</c> (RFC 8594) and a
/// <c>Link</c> to the deprecation policy. Set once in the pipeline, as <see cref="ApiNoStore"/> sets <c>Cache-Control</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Headers only.</b> A deprecated version answers the same status and body it answered while current, so a script keeps
/// working until the sunset; nothing else in the pipeline or any handler reads a version's state.
/// </para>
/// <para>
/// <b>Matched on the path, in any letter case</b>, because routing matches the literal <c>v1</c> segment in any case and a
/// <c>/api/V1/...</c> request reaches the same endpoint.
/// </para>
/// <para>
/// <b>The catalogue is the input</b>, so a test drives the middleware with a synthetic deprecated catalogue; there is no
/// configuration switch that deprecates a version.
/// </para>
/// </remarks>
public static class ApiDeprecation
{
    /// <summary>
    /// The deprecation policy a <c>Link</c> header points at: the operations record's section. The deployment serves no
    /// documentation of its own.
    /// </summary>
    public static string PolicyLink => "https://github.com/LeeSanderson/YelloBMAD/blob/main/docs/operations.md#12-api-versions-and-deprecation";

    private static readonly PathString Api = new("/api");

    /// <summary>
    /// Adds the announcement headers to every answer under a deprecated version of <paramref name="catalogue"/>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <param name="catalogue">The versions, with their states.</param>
    /// <returns>The application, for chaining.</returns>
    public static IApplicationBuilder UseDeprecationHeaders(this IApplicationBuilder app, IReadOnlyList<ApiVersion> catalogue)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(catalogue);

        var announced = catalogue
            .Where(version => version is { State: ApiVersionState.Deprecated, AnnouncedOn: not null, SunsetOn: not null })
            .ToDictionary(version => new PathString(version.Prefix), Announcement);

        if (announced.Count == 0)
        {
            return app;
        }

        return app.Use((context, next) =>
        {
            var headers = HeadersFor(context.Request.Path, announced);

            if (headers is not null)
            {
                var response = context.Response;

                response.OnStarting(() =>
                {
                    response.Headers[ApiHeaders.Deprecation] = headers.Deprecation;
                    response.Headers[ApiHeaders.Sunset] = headers.Sunset;
                    response.Headers.Append(ApiHeaders.Link, headers.Link);

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
    }

    private static Headers? HeadersFor(PathString path, Dictionary<PathString, Headers> announced)
    {
        if (!path.StartsWithSegments(Api, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (var (prefix, headers) in announced)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return headers;
            }
        }

        return null;
    }

    private static Headers Announcement(ApiVersion version)
    {
        var announcedOn = version.AnnouncedOn!.Value;
        var sunsetOn = version.SunsetOn!.Value.ToUniversalTime();

        return new Headers(
            "@" + announcedOn.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            sunsetOn.ToString("r", CultureInfo.InvariantCulture),
            $"<{PolicyLink}>; rel=\"deprecation\"");
    }

    private sealed record Headers(string Deprecation, string Sunset, string Link);
}
