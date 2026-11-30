using System.Text.RegularExpressions;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// A remote arrival is never animated (<c>DESIGN.md:519</c>): the description region and its editor declare no transition and
/// no animation, so another editor's text appears in place.
/// </summary>
/// <remarks>
/// The corpus is read once per run, so the detector is proved against a planted rule built in memory rather than a file
/// written and restored.
/// </remarks>
public sealed partial class DesignFoundationGateTests
{
    private static readonly Regex DescriptionRegionSelector = new(@"\.(description-editor|task-detail__description[\w-]*)(?![\w-])", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>
    /// No rule styling <c>.description-editor</c> or any <c>.task-detail__description*</c> class declares a transition or an
    /// animation other than <c>none</c>. Green today; a standing gate.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR6")]
    [Trait("Requirement", "AD-11")]
    [Trait("Priority", "P1")]
    public void Nothing_in_the_description_region_transitions_or_animates()
    {
        var declarations = CssCorpus.AllDeclarations().ToList();

        // Anchor: the editor and the region are styled, so "none declares motion" is about something.
        Assert.Contains(declarations, d => SelectsComponent(d.Rule.Selector, DescriptionEditorClass));
        Assert.Contains(declarations, d => d.Rule.Selector.Contains(".task-detail__description", StringComparison.Ordinal));

        AssertNoProblems(DescriptionMotionProblems(declarations), "The description region moves.", "Apply a remote arrival in place, without motion (DESIGN.md:519).");
    }

    /// <summary>
    /// The detector behind <see cref="Nothing_in_the_description_region_transitions_or_animates"/>, fired on a planted
    /// transition on the editor and a planted animation on the region's text, and silent on a <c>none</c>.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR6")]
    [Trait("Priority", "P1")]
    public void The_description_motion_scan_reports_a_planted_transition_and_animation()
    {
        var planted = PlantedDeclarations(
            (".description-editor", "transition", "background-color 120ms ease"),
            (".task-detail__description-text", "animation", "arrive 200ms"),
            (".task-detail__description", "transition", "none"));

        var problems = DescriptionMotionProblems(planted);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, problem => problem.Contains("transition: background-color", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Contains("animation: arrive", StringComparison.Ordinal));
    }

    private static List<string> DescriptionMotionProblems(IEnumerable<(CssCorpus.Sheet Sheet, CssCorpus.Rule Rule, CssCorpus.Declaration Declaration)> declarations) =>
    [
        .. declarations
            .Where(d => DescriptionRegionSelector.IsMatch(d.Rule.Selector))
            .Where(d => MotionProperties.Contains(d.Declaration.Property, StringComparer.OrdinalIgnoreCase) && !IsNoneValue(d.Declaration.Value))
            .Select(d => $"{Where(d.Sheet, d.Declaration)} is '{d.Declaration.Property}: {d.Declaration.Value}'."),
    ];

    private static List<(CssCorpus.Sheet Sheet, CssCorpus.Rule Rule, CssCorpus.Declaration Declaration)> PlantedDeclarations(params (string Selector, string Property, string Value)[] rules)
    {
        var parsed = rules
            .Select(rule => new CssCorpus.Rule(rule.Selector, string.Empty, 0, [new CssCorpus.Declaration(rule.Property, rule.Value, IsImportant: false, Offset: 0)]))
            .ToList();
        var sheet = new CssCorpus.Sheet(new FileInfo("planted.css"), "planted.css", string.Empty, string.Empty, parsed);

        return [.. parsed.Select(rule => (sheet, rule, rule.Declarations[0]))];
    }
}
