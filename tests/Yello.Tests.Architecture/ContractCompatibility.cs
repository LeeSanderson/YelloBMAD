using Yello.Contracts.Sync;

namespace Yello.Tests.Architecture;

/// <summary>
/// The compatibility rule: removal, rename, retype and narrowing break a version; growth does not.
/// </summary>
/// <remarks>
/// <para>
/// <b>A rename is a removed member paired with an added member of the same JSON type and format on the same shape</b>, and
/// is reported once as a rename naming both. A removal beside an addition of another type is a removal.
/// </para>
/// <para>
/// <b>Nullability runs in opposite directions.</b> A response member that could not be <c>null</c> and now can is a
/// retype, because a consumer that never expected <c>null</c> breaks; the reverse is growth. A request member that took
/// <c>null</c> and no longer does is a narrowing; the reverse is growth.
/// </para>
/// </remarks>
internal static class ContractCompatibility
{
    /// <summary>
    /// The direction of a header the API reads.
    /// </summary>
    public const string RequestHeader = "request";

    /// <summary>
    /// The direction of a header the API promises.
    /// </summary>
    public const string ResponseHeader = "response";

    private const string TokenSurface = "token";

    /// <summary>
    /// The frames a client sends and the server reads, so a change to one runs in the input direction: a new required
    /// member or a member that stops taking <c>null</c> narrows it. The server's dispatcher serves exactly these.
    /// </summary>
    public static IReadOnlySet<string> InboundFrames { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        SyncFrameTypes.Join, SyncFrameTypes.Leave, SyncFrameTypes.Changes, SyncFrameTypes.Ping, SyncFrameTypes.Present, SyncFrameTypes.Absent,
    };

    /// <summary>
    /// Every breaking difference from <paramref name="committed"/> to <paramref name="current"/>.
    /// </summary>
    /// <param name="committed">The snapshot in the repository.</param>
    /// <param name="current">The snapshot generated from the code.</param>
    /// <returns>The breaks; empty when the change is compatible.</returns>
    public static IReadOnlyList<ContractBreak> Breaks(ContractSnapshot committed, ContractSnapshot current) =>
    [
        .. RouteBreaks(committed.Routes, current.Routes),
        .. ShapeBreaks("response", committed.Responses, current.Responses, input: false),
        .. ShapeBreaks("frame", [.. committed.Frames.Where(frame => !InboundFrames.Contains(frame.Name))], current.Frames, input: false),
        .. ShapeBreaks("frame", [.. committed.Frames.Where(frame => InboundFrames.Contains(frame.Name))], current.Frames, input: true),
        .. ShapeBreaks("request type", committed.InputShapes ?? [], current.InputShapes ?? [], input: true),
        .. InputBreaks(committed.Inputs, current.Inputs),
        .. VocabularyBreaks(committed.Vocabularies, current.Vocabularies),
        .. LimitBreaks(committed.Limits, current.Limits),
        .. HeaderBreaks(committed.Headers ?? [], current.Headers ?? []),
    ];

    /// <summary>
    /// A promised response header that is gone is a removal: a client reading it finds nothing. A request header the API
    /// stops reading narrows what it accepts: a client sending it is silently ignored. A header that moves direction is
    /// gone from its old one.
    /// </summary>
    private static IEnumerable<ContractBreak> HeaderBreaks(IReadOnlyList<SnapshotHeader> committed, IReadOnlyList<SnapshotHeader> current)
    {
        foreach (var header in committed.Where(header => !current.Contains(header)))
        {
            yield return header.Direction == RequestHeader
                ? new(BreakKind.Narrowed, $"request header {header.Name} is no longer read")
                : new(BreakKind.Removed, $"response header {header.Name} is no longer promised");
        }
    }

    private static IEnumerable<ContractBreak> RouteBreaks(IReadOnlyList<SnapshotRoute> committed, IReadOnlyList<SnapshotRoute> current)
    {
        foreach (var route in committed)
        {
            var now = current.FirstOrDefault(candidate => candidate.Method == route.Method && candidate.Pattern == route.Pattern);
            var name = $"{route.Method} {route.Pattern}";

            if (now is null)
            {
                yield return new(BreakKind.Removed, $"route {name} is no longer mapped");
                continue;
            }

            if (route.Surface == TokenSurface && now.Surface != TokenSurface)
            {
                yield return new(BreakKind.Narrowed, $"route {name} took a Token and is now {now.Surface}");
            }

            foreach (var parameter in route.Query.Except(now.Query, StringComparer.Ordinal))
            {
                yield return new(BreakKind.Narrowed, $"route {name} no longer reads the query parameter {parameter}");
            }
        }
    }

