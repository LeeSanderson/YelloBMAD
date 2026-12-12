using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// <c>description-editor-readonly</c> as <c>DESIGN.md</c> specifies it: the page ground, muted text, a hairline border in
/// the revoked edge (never the danger colour), and no motion, so revocation lands at once.
/// </summary>
/// <remarks>
/// The variant is any rule selecting the editor in its read-only state: a <c>[readonly]</c> attribute selector, the
/// <c>:read-only</c> pseudo-class or a <c>description-editor-readonly</c> class. The base editor's own gates still apply to
/// it; this one adds what only the variant declares.
/// </remarks>
public sealed partial class DesignFoundationGateTests
{
    private static readonly string[] ReadonlyMarkers = ["[readonly]", ":read-only", "description-editor-readonly"];

    /// <summary>
    /// The read-only variant declares the page ground, the muted foreground and the revoked edge as its border colour.
    /// </summary>
    /// <param name="property">The property, or its prefix for the border.</param>
    /// <param name="token">The token its value names.</param>
    [Theory(Skip = "red: AC4 - no description-editor-readonly rule exists yet")]
    [InlineData("background", "var(--surface-page)")]
    [InlineData("color", "var(--text-muted)")]
    [InlineData("border", "var(--revoked-edge)")]
    [Trait("Requirement", "UX-DR10")]
    [Trait("Requirement", "FR-34")]
    public void The_read_only_description_editor_is_muted_on_the_page_ground_with_the_revoked_edge(string property, string token)
    {
        var declarations = ReadonlyEditorDeclarations();

        Assert.NotEmpty(declarations);
        Assert.Contains(
            declarations,
            d => d.Declaration.Property.StartsWith(property, StringComparison.OrdinalIgnoreCase)
                && d.Declaration.Value.Contains(token, StringComparison.Ordinal));
    }

    /// <summary>
    /// The read-only variant never takes the danger colour and declares no transition or animation.
    /// </summary>
    [Fact(Skip = "red: AC4 - no description-editor-readonly rule exists yet")]
    [Trait("Requirement", "UX-DR10")]
    [Trait("Requirement", "FR-34")]
    public void The_read_only_description_editor_never_takes_the_danger_colour_and_never_moves()
    {
        var declarations = ReadonlyEditorDeclarations();

        Assert.NotEmpty(declarations);
        Assert.DoesNotContain(declarations, d => d.Declaration.Value.Contains("var(--danger", StringComparison.Ordinal));
        Assert.DoesNotContain(
            declarations,
            d => (d.Declaration.Property.StartsWith("transition", StringComparison.OrdinalIgnoreCase)
                    || d.Declaration.Property.StartsWith("animation", StringComparison.OrdinalIgnoreCase))
                && !IsNoneValue(d.Declaration.Value));
    }

    private static List<(CssCorpus.Sheet Sheet, CssCorpus.Rule Rule, CssCorpus.Declaration Declaration)> ReadonlyEditorDeclarations() =>
    [
        .. CssCorpus.AllDeclarations()
            .Where(d => SelectsComponent(d.Rule.Selector, DescriptionEditorClass) || d.Rule.Selector.Contains("description-editor-readonly", StringComparison.Ordinal))
            .Where(d => Array.Exists(ReadonlyMarkers, marker => d.Rule.Selector.Contains(marker, StringComparison.Ordinal))),
    ];
}
