using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The Presence indicator in the sheets and the markup: its count is prose in the sans family, never the mono meta type; it
/// fades in by opacity through one named keyframe that ends opaque, which the translucency gate admits by name and nothing
/// else; and the live avatar its header shows is the same size as the tombstone it stands beside elsewhere.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keyframes widen the translucency scan.</b> <c>No_rule_makes_an_element_carrying_a_colour_token_translucent</c> reads
/// declarations by selector, and a keyframe's frames (<c>from</c>, <c>to</c>, <c>50%</c>) select nothing, so an opacity
/// animated through a keyframe was invisible to it. <see cref="TranslucentKeyframes"/> follows each keyframe that animates
/// opacity to the rules that run it.
/// </para>
/// <para>
/// <b>The plant <c>.presence-dot</c></b> in <c>The_translucency_scan_detects_a_planted_opacity</c> keeps its meaning: opacity
/// on an element no colour rule styles. The product class is <c>.presence-indicator</c>, so the two never meet.
/// </para>
/// </remarks>
public sealed partial class DesignFoundationGateTests
{
    private const string PresenceIndicatorClass = ".presence-indicator";

    private const string PresenceCountClass = ".presence-indicator__count";

    private const string PresenceArriveKeyframe = "presence-arrive";

    private const string PresenceCountFamily = "var(--type-presence-count-family)";

    private static readonly Regex KeyframesName = new(@"@keyframes\s+([A-Za-z0-9_-]+)", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly Regex ClassAttribute = new("class\\s*=\\s*\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly string[] AvatarSizeProperties =
        ["font-size", "line-height", "padding", "padding-inline", "padding-block", "inline-size", "block-size", "width", "height"];

    /// <summary>
    /// Every rule that styles the Presence count states the sans family token or no family at all, and at least one such rule
    /// exists. The count is prose, not a system fact, and as the mandated non-colour carrier of Presence it must not inherit
    /// mono's unpredictable non-Latin fallback or its smaller effective x-height.
    /// </summary>
    [Fact(Skip = "red: AC7 - no .presence-indicator__count rule yet")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "NFR-9")]
    public void Every_rule_that_styles_the_presence_count_uses_the_sans_family_token()
    {
        var count = CssCorpus.AllDeclarations()
            .Where(d => SelectsComponent(d.Rule.Selector, PresenceCountClass))
            .ToList();

        Assert.True(count.Count > 0, $"No rule selects {PresenceCountClass}.");
        Assert.Contains(CssCorpus.AllDeclarations(), d => SelectsComponent(d.Rule.Selector, ".type-presence-count") && IsDeclared(d.Declaration, "font-family") && d.Declaration.Value.Trim() == PresenceCountFamily);

        var problems = count
            .Where(d => IsDeclared(d.Declaration, "font-family") || IsDeclared(d.Declaration, "font"))
            .Where(d => d.Declaration.Value.Trim() != PresenceCountFamily)
            .Select(d => $"{Where(d.Sheet, d.Declaration)} gives '{d.Rule.Selector}' '{d.Declaration.Property}: {d.Declaration.Value}'.")
            .ToList();

        AssertNoProblems(problems, "The Presence count is not set in the sans family.", $"Leave the family to .type-presence-count ({PresenceCountFamily}).");
    }

    /// <summary>
    /// No element in the markup carries both <c>type-presence-count</c> and <c>type-meta</c>: the mono meta type would win or
    /// lose by source order, never by intent. Green today (no element carries the first); a standing gate.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR38")]
    public void No_element_carries_both_the_presence_count_and_the_meta_type()
    {
        var problems = CssCorpus.MarkupFiles
            .SelectMany(markup => MixedTypeRoles(markup.Blanked).Select(classes => $"{markup.Path}: class=\"{classes}\"."))
            .ToList();

        AssertNoProblems(problems, "An element carries both type-presence-count and type-meta.", "The Presence count takes type-presence-count only.");
    }

    /// <summary>
    /// The detector behind <see cref="No_element_carries_both_the_presence_count_and_the_meta_type"/>, fired on planted
    /// markup: both classes on one element are caught; each on its own element is not.
    /// </summary>
    [Fact]
    public void The_mixed_type_scan_detects_a_planted_meta_class_on_the_presence_count()
    {
        Assert.NotEmpty(MixedTypeRoles("<span class=\"presence-indicator__count type-presence-count type-meta\">2 here</span>"));
        Assert.Empty(MixedTypeRoles("<span class=\"type-presence-count\">2 here</span><span class=\"type-meta\">a00001</span>"));
    }

    /// <summary>
    /// The indicator fades in through <c>@keyframes presence-arrive</c> at <c>var(--motion-quick)</c>, animating opacity only
    /// (a slide or a transform would shift the Task title), and ending opaque; only Presence indicator rules run it.
    /// </summary>
    [Fact(Skip = "red: AC7 - no presence-arrive keyframe yet")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "NFR-9")]
    public void The_presence_indicator_fades_in_through_one_named_keyframe_at_the_quick_motion()
    {
        var lines = CorpusLines();
        var frames = lines.Where(line => KeyframeNameOf(line.AtRulePath) == PresenceArriveKeyframe).ToList();

        Assert.True(frames.Count > 0, $"No @keyframes {PresenceArriveKeyframe}.");
        Assert.All(frames, frame => Assert.Equal("opacity", frame.Property));
        Assert.True(EndsOpaque(frames), $"@keyframes {PresenceArriveKeyframe} does not end fully opaque.");

        var runners = lines.Where(line => KeyframeNameOf(line.AtRulePath) is null && RunsKeyframe(line, PresenceArriveKeyframe)).ToList();

        Assert.NotEmpty(runners);
        Assert.All(runners, runner => Assert.True(SelectsComponent(runner.Selector, PresenceIndicatorClass), $"'{runner.Selector}' runs {PresenceArriveKeyframe}."));
        Assert.All(runners, runner => Assert.Contains("var(--motion-quick)", runner.Value, StringComparison.Ordinal));
    }