    private static IEnumerable<ContractBreak> ShapeBreaks(string kind, IReadOnlyList<SnapshotShape> committed, IReadOnlyList<SnapshotShape> current, bool input)
    {
        foreach (var shape in committed)
        {
            var now = current.FirstOrDefault(candidate => candidate.Name == shape.Name);

            if (now is null)
            {
                yield return new(BreakKind.Removed, $"{kind} {shape.Name} is gone");
                continue;
            }

            foreach (var found in MemberBreaks($"{kind} {shape.Name}", shape.Members, now.Members, input))
            {
                yield return found;
            }
        }
    }

    private static IEnumerable<ContractBreak> InputBreaks(IReadOnlyList<SnapshotInput> committed, IReadOnlyList<SnapshotInput> current)
    {
        foreach (var input in committed)
        {
            var now = current.FirstOrDefault(candidate => candidate.Method == input.Method && candidate.Pattern == input.Pattern);
            var owner = $"input of {input.Method} {input.Pattern}";

            if (now is null)
            {
                yield return new(BreakKind.Removed, $"{owner} is gone");
                continue;
            }

            foreach (var found in MemberBreaks(owner, input.Members, now.Members, input: true))
            {
                yield return found;
            }
        }
    }

    private static IEnumerable<ContractBreak> MemberBreaks(string owner, IReadOnlyList<SnapshotMember> committed, IReadOnlyList<SnapshotMember> current, bool input)
    {
        var added = current.Where(member => !committed.Any(was => was.Name == member.Name)).ToList();
        var breaks = new List<ContractBreak>();

        foreach (var was in committed)
        {
            var now = current.FirstOrDefault(member => member.Name == was.Name);

            if (now is not null)
            {
                breaks.AddRange(ChangeOf(owner, was, now, input));
                continue;
            }

            var renamed = added.Find(member => member.JsonType == was.JsonType && member.Format == was.Format);

            if (renamed is null)
            {
                breaks.Add(new(BreakKind.Removed, $"{owner}: member {was.Name} is gone"));
            }
            else
            {
                added.Remove(renamed);
                breaks.Add(new(BreakKind.Renamed, $"{owner}: member {was.Name} is renamed {renamed.Name}"));
            }
        }

        if (input)
        {
            breaks.AddRange(added
                .Where(member => member.Required)
                .Select(member => new ContractBreak(BreakKind.Narrowed, $"{owner}: new member {member.Name} is required")));
        }

        return breaks;
    }

    private static IEnumerable<ContractBreak> ChangeOf(string owner, SnapshotMember was, SnapshotMember now, bool input)
    {
        if (was.JsonType != now.JsonType || was.Format != now.Format)
        {
            yield return new(BreakKind.Retyped, $"{owner}: member {was.Name} was {Typed(was)} and is now {Typed(now)}");
        }

        if (!input && !was.Nullable && now.Nullable)
        {
            yield return new(BreakKind.Retyped, $"{owner}: member {was.Name} was never null and now can be");
        }

        if (input && was.Nullable && !now.Nullable)
        {
            yield return new(BreakKind.Narrowed, $"{owner}: member {was.Name} took null and no longer does");
        }

        if (input && !was.Required && now.Required)
        {
            yield return new(BreakKind.Narrowed, $"{owner}: member {was.Name} was optional and is now required");
        }
    }

    private static IEnumerable<ContractBreak> VocabularyBreaks(IReadOnlyList<SnapshotVocabulary> committed, IReadOnlyList<SnapshotVocabulary> current)
    {
        foreach (var vocabulary in committed)
        {
            var now = current.FirstOrDefault(candidate => candidate.Name == vocabulary.Name)?.Values ?? [];

            foreach (var value in vocabulary.Values.Except(now, StringComparer.Ordinal))
            {
                yield return new(BreakKind.Narrowed, $"vocabulary {vocabulary.Name} no longer accepts {value}");
            }
        }
    }

    private static IEnumerable<ContractBreak> LimitBreaks(IReadOnlyList<SnapshotLimit> committed, IReadOnlyList<SnapshotLimit> current)
    {
        foreach (var limit in committed)
        {
            var now = current.FirstOrDefault(candidate => candidate.Name == limit.Name);

            if (now is null)
            {
                yield return new(BreakKind.Removed, $"limit {limit.Name} ({limit.Maximum}) is gone");
            }
            else if (now.Maximum < limit.Maximum)
            {
                yield return new(BreakKind.Narrowed, $"limit {limit.Name} was {limit.Maximum} and is now {now.Maximum}");
            }
            else
            {
                // The same or wider.
            }
        }
    }

    private static string Typed(SnapshotMember member) => member.Format is null ? member.JsonType : $"{member.JsonType}/{member.Format}";
}
