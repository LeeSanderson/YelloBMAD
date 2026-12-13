using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// A named version answers with its own shape whatever other versions exist, and a deprecated version keeps answering the
/// same status and body, adding only the three announcement headers. Proved on a minimal in-process application on a
/// loopback port, never by a production switch that maps a second version or deprecates one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not the real Host.</b> No product <c>v2</c> exists and no version is deprecated, so the only way to put either on
/// the wire is to build it here. The real Host's <c>v1</c> answers carry no announcement; the Slices cache-control
/// neighbour holds that over the wire.
/// </para>
/// <para>
/// <b>The upper-case path is asked too</b>, because routing matches literal segments in any letter case: a <c>/api/V1</c>
/// request reaches the <c>v1</c> endpoint and must be announced as <c>v1</c> is.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
[Trait("Requirement", "FR-37")]
[Trait("Requirement", "AD-19")]
public sealed class ApiVersionWireTests
{
    private const string ProbeSuffix = "/spaces/{spaceId:guid}/probe";

    private static readonly DateOnly AnnouncedOn = new(2027, 1, 4);

    private static readonly Guid SpaceId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// The <c>v1</c> route's status, content type and body bytes are identical with and without a synthetic <c>v2</c> of the
    /// same route mapped beside it with another shape.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC3 - no prefix derivation in the catalogue yet; the probe maps through the stand-in prefix")]
    [Trait("Requirement", "C-3")]
    public async Task A_v1_route_answers_the_same_bytes_with_a_second_version_mapped_beside_it()
    {
        var v1 = new VersionDeclaration(1, VersionState.Current);
        var v2 = new VersionDeclaration(2, VersionState.Current);

        var alone = await AnswerAsync([v1], catalogue: null, ProbePath(v1));
        var beside = await AnswerAsync([v1, v2], catalogue: null, ProbePath(v1));
        var second = await AnswerAsync([v1, v2], catalogue: null, ProbePath(v2));

        // Anchor: the second version is really mapped and really answers another shape.
        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.NotEqual(alone.Body, second.Body);

        Assert.Equal(HttpStatusCode.OK, alone.Status);
        Assert.Equal(alone.Status, beside.Status);
        Assert.Equal(alone.ContentType, beside.ContentType);
        Assert.Equal(alone.Body, beside.Body);
    }

    /// <summary>
    /// A version deprecated in the catalogue answers the same status, content type and body it answered while current,
    /// plus <c>Deprecation: @&lt;unix seconds&gt;</c>, <c>Sunset: &lt;HTTP-date&gt;</c> and a <c>Link</c> with
    /// <c>rel="deprecation"</c> - on the lower-case and the upper-case path alike.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC7 - no deprecation middleware yet; UseDeprecationHeaders is a stand-in")]
    [Trait("Requirement", "C-4")]
    public async Task A_deprecated_version_answers_the_same_status_and_body_plus_the_three_headers()
    {
        var current = new VersionDeclaration(1, VersionState.Current);
        var sunsetOn = AnnouncedOn.AddDays(ApiVersionStandIns.MinimumNoticeDays);
        var deprecated = new VersionDeclaration(1, VersionState.Deprecated, AnnouncedOn, sunsetOn);

        var before = await AnswerAsync([current], [current], ProbePath(current));

        foreach (var path in new[] { ProbePath(current), ProbePath(current).Replace("/api/v1/", "/api/V1/", StringComparison.Ordinal) })
        {
            var after = await AnswerAsync([current], [deprecated], path);

            Assert.Equal(before.Status, after.Status);
            Assert.Equal(before.ContentType, after.ContentType);
            Assert.Equal(before.Body, after.Body);

            Assert.Equal("@" + Midnight(AnnouncedOn).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), after.Header("Deprecation"));
            Assert.Equal(Midnight(sunsetOn).ToString("r", CultureInfo.InvariantCulture), after.Header("Sunset"));
            Assert.Contains("rel=\"deprecation\"", after.Header("Link") ?? string.Empty, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A current version answers with none of the three announcement headers.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC7 - no deprecation middleware yet; UseDeprecationHeaders is a stand-in")]
    [Trait("Requirement", "C-4")]
    public async Task A_current_version_answers_with_none_of_the_announcement_headers()
    {
        var current = new VersionDeclaration(1, VersionState.Current);

        var answer = await AnswerAsync([current], [current], ProbePath(current));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Null(answer.Header("Deprecation"));
        Assert.Null(answer.Header("Sunset"));
        Assert.DoesNotContain("rel=\"deprecation\"", answer.Header("Link") ?? string.Empty, StringComparison.Ordinal);
    }

    private static string ProbePath(VersionDeclaration version) =>
        version.Prefix + ProbeSuffix.Replace("{spaceId:guid}", SpaceId.ToString("D"), StringComparison.Ordinal);

    private static DateTimeOffset Midnight(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>
    /// Maps the probe under each version, adds the deprecation headers when a catalogue is given, starts the application on a
    /// loopback port, asks <paramref name="path"/> once and stops it.
    /// </summary>
    private static async Task<Answer> AnswerAsync(IReadOnlyList<VersionDeclaration> mapped, IReadOnlyList<VersionDeclaration>? catalogue, string path)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateSlimBuilder();

        builder.WebHost.UseUrls("http://127.0.0.1:0");

        await using var app = builder.Build();

        if (catalogue is not null)
        {
            ApiVersionStandIns.UseDeprecationHeaders(app, catalogue);
        }

        foreach (var version in mapped)
        {
            var number = version.Number;

            // Each version answers its own shape: v2 adds a member v1 never had.
            app.MapGet(version.Prefix + ProbeSuffix, (Guid spaceId) => number == 1
                ? Results.Json(new { id = spaceId, name = "probe" })
                : Results.Json(new { id = spaceId, name = "probe", archived = false }));
        }

        await app.StartAsync(cancellation);

        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
            using var response = await client.GetAsync(new Uri(path, UriKind.Relative), cancellation);

            var headers = response.Headers.Concat(response.Content.Headers)
                .ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);

            return new Answer(
                response.StatusCode,
                response.Content.Headers.ContentType?.ToString(),
                await response.Content.ReadAsByteArrayAsync(cancellation),
                headers);
        }
        finally
        {
            await app.StopAsync(cancellation);
        }
    }

    /// <summary>
    /// One answer: status, content type, body bytes and every header.
    /// </summary>
    private sealed record Answer(HttpStatusCode Status, string? ContentType, byte[] Body, IReadOnlyDictionary<string, string> Headers)
    {
        public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
    }
}
