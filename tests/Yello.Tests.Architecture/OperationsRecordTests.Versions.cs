using System.Text.RegularExpressions;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The operations record announces the API's versions: a section that lists exactly the catalogue's versions with their
/// states, states the minimum notice, names the three headers, says a deprecated version serves unchanged until its sunset,
/// and that a withdrawn version's routes answer the unmatched <c>404 not-available</c>.
/// </summary>
public sealed partial class OperationsRecordTests
{
    private const string VersionsHeading = "API versions and deprecation";

    /// <summary>
    /// The record's versions section lists exactly the catalogue's versions, each with its state, and carries the
    /// deprecation policy a script's author reads before a sunset.
    /// </summary>
    [Fact(Skip = "red: AC7 - docs/operations.md has no 'API versions and deprecation' section and there is no catalogue")]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "C-4")]
    public void The_record_lists_exactly_the_catalogues_versions_and_the_deprecation_policy()
    {
        var section = VersionsSection(OperationsRecord());
        var catalogue = ApiVersionStandIns.Catalogue;

        Assert.Equal(
            catalogue.Select(version => version.Number).Order(),
            VersionNumber.Matches(section).Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order());

        foreach (var version in catalogue)
        {
            Assert.True(
                Array.Exists(section.Split('\n'), line => line.Contains($"v{version.Number}", StringComparison.Ordinal)
                    && line.Contains(version.State.ToString(), StringComparison.OrdinalIgnoreCase)),
                $"No line of the section states v{version.Number} as {version.State}.");
        }

        string[] policy =
        [
            $"{ApiVersionStandIns.MinimumNoticeDays} days",
            "Deprecation",
            "Sunset",
            "rel=\"deprecation\"",
            "until its sunset",
            "not-available",
        ];

        Assert.Equal([], policy.Where(phrase => !section.Contains(phrase, StringComparison.OrdinalIgnoreCase)));
    }

    private static string VersionsSection(string record)
    {
        var heading = Array.Find(record.Split('\n'), line => line.StartsWith("## ", StringComparison.Ordinal) && line.Contains(VersionsHeading, StringComparison.Ordinal));

        Assert.True(heading is not null, $"docs/operations.md has no '## ... {VersionsHeading}' section.");

        var start = record.IndexOf(heading, StringComparison.Ordinal);
        var end = record.IndexOf("\n## ", start + 1, StringComparison.Ordinal);

        return end < 0 ? record[start..] : record[start..end];
    }

    [GeneratedRegex(@"\bv(\d+)\b", RegexOptions.None, 1000)]
    private static partial Regex VersionNumber { get; }
}
