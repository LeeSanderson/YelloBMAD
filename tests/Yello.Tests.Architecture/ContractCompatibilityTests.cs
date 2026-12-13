using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The compatibility rule's oracle: one synthetic snapshot pair per breaking shape, each of which must fail with its kind
/// named, and one per permitted growth, each of which must pass. No Host, no database.
/// </summary>
/// <remarks>
/// <para>
/// <b>A pair per shape the rule claims.</b> A gate that skips a shape lets a plant of that shape through, so every
/// difference the rule says it catches has its own row, and every growth it says it allows has its own row too.
/// </para>
/// <para>
/// <b>Rename is a removal paired with an addition of the same JSON type on the same type or route</b>; the oracle requires
/// it to be reported as a rename alone, naming both members, never as a removal beside it.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "FR-37")]
[Trait("Requirement", "AD-19")]
[Trait("Requirement", "C-2")]
public sealed partial class ContractCompatibilityTests
{
    private const string ProjectsRoute = "/api/v1/spaces/{spaceId:guid}/projects";

    private const string ListRoute = "/api/v1/spaces/{spaceId:guid}/projects/{projectId:guid}/list";

    private const string TaskRoute = "/api/v1/spaces/{spaceId:guid}/tasks/{taskId:guid}";

    /// <summary>
    /// Each breaking shape, the kind it must be reported as, and the names the message must carry.
    /// </summary>
    public static TheoryData<string, string, string> BreakingShapes => new()
    {
        { "route-removed", nameof(BreakKind.Removed), ProjectsRoute },
        { "response-member-removed", nameof(BreakKind.Removed), "projectId" },
        { "request-member-removed", nameof(BreakKind.Removed), "dueDate" },
        { "frame-type-removed", nameof(BreakKind.Removed), "welcome" },
        { "frame-member-removed", nameof(BreakKind.Removed), "role" },
        { "response-member-renamed", nameof(BreakKind.Renamed), "title|name" },
        { "request-member-renamed", nameof(BreakKind.Renamed), "title|heading" },
        { "frame-member-renamed", nameof(BreakKind.Renamed), "role|part" },
        { "response-member-retyped", nameof(BreakKind.Retyped), "title" },
        { "response-member-reformatted", nameof(BreakKind.Retyped), "dueDate" },
        { "response-member-now-nullable", nameof(BreakKind.Retyped), "title" },
        { "frame-member-retyped", nameof(BreakKind.Retyped), "role" },
        { "request-member-now-required", nameof(BreakKind.Narrowed), "title" },
        { "request-member-no-longer-nullable", nameof(BreakKind.Narrowed), "dueDate" },
        { "required-request-member-added", nameof(BreakKind.Narrowed), "labelIds" },
        { "limit-lowered", nameof(BreakKind.Narrowed), "TaskTitle.MaxLength" },
        { "vocabulary-value-removed", nameof(BreakKind.Narrowed), "due-date" },
        { "query-parameter-removed", nameof(BreakKind.Narrowed), "cursor" },
        { "route-now-session-only", nameof(BreakKind.Narrowed), ProjectsRoute },
        { "inbound-frame-required-member-added", nameof(BreakKind.Narrowed), "version" },
        { "inbound-frame-member-no-longer-nullable", nameof(BreakKind.Narrowed), "replicaId" },
        { "request-type-member-removed", nameof(BreakKind.Removed), "projectId" },
        { "request-type-member-now-required", nameof(BreakKind.Narrowed), "destinationStatusId" },
    };

    /// <summary>
    /// Each growth the rule permits.
    /// </summary>
    public static TheoryData<string> GrowthShapes => new()
    {
        "unchanged",
        "route-added",
        "response-type-added",
        "response-member-added",
        "optional-request-member-added",
        "request-member-now-optional",
        "request-member-now-nullable",
        "limit-widened",
        "vocabulary-value-added",
        "query-parameter-added",
        "nullable-response-member-now-never-null",
        "frame-member-added",
        "frame-type-added",
        "outbound-frame-required-member-added",
        "inbound-frame-member-now-nullable",
        "request-type-optional-member-added",
    };