    /// <summary>
    /// The translucency gate, widened to keyframes: no keyframe animates opacity on an element carrying a colour token, but
    /// <c>presence-arrive</c>, admitted by name only while it ends opaque and only Presence indicator rules run it. Green
    /// today, and anchored: the sheets do declare keyframes, so the scan reads something.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR7")]
    [Trait("Requirement", "UX-DR38")]
    public void No_keyframe_makes_an_element_carrying_a_colour_token_translucent_but_the_presence_arrive()
    {
        var lines = CorpusLines();

        Assert.Contains(lines, line => KeyframeNameOf(line.AtRulePath) is not null);

        AssertNoProblems(TranslucentKeyframes(lines), "A keyframe makes a surface carrying a colour token translucent.", $"Only @keyframes {PresenceArriveKeyframe}, ending opaque, on {PresenceIndicatorClass}, is admitted (deferred-work.md:59).");
    }

    /// <summary>
    /// The detector behind the widened gate, fired on planted rules: an unnamed opacity keyframe on a token-coloured card is
    /// caught; <c>presence-arrive</c> fading in on the indicator is admitted; the same name ending at 0.6, or run by the card,
    /// is caught; and a settled <c>opacity: 0.6</c> on the token-coloured indicator is caught by the existing scan.
    /// </summary>
    [Fact]
    public void The_keyframe_translucency_scan_detects_planted_keyframes_and_admits_only_presence_arrive()
    {
        var cardColour = Planted(".task-card", string.Empty, "color", "var(--text-primary)");
        var indicatorColour = Planted(PresenceIndicatorClass, string.Empty, "color", "var(--text-secondary)");
        var fadeIn = Planted("from", $"@keyframes {PresenceArriveKeyframe}", "opacity", "0");

        Assert.NotEmpty(TranslucentKeyframes([cardColour, Planted("from", "@keyframes card-fade", "opacity", "0.4"), Planted(".task-card", string.Empty, "animation", "card-fade var(--motion-quick)")]));
        Assert.Empty(TranslucentKeyframes([indicatorColour, fadeIn, Planted(PresenceIndicatorClass, string.Empty, "animation", $"{PresenceArriveKeyframe} var(--motion-quick) var(--motion-easing-standard)")]));
        Assert.NotEmpty(TranslucentKeyframes([indicatorColour, fadeIn, Planted("to", $"@keyframes {PresenceArriveKeyframe}", "opacity", "0.6"), Planted(PresenceIndicatorClass, string.Empty, "animation", $"{PresenceArriveKeyframe} var(--motion-quick)")]));
        Assert.NotEmpty(TranslucentKeyframes([cardColour, fadeIn, Planted(".task-card", string.Empty, "animation-name", PresenceArriveKeyframe)]));
        Assert.NotEmpty(TranslucentColourCarriers([(indicatorColour.Path, indicatorColour.Selector, indicatorColour.Property, indicatorColour.Value, 1), ("planted.css", PresenceIndicatorClass, "opacity", "0.6", 1)]));
    }

