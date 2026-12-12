using System.Text.RegularExpressions;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The revoked description field, as the client's markup states it: a <c>textarea</c> carrying the
/// <c>description-editor</c> class is made <c>readonly</c> somewhere, and no element carrying that class is ever
/// <c>inert</c> or <c>disabled</c>. Both remove the retained text from the accessibility tree and leave it selectable only
/// by pointer.
/// </summary>
/// <remarks>
/// <para>
/// <b>A source scan of every <c>.razor</c> file in <c>Yello.Client</c></b>, by start tag: the browser suite proves the
/// rendered attribute (X-10); this proves no component can render the field the other way. A class supplied by an
/// expression is not seen here; if the variant moves into one, correct the matcher and record it.
/// </para>
/// <para>
/// <b>An ancestor made <c>inert</c></b> is the browser case's to catch (<c>closest('[inert]')</c>), since markup alone does
/// not show which ancestor renders around the field.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
[Trait("Requirement", "UX-DR10")]
[Trait("Requirement", "FR-34")]
public sealed class AccessEndedClientGateTests
{
    private static readonly Regex StartTag = new(@"<(?<name>[a-zA-Z][a-zA-Z0-9]*)\b(?<attributes>[^<>]*?)/?>", RegexOptions.Singleline, TimeSpan.FromSeconds(1));

    private static readonly Regex EditorClass = new(@"\bclass\s*=\s*""[^""]*\bdescription-editor\b", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly Regex Blocking = new(@"(?<![\w-])(inert|disabled)(?![\w-])", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    private static readonly Regex ReadOnly = new(@"(?<![\w-])readonly(?![\w-])", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Some component renders the description field as a <c>textarea</c> with <c>readonly</c>.
    /// </summary>
    [Fact(Skip = "red: AC4 - no readonly description field exists; the revoked editor is removed instead")]
    public void A_component_renders_the_description_field_readonly()
    {
        var tags = EditorTags(ClientMarkup());

        Assert.Contains(tags, tag => tag.Name.Equals("textarea", StringComparison.OrdinalIgnoreCase) && ReadOnly.IsMatch(tag.Attributes));
    }

    /// <summary>
    /// No element carrying the <c>description-editor</c> class is <c>inert</c> or <c>disabled</c>.
    /// </summary>
    /// <remarks>Green today: a standing gate the readonly variant must not break.</remarks>
    [Fact]
    public void No_description_field_is_inert_or_disabled()
    {
        var tags = EditorTags(ClientMarkup());

        Assert.NotEmpty(tags);
        Assert.Equal([], tags.Where(tag => Blocking.IsMatch(tag.Attributes)).Select(tag => $"{tag.File}: <{tag.Name}{tag.Attributes}>"));
    }

    /// <summary>
    /// The matchers' own oracle: in planted markup they find the readonly field, report an <c>inert</c> and a
    /// <c>disabled</c> one, and ignore a word that merely contains one (<c>data-disabled-reason</c>) and an element without
    /// the class.
    /// </summary>
    [Fact]
    public void The_matchers_report_each_planted_field()
    {
        var planted = new[]
        {
            ("planted.razor", """<textarea class="description-editor" readonly value="@Kept"></textarea>"""),
            ("planted.razor", "<textarea class=\"description-editor\"\n          disabled></textarea>"),
            ("planted.razor", """<textarea class="description-editor description-editor--x" inert></textarea>"""),
            ("planted.razor", """<textarea class="description-editor" data-disabled-reason="none"></textarea>"""),
            ("planted.razor", """<textarea class="other" disabled></textarea>"""),
        };

        var tags = EditorTags(planted);

        Assert.Equal(4, tags.Count);
        Assert.Single(tags, tag => ReadOnly.IsMatch(tag.Attributes));
        Assert.Equal(2, tags.Count(tag => Blocking.IsMatch(tag.Attributes)));
    }

    private static IEnumerable<(string File, string Text)> ClientMarkup() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryLayout.Root.FullName, "Yello.Client"), "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(path => (Path.GetRelativePath(RepositoryLayout.Root.FullName, path), File.ReadAllText(path)));

    private static List<(string File, string Name, string Attributes)> EditorTags(IEnumerable<(string File, string Text)> markup) =>
    [
        .. from file in markup
           from Match tag in StartTag.Matches(file.Text)
           let attributes = tag.Groups["attributes"].Value
           where EditorClass.IsMatch(attributes)
           select (file.File, tag.Groups["name"].Value, attributes),
    ];
}
