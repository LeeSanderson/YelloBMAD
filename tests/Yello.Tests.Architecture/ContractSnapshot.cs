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
/// <param name="InputShapes">Every contract type a request body reaches inside it, by name, with its JSON members.</param>
/// <param name="Headers">Every request header the API reads and every response header it promises.</param>
internal sealed record ContractSnapshot(
    int Version,
    IReadOnlyList<SnapshotRoute> Routes,
    IReadOnlyList<SnapshotShape> Responses,
    IReadOnlyList<SnapshotInput> Inputs,
    IReadOnlyList<SnapshotVocabulary> Vocabularies,
    IReadOnlyList<SnapshotLimit> Limits,
    IReadOnlyList<SnapshotShape> Frames,
    IReadOnlyList<SnapshotShape>? InputShapes = null,
    IReadOnlyList<SnapshotHeader>? Headers = null);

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
/// <param name="JsonType">The JSON type: <c>string</c>, <c>integer</c>, <c>boolean</c>, <c>array</c> or <c>object</c>; types a member may take either of are joined by <c>|</c>.</param>
/// <param name="Format">The format (<c>uuid</c>, <c>date-time</c>); for an array, <c>of</c> and its items; for an object, the contract type it is; or <c>null</c>.</param>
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
/// A header the API reads or promises.
/// </summary>
/// <param name="Name">The header's name, read from its constant in <c>Yello.Contracts</c>.</param>
/// <param name="Direction"><c>request</c> for a header the API reads, <c>response</c> for one it promises.</param>
internal sealed record SnapshotHeader(string Name, string Direction);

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