    /// <summary>
    /// The tombstone and the live avatar are sized from the same tokens: each property that sizes the box from the type and
    /// the spacing is declared identically on both base rules, so the panel header's live avatar and a tombstone elsewhere
    /// never differ in size (<c>deferred-work.md:1023</c>). <c>min-*</c> is left out: the tombstone holds no initials, so it
    /// alone needs a floor of two initials' measure and one line. Green today; a standing gate.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR10")]
    public void The_tombstone_and_the_live_avatar_are_sized_from_the_same_tokens()
    {
        var problems = AvatarSizeMismatches(CorpusLines());

        AssertNoProblems(problems, "The tombstone and the live avatar are sized differently.", "Declare the same size tokens on .avatar-tombstone and .assignee-avatar.");
    }

    /// <summary>
    /// The detector behind <see cref="The_tombstone_and_the_live_avatar_are_sized_from_the_same_tokens"/>, fired on planted
    /// rules: a tombstone in the body size is caught; one with only its own <c>min-inline-size</c> floor is not.
    /// </summary>
    [Fact]
    public void The_avatar_size_scan_detects_a_planted_size_difference()
    {
        CssLine[] live = [Planted(".assignee-avatar", string.Empty, "font-size", "var(--type-meta-size)"), Planted(".assignee-avatar", string.Empty, "padding-inline", "var(--space-1)")];

        Assert.NotEmpty(AvatarSizeMismatches([.. live, Planted(TombstoneAvatarClass, string.Empty, "font-size", "var(--type-body-size)"), Planted(TombstoneAvatarClass, string.Empty, "padding-inline", "var(--space-1)")]));
        Assert.Empty(AvatarSizeMismatches([.. live, Planted(TombstoneAvatarClass, string.Empty, "font-size", "var(--type-meta-size)"), Planted(TombstoneAvatarClass, string.Empty, "padding-inline", "var(--space-1)"), Planted(TombstoneAvatarClass, string.Empty, "min-inline-size", "2ch")]));
    }

    private static CssLine Planted(string selector, string atRulePath, string property, string value) =>
        new("planted.css", selector, atRulePath, property, value, 1);

    private static List<CssLine> CorpusLines() =>
        [.. CssCorpus.AllDeclarations().Select(d => new CssLine(d.Sheet.Path, d.Rule.Selector, d.Rule.AtRulePath, d.Declaration.Property, d.Declaration.Value, CssCorpus.LineAt(d.Sheet.Raw, d.Declaration.Offset)))];

    private static string? KeyframeNameOf(string atRulePath) =>
        KeyframesName.Match(atRulePath) is { Success: true } match ? match.Groups[1].Value : null;

