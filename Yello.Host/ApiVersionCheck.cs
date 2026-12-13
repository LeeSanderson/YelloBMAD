using Yello.Contracts;

namespace Yello.Host;

/// <summary>
/// The Host's refusal to start on a version catalogue that breaks a version rule: more than two served, a deprecation
/// without its dates or on short notice, or a withdrawal before its sunset, by its dates or by the clock.
/// </summary>
/// <remarks>
/// Whether a published version left the catalogue with no withdrawn entry needs the committed contract snapshots, which
/// only the repository holds; the Architecture suite checks that against them. Here every catalogue entry counts as
/// published, so that rule holds by construction.
/// </remarks>
internal static class ApiVersionCheck
{
    /// <summary>
    /// Throws when the catalogue breaks a version rule.
    /// </summary>
    /// <param name="catalogue">The catalogue.</param>
    /// <param name="now">The present instant.</param>
    /// <exception cref="InvalidOperationException">The catalogue breaks a rule.</exception>
    internal static void EnsureTheCatalogueHolds(IReadOnlyList<ApiVersion> catalogue, DateTimeOffset now)
    {
        List<string> problems =
        [
            .. ApiVersions.ProblemsIn(catalogue, [.. catalogue.Select(version => version.Number)]),
            .. ApiVersions.ProblemsOn(catalogue, now),
        ];

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "The API's versions break a version rule:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        }
    }
}
