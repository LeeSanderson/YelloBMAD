using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Yello.Tests.Architecture;

/// <summary>
/// The committed snapshot files, their generator and the additive re-baseline.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two suites write one file.</b> The route part needs the real Host's endpoint table, which the Isolation suite reads
/// with no database; it generates, checks and re-baselines <c>routes</c> alone, with the same writer settings. Everything
/// else is generated here, and the route part is carried through from the committed file unchanged.
/// </para>
/// <para>
/// <b>Generated from the code as it is.</b> One code base serves every version, so today the generator states the one
/// contract the code holds. A second served version will need its own declarations here before its file can be generated.
/// </para>
/// </remarks>
internal static class ContractSnapshots
{
    /// <summary>
    /// The environment variable that asks the "current" facts to rewrite the committed files with the code's growth.
    /// </summary>
    public const string RebaselineVariable = "YELLO_CONTRACT_SNAPSHOT";

    /// <summary>
    /// The commands that rewrite the committed files with the code's growth: this suite's parts, then the Isolation
    /// suite's route part. Named in every "current" fact's message.
    /// </summary>
    public const string RebaselineCommand =
        RebaselineVariable + "=update dotnet test --project tests/Yello.Tests.Architecture/Yello.Tests.Architecture.csproj -- --filter-class \"*ContractSnapshotTests\""
        + " ; then " + RebaselineVariable + "=update dotnet test --project tests/Yello.Tests.Isolation/Yello.Tests.Isolation.csproj -- --filter-method \"*_is_in_its_snapshot\"";

    /// <summary>
    /// The settings every writer of a snapshot file uses, the Isolation suite's included: web names, two-space indents,
    /// <c>\n</c> line endings, nulls left out and nothing escaped that JSON does not require.
    /// </summary>
    public static JsonSerializerOptions Writing { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    /// <summary>
    /// The folder holding one file per served version.
    /// </summary>
    public static DirectoryInfo Folder { get; } =
        new(Path.Combine(RepositoryLayout.Root.FullName, "tests", "Yello.Tests.Architecture", "ContractSnapshots"));

    /// <summary>
    /// Whether this run was asked to re-baseline.
    /// </summary>
    public static bool RebaselineRequested =>
        string.Equals(Environment.GetEnvironmentVariable(RebaselineVariable), "update", StringComparison.Ordinal);

    /// <summary>
    /// The committed file of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The file, which may not exist.</returns>
    public static FileInfo FileOf(int version) => new(Path.Combine(Folder.FullName, $"v{version}.json"));

    /// <summary>
    /// The versions with a committed file: every version ever published.
    /// </summary>
    /// <returns>The version numbers.</returns>
    public static IReadOnlyList<int> Published() =>
    [
        .. (Folder.Exists ? Folder.EnumerateFiles("v*.json") : [])
            .Select(file => int.TryParse(Path.GetFileNameWithoutExtension(file.Name)[1..], System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : -1)
            .Where(number => number > 0)
            .Order(),
    ];

    /// <summary>
    /// The contract of one version as the code states it now; the route part is the committed file's.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The snapshot.</returns>
    public static ContractSnapshot Generate(int version) => Normalised(new(
        version,
        FileOf(version).Exists ? Read(version).Routes : [],
        ContractShapes.Responses(),
        ContractInputs.Inputs(),
        ContractInputs.Vocabularies(),
        ContractInputs.Limits(),
        ContractShapes.Frames(),
        ContractInputs.Shapes(),
        ContractInputs.Headers()));

    /// <summary>
    /// The committed snapshot of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The snapshot.</returns>
    public static ContractSnapshot Read(int version) =>
        Normalised(JsonSerializer.Deserialize<ContractSnapshot>(File.ReadAllText(FileOf(version).FullName), Writing)
            ?? throw new InvalidOperationException($"v{version}'s snapshot is empty."));

    /// <summary>
    /// The text a snapshot is committed as: sorted by ordinal comparison, fixed indentation, <c>\n</c> line endings.
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The file's text.</returns>
    public static string Serialise(ContractSnapshot snapshot) => JsonSerializer.Serialize(Normalised(snapshot), Writing) + "\n";

    /// <summary>
    /// The snapshot to commit after <paramref name="current"/>'s growth, or an <see cref="InvalidOperationException"/> that
    /// names every break when the difference is not growth alone.
    /// </summary>
    /// <param name="committed">The snapshot in the repository.</param>
    /// <param name="current">The snapshot generated from the code.</param>
    /// <returns>The snapshot to write.</returns>
    public static ContractSnapshot Rebaseline(ContractSnapshot committed, ContractSnapshot current)
    {
        var breaks = ContractCompatibility.Breaks(committed, current);

        return breaks.Count == 0
            ? current
            : throw new InvalidOperationException(
                $"v{committed.Version} is live; a breaking change needs a new version, never a regenerated snapshot:{Environment.NewLine}"
                + string.Join(Environment.NewLine, breaks.Select(found => $"{found.Kind}: {found.Message}")));
    }

    /// <summary>
    /// Writes the re-baselined snapshot of one version, refusing a break.
    /// </summary>
    /// <param name="version">The version.</param>
    public static void WriteRebaseline(int version)
    {
        var current = Generate(version);
        var committed = FileOf(version).Exists ? Read(version) : current with { Responses = [], Inputs = [], Vocabularies = [], Limits = [], Frames = [], InputShapes = [], Headers = [] };

        Folder.Create();
        File.WriteAllText(FileOf(version).FullName, Serialise(Rebaseline(committed, current)));
    }

    private static ContractSnapshot Normalised(ContractSnapshot snapshot) => snapshot with
    {
        Routes =
        [
            .. snapshot.Routes
                .Select(route => route with { Query = [.. route.Query.Order(StringComparer.Ordinal)] })
                .OrderBy(route => route.Pattern, StringComparer.Ordinal)
                .ThenBy(route => route.Method, StringComparer.Ordinal),
        ],
        Responses = Shapes(snapshot.Responses),
        Inputs =
        [
            .. snapshot.Inputs
                .Select(input => input with { Members = Members(input.Members) })
                .OrderBy(input => input.Pattern, StringComparer.Ordinal)
                .ThenBy(input => input.Method, StringComparer.Ordinal),
        ],
        Vocabularies =
        [
            .. snapshot.Vocabularies
                .Select(vocabulary => vocabulary with { Values = [.. vocabulary.Values.Order(StringComparer.Ordinal)] })
                .OrderBy(vocabulary => vocabulary.Name, StringComparer.Ordinal),
        ],
        Limits = [.. snapshot.Limits.OrderBy(limit => limit.Name, StringComparer.Ordinal)],
        Frames = Shapes(snapshot.Frames),
        InputShapes = Shapes(snapshot.InputShapes ?? []),
        Headers = snapshot.Headers is null
            ? null
            :
            [
                .. snapshot.Headers
                    .OrderBy(header => header.Direction, StringComparer.Ordinal)
                    .ThenBy(header => header.Name, StringComparer.Ordinal),
            ],
    };

    private static List<SnapshotShape> Shapes(IEnumerable<SnapshotShape> unsorted) =>
    [
        .. unsorted
            .Select(shape => shape with { Members = Members(shape.Members) })
            .OrderBy(shape => shape.Name, StringComparer.Ordinal),
    ];

    private static List<SnapshotMember> Members(IEnumerable<SnapshotMember> unsorted) =>
        [.. unsorted.OrderBy(member => member.Name, StringComparer.Ordinal)];
}