    private static bool RunsKeyframe(CssLine line, string name) =>
        (line.Property.Equals("animation", StringComparison.OrdinalIgnoreCase) || line.Property.Equals("animation-name", StringComparison.OrdinalIgnoreCase))
        && line.Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.Ordinal);

    /// <summary>
    /// A keyframe ends opaque when its last frame (<c>to</c> or <c>100%</c>) declares no opacity below 1, or is absent, so the
    /// element ends at its own opacity.
    /// </summary>
    private static bool EndsOpaque(IEnumerable<CssLine> frames) =>
        !frames.Any(frame => (frame.Selector.Trim() is "to" or "100%") && IsTranslucent(frame.Property, frame.Value));

    private static List<string> TranslucentKeyframes(IEnumerable<CssLine> lines)
    {
        var all = lines.ToList();
        var rules = all.Where(line => KeyframeNameOf(line.AtRulePath) is null).ToList();

        var colourCarriers = rules
            .Where(line => IsColourProperty(line.Property) && !CssCorpus.IsCustomPropertyName(line.Property) && line.Value.Contains("var(--", StringComparison.Ordinal))
            .SelectMany(line => SelectorBranches(line.Selector).Select(LastCompoundClasses))
            .Where(classes => classes.Count > 0)
            .ToList();

        var fading = all
            .Where(line => KeyframeNameOf(line.AtRulePath) is not null && IsTranslucent(line.Property, line.Value))
            .GroupBy(line => KeyframeNameOf(line.AtRulePath)!, StringComparer.Ordinal);

        var problems = new List<string>();

        foreach (var keyframe in fading)
        {
            var frames = all.Where(line => KeyframeNameOf(line.AtRulePath) == keyframe.Key).ToList();
            var runners = rules.Where(line => RunsKeyframe(line, keyframe.Key)).ToList();
            var admitted = keyframe.Key == PresenceArriveKeyframe
                && EndsOpaque(frames)
                && runners.TrueForAll(runner => SelectsComponent(runner.Selector, PresenceIndicatorClass));

            if (admitted)
            {
                continue;
            }

            problems.AddRange(
                from runner in runners
                from branch in SelectorBranches(runner.Selector)
                let classes = LastCompoundClasses(branch)
                where colourCarriers.Exists(carrier => carrier.IsSubsetOf(classes))
                select string.Create(CultureInfo.InvariantCulture, $"{runner.Path}:{runner.Line} runs @keyframes {keyframe.Key}, which animates opacity below 1, on '{runner.Selector}', which carries a colour token."));
        }

        return problems;
    }

    private static List<string> AvatarSizeMismatches(IEnumerable<CssLine> lines)
    {
        var all = lines.Where(line => line.AtRulePath.Length == 0).ToList();

        Dictionary<string, string> SizesOf(string component) =>
            all.Where(line => line.Selector.Trim() == component && AvatarSizeProperties.Contains(line.Property.Trim(), StringComparer.OrdinalIgnoreCase))
               .GroupBy(line => line.Property.Trim(), StringComparer.OrdinalIgnoreCase)
               .ToDictionary(group => group.Key, group => group.Last().Value.Trim(), StringComparer.OrdinalIgnoreCase);

        var live = SizesOf(".assignee-avatar");
        var tombstone = SizesOf(TombstoneAvatarClass);

        if (live.Count == 0 || tombstone.Count == 0)
        {
            return [$"No base rule sizes {(live.Count == 0 ? ".assignee-avatar" : TombstoneAvatarClass)}."];
        }

        return [.. live.Keys.Union(tombstone.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(property => live.GetValueOrDefault(property) != tombstone.GetValueOrDefault(property))
            .Select(property => $"'{property}': .assignee-avatar '{live.GetValueOrDefault(property) ?? "(none)"}', {TombstoneAvatarClass} '{tombstone.GetValueOrDefault(property) ?? "(none)"}'.")];
    }

    private static List<string> MixedTypeRoles(string markup) =>
        [.. ClassAttribute.Matches(markup)
            .Select(match => match.Groups[1].Value)
            .Where(classes =>
            {
                var names = classes.Split(' ', StringSplitOptions.RemoveEmptyEntries);

                return names.Contains("type-presence-count", StringComparer.Ordinal) && names.Contains("type-meta", StringComparer.Ordinal);
            })];

    /// <summary>
    /// One declaration with where it sits: its sheet and line, its rule's selector and the at-rules around it.
    /// </summary>
    private sealed record CssLine(string Path, string Selector, string AtRulePath, string Property, string Value, int Line);
}
