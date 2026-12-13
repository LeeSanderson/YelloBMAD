namespace Yello.Tests.Architecture;

/// <summary>
/// One served version's contract as data: its routes, the shapes it answers with, the input it accepts, its closed
/// vocabularies, its input limits and its sync frames. Every list is sorted by ordinal comparison when it is written.
/// </summary>
/// <param name="Version">The version's number.</param>
/// <param name="Routes">Every route the Host maps under the version.</param>
/// <param name="Responses">Every response type, by name, with its JSON members.</param>
/// <param name="Inputs">Every write route's accepted members.</param>
/// <param name="Vocabularies">Every closed set of values a route accepts.</param>
/// <param name="Limits">Every input limit, read from its source constant.</param>
/// <param name="Frames">Every sync frame type, by its <c>type</c>, with its JSON members.</param>
internal sealed record ContractSnapshot(
    int Version,
    IReadOnlyList<SnapshotRoute> Routes,
    IReadOnlyList<SnapshotShape> Responses,
    IReadOnlyList<SnapshotInput> Inputs,
    IReadOnlyList<SnapshotVocabulary> Vocabularies,
    IReadOnlyList<SnapshotLimit> Limits,
    IReadOnlyList<SnapshotShape> Frames);

/// <summary>
/// One mapped route.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Pattern">The raw route pattern.</param>
/// <param name="Surface"><c>token</c>, <c>session-only</c> or <c>account</c>.</param>
/// <param name="Query">The query parameters it reads.</param>
internal sealed record SnapshotRoute(string Method, string Pattern, string Surface, IReadOnlyList<string> Query);

/// <summary>
/// One JSON member, as the web defaults name it.
/// </summary>
/// <param name="Name">The camelCase name.</param>
/// <param name="JsonType">The JSON type: <c>string</c>, <c>integer</c>, <c>boolean</c>, <c>array</c> or <c>object</c>.</param>
/// <param name="Format">The format (<c>uuid</c>, <c>date-time</c>), or <c>null</c>.</param>
/// <param name="Nullable">Whether it can be <c>null</c>.</param>
/// <param name="Required">Whether it must be present (input only).</param>
internal sealed record SnapshotMember(string Name, string JsonType, string? Format, bool Nullable, bool Required);

/// <summary>
/// A response type or a frame, with its members.
/// </summary>
/// <param name="Name">The type's name, or the frame's <c>type</c>.</param>
/// <param name="Members">Its members.</param>
internal sealed record SnapshotShape(string Name, IReadOnlyList<SnapshotMember> Members);

/// <summary>
/// What one write route accepts.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Pattern">The raw route pattern.</param>
/// <param name="Members">The members its reader accepts.</param>
internal sealed record SnapshotInput(string Method, string Pattern, IReadOnlyList<SnapshotMember> Members);

/// <summary>
/// A closed vocabulary a route accepts.
/// </summary>
/// <param name="Name">Its source, for example <c>ListSorts</c>.</param>
/// <param name="Values">Its values.</param>
internal sealed record SnapshotVocabulary(string Name, IReadOnlyList<string> Values);

/// <summary>
/// An input limit.
/// </summary>
/// <param name="Name">Its source constant, for example <c>TaskTitle.MaxLength</c>.</param>
/// <param name="Maximum">The largest value accepted.</param>
internal sealed record SnapshotLimit(string Name, int Maximum);

/// <summary>
/// The four ways a change breaks a live version.
/// </summary>
internal enum BreakKind
{
    Removed,
    Renamed,
    Retyped,
    Narrowed,
}

/// <summary>
/// One breaking difference, with a message that names what broke.
/// </summary>
/// <param name="Kind">Which of the four kinds.</param>
/// <param name="Message">What broke, naming the route, type, member or value.</param>
internal sealed record ContractBreak(BreakKind Kind, string Message);

/// <summary>
/// The compatibility rule: removal, rename, retype and narrowing break a version; growth does not.
/// </summary>
/// <remarks>
/// A stand-in. Replace its body with the rule; keep the signature, or change the oracle with it.
/// </remarks>
internal static class ContractCompatibility
{
    /// <summary>
    /// Every breaking difference from <paramref name="committed"/> to <paramref name="current"/>.
    /// </summary>
    /// <param name="committed">The snapshot in the repository.</param>
    /// <param name="current">The snapshot generated from the code.</param>
    /// <returns>The breaks; empty when the change is compatible.</returns>
    public static IReadOnlyList<ContractBreak> Breaks(ContractSnapshot committed, ContractSnapshot current) =>
        throw new NotSupportedException("Stand-in: the compatibility rule is not written yet.");
}

/// <summary>
/// The committed snapshot files, their generator and the additive re-baseline.
/// </summary>
/// <remarks>
/// A stand-in. Replace each body; keep the members the tests call, or change the tests with them.
/// </remarks>
internal static class ContractSnapshots
{
    /// <summary>
    /// The command that rewrites the committed files with the code's growth. Named in the "current" fact's message.
    /// </summary>
    public const string RebaselineCommand =
        "YELLO_CONTRACT_SNAPSHOT=update dotnet test --project tests/Yello.Tests.Architecture/Yello.Tests.Architecture.csproj -- --filter-class \"*ContractSnapshotTests\"";

    /// <summary>
    /// The folder holding one file per served version.
    /// </summary>
    public static DirectoryInfo Folder { get; } =
        new(Path.Combine(RepositoryLayout.Root.FullName, "tests", "Yello.Tests.Architecture", "ContractSnapshots"));

    /// <summary>
    /// The committed file of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The file, which may not exist.</returns>
    public static FileInfo FileOf(int version) => new(Path.Combine(Folder.FullName, $"v{version}.json"));

    /// <summary>
    /// The contract of one version as the code states it now.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The snapshot.</returns>
    public static ContractSnapshot Generate(int version) =>
        throw new NotSupportedException($"Stand-in: no generator for v{version} yet.");

    /// <summary>
    /// The committed snapshot of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The snapshot.</returns>
    public static ContractSnapshot Read(int version) =>
        throw new NotSupportedException($"Stand-in: no reader for v{version} yet.");

    /// <summary>
    /// The text a snapshot is committed as: sorted, fixed indentation, <c>\n</c> line endings.
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>The file's text.</returns>
    public static string Serialise(ContractSnapshot snapshot) =>
        throw new NotSupportedException($"Stand-in: no writer for v{snapshot.Version} yet.");

    /// <summary>
    /// The snapshot to commit after <paramref name="current"/>'s growth, or an <see cref="InvalidOperationException"/> that
    /// names every break when the difference is not growth alone.
    /// </summary>
    /// <param name="committed">The snapshot in the repository.</param>
    /// <param name="current">The snapshot generated from the code.</param>
    /// <returns>The snapshot to write.</returns>
    public static ContractSnapshot Rebaseline(ContractSnapshot committed, ContractSnapshot current) =>
        throw new NotSupportedException($"Stand-in: no re-baseline for v{committed.Version} to v{current.Version} yet.");
}