    /// <summary>
    /// Every breaking shape is reported, as its own kind and only that kind, with every name it involves in the message.
    /// </summary>
    /// <param name="shape">The synthetic change.</param>
    /// <param name="kind">The kind it must be reported as.</param>
    /// <param name="names">The names the message must carry, separated by <c>|</c>.</param>
    [Theory]
    [MemberData(nameof(BreakingShapes))]
    public void A_breaking_change_is_reported_as_its_own_kind(string shape, string kind, string names)
    {
        var breaks = ContractCompatibility.Breaks(Baseline(), Changed(shape));

        Assert.NotEmpty(breaks);
        Assert.Equal([Enum.Parse<BreakKind>(kind)], breaks.Select(found => found.Kind).Distinct());
        Assert.All(
            names.Split('|'),
            name => Assert.Contains(breaks, found => found.Message.Contains(name, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Every permitted growth passes the rule with no break at all.
    /// </summary>
    /// <param name="shape">The synthetic change.</param>
    [Theory]
    [MemberData(nameof(GrowthShapes))]
    public void A_growth_passes_the_rule(string shape)
    {
        var breaks = ContractCompatibility.Breaks(Baseline(), Changed(shape));

        Assert.True(breaks.Count == 0, string.Join(Environment.NewLine, breaks.Select(found => $"{found.Kind}: {found.Message}")));
    }

    /// <summary>
    /// A member removed and another of a different JSON type added is a removal, not a rename: only a like-typed pair is
    /// one member under a new name.
    /// </summary>
    [Fact]
    public void A_removal_beside_an_addition_of_another_type_is_a_removal()
    {
        var current = Baseline() with
        {
            Responses = [Task(Without(TaskMembers(), "title").Append(Member("titleCount", "integer")))],
        };

        var breaks = ContractCompatibility.Breaks(Baseline(), current);

        Assert.Equal([BreakKind.Removed], breaks.Select(found => found.Kind).Distinct());
        Assert.Contains(breaks, found => found.Message.Contains("title", StringComparison.Ordinal));
    }

    /// <summary>
    /// The re-baseline refuses a breaking difference, naming the break, so a break can never be blessed by regenerating.
    /// </summary>
    [Fact]
    public void The_rebaseline_refuses_a_breaking_difference()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => ContractSnapshots.Rebaseline(Baseline(), Changed("response-member-removed")));

        Assert.Contains("projectId", refused.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(BreakKind.Removed), refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The re-baseline writes a growth: what it returns is the code's snapshot.
    /// </summary>
    [Fact]
    public void The_rebaseline_writes_a_growth()
    {
        var grown = Changed("response-member-added");

        var written = ContractSnapshots.Rebaseline(Baseline(), grown);

        Assert.Equal(ContractSnapshots.Serialise(grown), ContractSnapshots.Serialise(written));
    }

    private static ContractSnapshot Baseline() => new(
        1,
        [Route("GET", ProjectsRoute, "token"), Route("GET", ListRoute, "token", "cursor", "sort")],
        [Task(TaskMembers())],
        [new SnapshotInput("PATCH", TaskRoute, [.. EditMembers()])],
        [new SnapshotVocabulary("ListSorts", ["due-date", "status", "title"])],
        [new SnapshotLimit("TaskTitle.MaxLength", 200)],
        [Welcome(WelcomeMembers()), Join(JoinMembers())],
        [Destination(DestinationMembers())]);

    private static ContractSnapshot Changed(string shape) =>
        BreakingChange(shape) ?? Growth(shape) ?? throw new ArgumentOutOfRangeException(nameof(shape), shape, "Not a synthetic change this oracle knows.");

    private static ContractSnapshot? BreakingChange(string shape)
    {
        var baseline = Baseline();

        return shape switch
        {
            "route-removed" => baseline with { Routes = [Route("GET", ListRoute, "token", "cursor", "sort")] },
            "response-member-removed" => baseline with { Responses = [Task(Without(TaskMembers(), "projectId"))] },
            "request-member-removed" => baseline with { Inputs = [Edit(Without(EditMembers(), "dueDate"))] },
            "frame-type-removed" => baseline with { Frames = [] },
            "frame-member-removed" => baseline with { Frames = [Welcome(Without(WelcomeMembers(), "role")), Join(JoinMembers())] },
            "response-member-renamed" => baseline with { Responses = [Task(Replaced(TaskMembers(), "title", member => member with { Name = "name" }))] },
            "request-member-renamed" => baseline with { Inputs = [Edit(Replaced(EditMembers(), "title", member => member with { Name = "heading" }))] },
            "frame-member-renamed" => baseline with { Frames = [Welcome(Replaced(WelcomeMembers(), "role", member => member with { Name = "part" })), Join(JoinMembers())] },
            "response-member-retyped" => baseline with { Responses = [Task(Replaced(TaskMembers(), "title", member => member with { JsonType = "integer" }))] },
            "response-member-reformatted" => baseline with { Responses = [Task(Replaced(TaskMembers(), "dueDate", member => member with { Format = "date" }))] },
            "response-member-now-nullable" => baseline with { Responses = [Task(Replaced(TaskMembers(), "title", member => member with { Nullable = true }))] },
            "frame-member-retyped" => baseline with { Frames = [Welcome(Replaced(WelcomeMembers(), "role", member => member with { JsonType = "integer" })), Join(JoinMembers())] },
            "request-member-now-required" => baseline with { Inputs = [Edit(Replaced(EditMembers(), "title", member => member with { Required = true }))] },
            "request-member-no-longer-nullable" => baseline with { Inputs = [Edit(Replaced(EditMembers(), "dueDate", member => member with { Nullable = false }))] },
            "required-request-member-added" => baseline with { Inputs = [Edit(EditMembers().Append(Member("labelIds", "array", required: true)))] },
            "limit-lowered" => baseline with { Limits = [new SnapshotLimit("TaskTitle.MaxLength", 100)] },
            "vocabulary-value-removed" => baseline with { Vocabularies = [new SnapshotVocabulary("ListSorts", ["status", "title"])] },
            "query-parameter-removed" => baseline with { Routes = [Route("GET", ProjectsRoute, "token"), Route("GET", ListRoute, "token", "sort")] },
            "route-now-session-only" => baseline with { Routes = [Route("GET", ProjectsRoute, "session-only"), Route("GET", ListRoute, "token", "cursor", "sort")] },
            "inbound-frame-required-member-added" => baseline with { Frames = [Welcome(WelcomeMembers()), Join(JoinMembers().Append(Member("version", "integer", required: true)))] },
            "inbound-frame-member-no-longer-nullable" => baseline with { Frames = [Welcome(WelcomeMembers()), Join(Replaced(JoinMembers(), "replicaId", member => member with { Nullable = false }))] },
            "request-type-member-removed" => baseline with { InputShapes = [Destination(Without(DestinationMembers(), "projectId"))] },
            "request-type-member-now-required" => baseline with { InputShapes = [Destination(Replaced(DestinationMembers(), "destinationStatusId", member => member with { Required = true }))] },
            _ => null,
        };
    }

    private static ContractSnapshot? Growth(string shape)
    {
        var baseline = Baseline();

        return shape switch
        {
            "unchanged" => baseline,
            "route-added" => baseline with { Routes = [.. baseline.Routes, Route("GET", "/api/v1/spaces/{spaceId:guid}/labels", "token")] },
            "response-type-added" => baseline with { Responses = [.. baseline.Responses, new SnapshotShape("LabelResponse", [Member("id", "string", "uuid")])] },
            "response-member-added" => baseline with { Responses = [Task(TaskMembers().Append(Member("archived", "boolean")))] },
            "optional-request-member-added" => baseline with { Inputs = [Edit(EditMembers().Append(Member("labelIds", "array")))] },
            "request-member-now-optional" => baseline with { Inputs = [Edit(Replaced(EditMembers(), "statusId", member => member with { Required = false }))] },
            "request-member-now-nullable" => baseline with { Inputs = [Edit(Replaced(EditMembers(), "title", member => member with { Nullable = true }))] },
            "limit-widened" => baseline with { Limits = [new SnapshotLimit("TaskTitle.MaxLength", 400)] },
            "vocabulary-value-added" => baseline with { Vocabularies = [new SnapshotVocabulary("ListSorts", ["created", "due-date", "status", "title"])] },
            "query-parameter-added" => baseline with { Routes = [Route("GET", ProjectsRoute, "token", "cursor"), Route("GET", ListRoute, "token", "cursor", "sort")] },
            "nullable-response-member-now-never-null" => baseline with { Responses = [Task(Replaced(TaskMembers(), "assigneeMembershipId", member => member with { Nullable = false }))] },
            "frame-member-added" => baseline with { Frames = [Welcome(WelcomeMembers().Append(Member("server", "string"))), Join(JoinMembers())] },
            "frame-type-added" => baseline with { Frames = [.. baseline.Frames, new SnapshotShape("pong", [Member("type", "string")])] },
            "outbound-frame-required-member-added" => baseline with { Frames = [Welcome(WelcomeMembers().Append(Member("server", "string", required: true))), Join(JoinMembers())] },
            "inbound-frame-member-now-nullable" => baseline with { Frames = [Welcome(WelcomeMembers()), Join(Replaced(JoinMembers(), "taskId", member => member with { Nullable = true }))] },
            "request-type-optional-member-added" => baseline with { InputShapes = [Destination(DestinationMembers().Append(Member("note", "string")))] },
            _ => null,
        };
    }

    // The title starts optional, so "now required" is a change; the Status starts required, so "now optional" is one.
    private static IEnumerable<SnapshotMember> EditMembers() =>
    [
        Member("dueDate", "string", "date-time", nullable: true),
        Member("statusId", "string", "uuid", required: true),
        Member("title", "string"),
    ];

    private static IEnumerable<SnapshotMember> TaskMembers() =>
    [
        Member("assigneeMembershipId", "string", "uuid", nullable: true),
        Member("dueDate", "string", "date-time", nullable: true),
        Member("id", "string", "uuid"),
        Member("positionKey", "string"),
        Member("projectId", "string", "uuid"),
        Member("title", "string"),
    ];

    private static IEnumerable<SnapshotMember> WelcomeMembers() =>
    [
        Member("protocol", "string"),
        Member("role", "string"),
        Member("type", "string"),
    ];

    // A frame the client sends: the replica starts nullable, so "no longer nullable" is a change.
    private static IEnumerable<SnapshotMember> JoinMembers() =>
    [
        Member("replicaId", "string", "uuid", nullable: true),
        Member("taskId", "string", "uuid", required: true),
        Member("type", "string"),
    ];

    private static IEnumerable<SnapshotMember> DestinationMembers() =>
    [
        Member("destinationStatusId", "string", "uuid", nullable: true),
        Member("projectId", "string", "uuid", required: true),
    ];

    private static SnapshotRoute Route(string method, string pattern, string surface, params string[] query) => new(method, pattern, surface, query);

    private static SnapshotShape Task(IEnumerable<SnapshotMember> members) => new("TaskResponse", [.. members]);

    private static SnapshotShape Welcome(IEnumerable<SnapshotMember> members) => new("welcome", [.. members]);

    private static SnapshotShape Join(IEnumerable<SnapshotMember> members) => new("join", [.. members]);

    private static SnapshotShape Destination(IEnumerable<SnapshotMember> members) => new("SpaceStatusDestinationRequest", [.. members]);

    private static SnapshotInput Edit(IEnumerable<SnapshotMember> members) => new("PATCH", TaskRoute, [.. members]);

    private static SnapshotMember Member(string name, string jsonType, string? format = null, bool nullable = false, bool required = false) =>
        new(name, jsonType, format, nullable, required);

    private static IEnumerable<SnapshotMember> Without(IEnumerable<SnapshotMember> members, string name) =>
        members.Where(member => member.Name != name);

    private static IEnumerable<SnapshotMember> Replaced(IEnumerable<SnapshotMember> members, string name, Func<SnapshotMember, SnapshotMember> change) =>
        members.Select(member => member.Name == name ? change(member) : member);
}
