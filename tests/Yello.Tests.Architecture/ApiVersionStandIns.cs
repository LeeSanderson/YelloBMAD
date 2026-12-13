using Microsoft.AspNetCore.Builder;

namespace Yello.Tests.Architecture;

/// <summary>
/// What the version tests call in production code that does not exist yet. Each member throws until it is replaced by
/// the product's own.
/// </summary>
internal static class ApiVersionStandIns
{
    /// <summary>
    /// The full name of the catalogue type, the one place a version literal may appear.
    /// </summary>
    public const string CatalogueTypeName = "Yello.Contracts.ApiVersions";

    /// <summary>
    /// The shortest notice, in days, between announcing a deprecation and the sunset.
    /// </summary>
    public static int MinimumNoticeDays => 90;

    /// <summary>
    /// The shortest notice between announcing a deprecation and the sunset.
    /// </summary>
    public static TimeSpan MinimumNotice => TimeSpan.FromDays(MinimumNoticeDays);

    /// <summary>
    /// The production catalogue.
    /// </summary>
    public static IReadOnlyList<VersionDeclaration> Catalogue =>
        throw new NotSupportedException("Stand-in: read Yello.Contracts.ApiVersions.");

    /// <summary>
    /// The problems with a catalogue, given the versions that were ever published (each has a committed snapshot). Empty
    /// when the catalogue is well formed.
    /// </summary>
    /// <param name="catalogue">The catalogue.</param>
    /// <param name="published">Every version with a committed snapshot.</param>
    /// <returns>One line per problem, naming the version.</returns>
    public static IReadOnlyList<string> ProblemsIn(IReadOnlyList<VersionDeclaration> catalogue, IReadOnlyCollection<int> published) =>
        throw new NotSupportedException($"Stand-in: no version check for {catalogue.Count} entries and {published.Count} published versions yet.");

    /// <summary>
    /// Adds the deprecation headers to every response under a deprecated version of <paramref name="catalogue"/>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <param name="catalogue">The catalogue the middleware reads.</param>
    public static void UseDeprecationHeaders(WebApplication app, IReadOnlyList<VersionDeclaration> catalogue) =>
        throw new NotSupportedException($"Stand-in: no deprecation middleware for {app.Environment.ApplicationName} and {catalogue.Count} entries yet.");
}

/// <summary>
/// A served version's state.
/// </summary>
internal enum VersionState
{
    Current,
    Deprecated,
    Withdrawn,
}

/// <summary>
/// One entry of the version catalogue, as the tests build synthetic catalogues from it.
/// </summary>
/// <param name="Number">The version's number.</param>
/// <param name="State">Its state.</param>
/// <param name="AnnouncedOn">The day its deprecation was announced, when it was.</param>
/// <param name="SunsetOn">The day it stops being served, when it is deprecated.</param>
/// <param name="WithdrawnOn">The day it was withdrawn, when it was.</param>
/// <remarks>
/// A stand-in for the catalogue entry in <c>Yello.Contracts</c>. Replace it with the product type, or map the product type
/// onto it, and keep the cases.
/// </remarks>
internal sealed record VersionDeclaration(
    int Number,
    VersionState State,
    DateOnly? AnnouncedOn = null,
    DateOnly? SunsetOn = null,
    DateOnly? WithdrawnOn = null)
{
    /// <summary>
    /// The path prefix, derived from the number.
    /// </summary>
    public string Prefix => $"/api/v{Number}";

    /// <summary>
    /// The sync subprotocol, derived from the number.
    /// </summary>
    public string Subprotocol => $"yello.sync.v{Number}";

    /// <summary>
    /// Whether the version is still served: current or deprecated.
    /// </summary>
    public bool Served => State != VersionState.Withdrawn;
}
