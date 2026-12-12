using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The three combinations the product uses that the 18 gated pairs do not name: the revoked edge on the page and card
/// grounds, and the focus ring on the page ground, each held to the structural 3:1 in both palettes.
/// </summary>
/// <remarks>
/// A separately named case, so the 18-pair gate and its count stay exactly as the design requirement states them. Folding
/// these into that table amends the requirement, which is not a developer's call.
/// </remarks>
public sealed partial class ColorTokenContrastTests
{
    private static readonly (string Foreground, string Background)[] UsedStructuralPairs =
    [
        ("revoked-edge", "surface-page"),
        ("revoked-edge", "surface-card"),
        ("focus-ring", "surface-page"),
    ];

    /// <summary>
    /// The revoked edge on <c>surface-page</c> and <c>surface-card</c>, and the focus ring on <c>surface-page</c>, each reach
    /// 3:1 in both palettes, computed from the tokens: six ratios.
    /// </summary>
    /// <remarks>Green today (7.03/5.81, 5.90/6.29, 8.55/4.27): a standing gate on the read-only editor's border and focus.</remarks>
    [Fact]
    [Trait("Requirement", "UX-DR10")]
    [Trait("Requirement", "UX-DR4")]
    public void The_used_structural_pairs_outside_the_eighteen_reach_three_to_one_in_both_palettes()
    {
        var (problems, computed) = UsedPairProblems(DarkPalette, LightPalette);

        Assert.Equal(UsedStructuralPairs.Length * 2, computed);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// The case's own oracle: with <c>revoked-edge</c> planted at the page ground's own value in the dark palette, the same
    /// check reports exactly the planted edge's two pairs in that palette, so a palette change that hides the edge cannot pass it.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR10")]
    public void The_used_pair_check_reports_a_planted_revoked_edge_that_vanishes_on_the_page()
    {
        var planted = new Dictionary<string, string>(DarkPalette, StringComparer.Ordinal)
        {
            ["revoked-edge"] = DarkPalette["surface-page"],
        };

        var (problems, _) = UsedPairProblems(planted, LightPalette);

        // The page and card grounds sit about 1.1:1 apart, so an edge that vanishes on one vanishes on both.
        Assert.Equal(2, problems.Count);
        Assert.All(problems, problem => Assert.StartsWith("dark: 'revoked-edge'", problem, StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Contains("'surface-page'", StringComparison.Ordinal));
    }

    private static (List<string> Problems, int Computed) UsedPairProblems(IReadOnlyDictionary<string, string> dark, IReadOnlyDictionary<string, string> light)
    {
        var problems = new List<string>();
        var computed = 0;

        foreach (var (theme, palette) in new[] { ("dark", dark), ("light", light) })
        {
            foreach (var (foreground, background) in UsedStructuralPairs)
            {
                if (!palette.TryGetValue(foreground, out var foregroundHex) || !palette.TryGetValue(background, out var backgroundHex))
                {
                    problems.Add($"{theme}: '{foreground}' or '{background}' does not resolve to a hex colour.");
                    continue;
                }

                computed++;

                var ratio = WcagContrast.Ratio(foregroundHex, backgroundHex);

                if (ratio < NonTextThreshold)
                {
                    problems.Add($"{theme}: '{foreground}' ({foregroundHex}) on '{background}' ({backgroundHex}) is {WcagContrast.Format(ratio)}:1, below 3:1.");
                }
            }
        }

        return (problems, computed);
    }
}
