using System.Globalization;

namespace Yello.Contracts;

/// <summary>
/// The API's versions: the one place a version number becomes a path prefix or a sync subprotocol. Every route constant
/// and the subprotocol derive from an entry here.
/// </summary>
/// <remarks>
/// <para>
/// <b>A version leaves only through deprecation.</b> An entry moves from <see cref="ApiVersionState.Current"/> to
/// <see cref="ApiVersionState.Deprecated"/> with its announcement and sunset dates, at least
/// <see cref="MinimumNoticeDays"/> apart, and then to <see cref="ApiVersionState.Withdrawn"/> on or after its sunset. A
/// withdrawn entry stays in the list, so a published version can never vanish without a record of when it went.
/// </para>
/// <para>
/// <b>An unserved version is not a new answer.</b> Its paths match no route and get the unmatched <c>/api</c> fallback's
/// <c>404 not-available</c>, the same bytes as any other path that names nothing.
/// </para>
/// </remarks>
public static class ApiVersions
{
    private const int ServedAtOnce = 2;

    private const int NoticeDays = 90;

    /// <summary>
    /// The most versions served at once.
    /// </summary>
    public static int MostServed => ServedAtOnce;

    /// <summary>
    /// The shortest notice, in days, between announcing a deprecation and the sunset.
    /// </summary>
    public static int MinimumNoticeDays => NoticeDays;

    /// <summary>
    /// Version 1.
    /// </summary>
    public static ApiVersion V1 { get; } = new(1, ApiVersionState.Current);

    /// <summary>
    /// Every version ever published, withdrawn ones included.
    /// </summary>
    public static IReadOnlyList<ApiVersion> All { get; } = [V1];

    /// <summary>
    /// The versions served now: current or deprecated.
    /// </summary>
    public static IReadOnlyList<ApiVersion> Served { get; } = [.. All.Where(version => version.Served)];

    /// <summary>
    /// The path prefix of a version.
    /// </summary>
    /// <param name="number">The version's number.</param>
    /// <returns><c>/api/v</c> and the number.</returns>
    public static string PrefixOf(int number) => "/api/v" + number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The sync subprotocol of a version: frames are versioned with the API, never on their own.
    /// </summary>
    /// <param name="number">The version's number.</param>
    /// <returns><c>yello.sync.v</c> and the number.</returns>
    public static string SubprotocolOf(int number) => "yello.sync.v" + number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Every problem with a catalogue: more than <see cref="MostServed"/> served, a deprecation without its dates or on
    /// short notice, a withdrawal never deprecated or before its sunset, a version declared twice, and a published version
    /// that left the catalogue with no withdrawn entry.
    /// </summary>
    /// <param name="catalogue">The catalogue.</param>
    /// <param name="published">Every version that was ever published.</param>
    /// <returns>One line per problem, naming the version; empty when the catalogue holds.</returns>
    public static IReadOnlyList<string> ProblemsIn(IReadOnlyList<ApiVersion> catalogue, IReadOnlyCollection<int> published)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(published);

        var problems = new List<string>();
        var served = catalogue.Where(version => version.Served).Select(version => $"v{version.Number}").ToList();

        if (served.Count > MostServed)
        {
            problems.Add($"{served.Count} versions are served ({string.Join(", ", served)}); at most {MostServed} may be.");
        }

        problems.AddRange(catalogue
            .GroupBy(version => version.Number)
            .Where(group => group.Count() > 1)
            .Select(group => $"v{group.Key} is declared {group.Count()} times."));

        problems.AddRange(catalogue.SelectMany(ProblemsWith));

        problems.AddRange(published
            .Where(number => !catalogue.Any(version => version.Number == number))
            .Select(number => $"v{number} was published and left the catalogue with no withdrawn entry."));

        return problems;
    }

    /// <summary>
    /// Every withdrawal whose sunset or withdrawal date has not come by <paramref name="now"/>. A withdrawn entry stops
    /// serving the moment it ships, whatever dates it states, so dates in the future would end the notice early.
    /// </summary>
    /// <param name="catalogue">The catalogue.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>One line per early withdrawal, naming the version; empty when none.</returns>
    public static IReadOnlyList<string> ProblemsOn(IReadOnlyList<ApiVersion> catalogue, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(catalogue);

        return
        [
            .. catalogue
                .Where(version => version.State == ApiVersionState.Withdrawn && (version.SunsetOn > now || version.WithdrawnOn > now))
                .Select(version => $"v{version.Number} is withdrawn, but its sunset or withdrawal date has not come by {IsoDate(now)}."),
        ];
    }

    private static IEnumerable<string> ProblemsWith(ApiVersion version)
    {
        if (version.State == ApiVersionState.Current)
        {
            yield break;
        }

        if (version is not { AnnouncedOn: { } announced, SunsetOn: { } sunset })
        {
            yield return version.State == ApiVersionState.Withdrawn
                ? $"v{version.Number} is withdrawn and was never deprecated with an announcement and a sunset date."
                : $"v{version.Number} is deprecated without its announcement and sunset dates.";

            yield break;
        }

        var notice = sunset - announced;

        if (notice < TimeSpan.FromDays(MinimumNoticeDays))
        {
            yield return $"v{version.Number} gives {notice.Days} days' notice; the minimum is {MinimumNoticeDays}.";
        }

        if (version.State != ApiVersionState.Withdrawn)
        {
            yield break;
        }

        if (version.WithdrawnOn is not { } withdrawn)
        {
            yield return $"v{version.Number} is withdrawn with no withdrawal date.";
        }
        else if (withdrawn < sunset)
        {
            yield return $"v{version.Number} was withdrawn on {IsoDate(withdrawn)}, before its sunset on {IsoDate(sunset)}.";
        }
        else
        {
            // Withdrawn on or after its sunset: the notice was kept.
        }
    }

    private static string IsoDate(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);
}

/// <summary>
/// One version of the API.
/// </summary>
/// <param name="Number">Its number: the <c>n</c> of <c>/api/vn</c>.</param>
/// <param name="State">Whether it is current, deprecated or withdrawn.</param>
/// <param name="AnnouncedOn">When its deprecation was announced, once it is deprecated: midnight UTC of the day.</param>
/// <param name="SunsetOn">The first instant it may be withdrawn, once it is deprecated: midnight UTC of the day.</param>
/// <param name="WithdrawnOn">When it was withdrawn, once it is.</param>
public sealed record ApiVersion(
    int Number,
    ApiVersionState State,
    DateTimeOffset? AnnouncedOn = null,
    DateTimeOffset? SunsetOn = null,
    DateTimeOffset? WithdrawnOn = null)
{
    /// <summary>
    /// The path prefix every route of the version starts with.
    /// </summary>
    public string Prefix => ApiVersions.PrefixOf(Number);

    /// <summary>
    /// The sync subprotocol of the version.
    /// </summary>
    public string Subprotocol => ApiVersions.SubprotocolOf(Number);

    /// <summary>
    /// Whether its routes answer: current or deprecated.
    /// </summary>
    public bool Served => State != ApiVersionState.Withdrawn;
}

/// <summary>
/// A version's place in its life.
/// </summary>
public enum ApiVersionState
{
    /// <summary>
    /// Served, with no withdrawal announced.
    /// </summary>
    Current,

    /// <summary>
    /// Served unchanged until its sunset, every answer announcing the deprecation.
    /// </summary>
    Deprecated,

    /// <summary>
    /// No longer served: its paths get the unmatched <c>404 not-available</c>.
    /// </summary>
    Withdrawn,
}
