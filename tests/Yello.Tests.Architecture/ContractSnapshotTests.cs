using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Domain.Tasks;

namespace Yello.Tests.Architecture;

/// <summary>
/// Each served version's committed snapshot: compatible with the code, current, not vacuous and stable across machines;
/// and the accepted-input part read from the readers the Host actually runs, not only from the request records.
/// </summary>
/// <remarks>
/// <para>
/// <b>The route part is not here.</b> It needs the real Host's endpoint table, which <c>HostRouteTable</c> reads in
/// <c>Yello.Tests.Isolation</c> with no database; its comparison sits beside the route gates there.
/// </para>
/// <para>
/// <b>Parameterised by the catalogue</b>, so a second served version is checked against its own file with no change here.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "FR-37")]
[Trait("Requirement", "AD-19")]
[Trait("Requirement", "C-1")]
public sealed partial class ContractSnapshotTests
{
    /// <summary>
    /// The readers the Host runs on a document body, each with the request record it reads, where one exists.
    /// </summary>
    private static readonly (string Reader, Type Record)[] DocumentReaders =
    [
        ("Yello.Host.Endpoints.TaskEditBody", typeof(EditTaskRequest)),
        ("Yello.Host.Endpoints.TaskMoveBody", typeof(MoveTaskRequest)),
        ("Yello.Host.Endpoints.TaskProjectMoveBody", typeof(MoveTaskToProjectRequest)),
        ("Yello.Host.Endpoints.TaskDescriptionBody", typeof(TaskDescriptionChangesRequest)),
        ("Yello.Host.Endpoints.TaskAssigneeEndpoints", typeof(AssignTaskRequest)),
        ("Yello.Host.Endpoints.OwnershipOfferBody", typeof(Yello.Contracts.Spaces.OfferOwnershipRequest)),
    ];

    /// <summary>
    /// The schema exporter in the shared framework, with the web defaults, tells a nullable member from a non-nullable one
    /// by the contract's annotations, sees the <c>init</c> members that are not constructor parameters, and names the
    /// formats the snapshot records. Everything the response part of the snapshot says rests on this.
    /// </summary>
    [Fact]
    public void The_schema_exporter_reads_nullability_formats_and_init_members_from_the_contract_records()
    {
        var properties = PropertiesOf(typeof(TaskResponse));

        Assert.Equal(
            ["assigneeMembershipId", "createdAt", "dueDate", "id", "labelIds", "positionKey", "projectId", "statusId", "title"],
            properties.Select(property => property.Key).Order(StringComparer.Ordinal));

        Assert.False(CanBeNull(properties["title"]), "TaskResponse.title exports as nullable.");
        Assert.False(CanBeNull(properties["projectId"]), "TaskResponse.projectId exports as nullable.");
        Assert.True(CanBeNull(properties["dueDate"]), "TaskResponse.dueDate exports as not nullable.");
        Assert.True(CanBeNull(properties["assigneeMembershipId"]), "TaskResponse.assigneeMembershipId exports as not nullable.");

        Assert.Equal("uuid", properties["id"]?["format"]?.GetValue<string>());
        Assert.Equal("date-time", properties["createdAt"]?["format"]?.GetValue<string>());
        Assert.Contains("array", TypesOf(properties["labelIds"]));
    }

    /// <summary>
    /// The code's contract of every served version is compatible with its committed snapshot: nothing removed, renamed,
    /// retyped or narrowed.
    /// </summary>
    [Fact]
    public void Every_served_versions_committed_snapshot_is_compatible_with_the_code()
    {
        foreach (var version in ServedVersions())
        {
            Assert.True(ContractSnapshots.FileOf(version).Exists, $"v{version} is served and has no committed snapshot.");

            var breaks = ContractCompatibility.Breaks(ContractSnapshots.Read(version), ContractSnapshots.Generate(version));

            Assert.True(
                breaks.Count == 0,
                $"v{version} is live; a breaking change needs a new version, never a regenerated snapshot:{Environment.NewLine}"
                    + string.Join(Environment.NewLine, breaks.Select(found => $"{found.Kind}: {found.Message}")));
        }
    }

    /// <summary>
    /// Every served version's committed snapshot already holds the code's growth, so an added member is protected from the
    /// change that adds it. The message names the re-baseline command.
    /// </summary>
    [Fact]
    public void Every_served_versions_committed_snapshot_is_current()
    {
        foreach (var version in ServedVersions())
        {
            if (ContractSnapshots.RebaselineRequested)
            {
                ContractSnapshots.WriteRebaseline(version);
            }

            Assert.True(ContractSnapshots.FileOf(version).Exists, $"v{version} is served and has no committed snapshot. Generate it with: {ContractSnapshots.RebaselineCommand}");

            var committed = File.ReadAllText(ContractSnapshots.FileOf(version).FullName);
            var generated = ContractSnapshots.Serialise(ContractSnapshots.Generate(version));

            Assert.True(
                string.Equals(committed, generated, StringComparison.Ordinal),
                $"v{version}'s snapshot does not hold the code's contract. If the difference is growth, run: {ContractSnapshots.RebaselineCommand}");
        }
    }

    /// <summary>
    /// The <c>v1</c> snapshot is about something: <c>TaskResponse</c> with its <c>positionKey</c>, <c>ProblemResponse</c>,
    /// the title limit read from its source, a closed vocabulary, write inputs, and every one of the frame types.
    /// </summary>
    [Fact]
    public void The_v1_snapshot_is_not_vacuous()
    {
        var snapshot = ContractSnapshots.Read(1);

        var task = Assert.Single(snapshot.Responses, shape => shape.Name == nameof(TaskResponse));
        Assert.Contains(task.Members, member => member.Name == "positionKey");
        Assert.Contains(snapshot.Responses, shape => shape.Name == nameof(Yello.Contracts.ProblemResponse));
        Assert.Contains(snapshot.Limits, limit => limit.Name == "TaskTitle.MaxLength" && limit.Maximum == TaskTitle.MaxLength);
        Assert.Contains(snapshot.Vocabularies, vocabulary => vocabulary.Name == nameof(Yello.Contracts.Lists.ListSorts) && vocabulary.Values.Count > 0);
        Assert.NotEmpty(snapshot.Inputs);
        Assert.Equal(FrameTypes(), snapshot.Frames.Select(frame => frame.Name).Order(StringComparer.Ordinal));
        Assert.Subset(snapshot.Frames.Select(frame => frame.Name).ToHashSet(StringComparer.Ordinal), ContractCompatibility.InboundFrames.ToHashSet(StringComparer.Ordinal));
        Assert.Contains(snapshot.InputShapes ?? [], shape => shape.Name == nameof(Yello.Contracts.Spaces.SpaceStatusDestinationRequest) && shape.Members.Count > 0);
    }

    /// <summary>
    /// The real catalogue holds the version rules against every version that has a committed snapshot: a published
    /// version cannot leave the catalogue without a withdrawn entry, and no version is withdrawn before its sunset.
    /// </summary>
    [Fact]
    public void The_catalogue_holds_the_version_rules_against_every_published_snapshot()
    {
        var published = ContractSnapshots.Published();

        Assert.Contains(1, published);
        Assert.Equal([], ApiVersions.ProblemsIn(ApiVersions.All, published));
        Assert.Equal([], ApiVersions.ProblemsOn(ApiVersions.All, DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Each committed file is sorted by ordinal comparison, ends lines with <c>\n</c> only, and holds nothing that varies by
    /// machine or run, so a Linux CI agent and a Windows machine agree on it byte for byte.
    /// </summary>
    [Fact]
    public void Every_committed_snapshot_is_sorted_with_LF_line_endings_and_no_machine_paths()
    {
        foreach (var version in ServedVersions())
        {
            var text = File.ReadAllText(ContractSnapshots.FileOf(version).FullName);

            Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
            Assert.DoesNotContain(RepositoryLayout.Root.FullName.Replace('\\', '/'), text.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ContractSnapshots.Serialise(ContractSnapshots.Read(version)), text);
        }
    }

    /// <summary>
    /// Each document reader declares the members it accepts as data, and they equal its request record's JSON members:
    /// the snapshot's input part reads the declaration, so a reader that stops accepting a member drops it from the
    /// snapshot and the compatibility rule fails it.
    /// </summary>
    [Fact]
    public void Every_document_readers_declared_members_equal_its_request_records_members()
    {
        var disagreements = new List<string>();

        foreach (var (reader, record) in DocumentReaders)
        {
            var declared = AcceptedMembersOf(reader).Order(StringComparer.Ordinal).ToList();
            var recorded = PropertiesOf(record).Select(property => property.Key).Order(StringComparer.Ordinal).ToList();

            if (!declared.SequenceEqual(recorded, StringComparer.Ordinal))
            {
                disagreements.Add($"{reader} accepts [{string.Join(", ", declared)}]; {record.Name} states [{string.Join(", ", recorded)}]");
            }
        }

        Assert.True(disagreements.Count == 0, string.Join(Environment.NewLine, disagreements));
    }

    private static JsonObject PropertiesOf(Type type)
    {
        var schema = JsonSchemaExporter.GetJsonSchemaAsNode(
            JsonSerializerOptions.Web,
            type,
            new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true });

        return schema["properties"]?.AsObject() ?? throw new InvalidOperationException($"{type.Name} exports no properties.");
    }

    private static List<string> TypesOf(JsonNode? property) => property?["type"] switch
    {
        JsonArray types => [.. types.Select(type => type?.GetValue<string>() ?? string.Empty)],
        JsonValue type => [type.GetValue<string>()],
        _ => [],
    };

    private static bool CanBeNull(JsonNode? property) => TypesOf(property).Contains("null");

    private static List<string> FrameTypes() =>
    [
        .. typeof(SyncFrameTypes).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.GetValue(null) as string ?? string.Empty)
            .Order(StringComparer.Ordinal),
    ];

    private static List<int> ServedVersions() => [.. ApiVersions.Served.Select(version => version.Number)];

    private static IEnumerable<string> AcceptedMembersOf(string reader)
    {
        var type = ProductionAssemblies.Host.GetType(reader, throwOnError: true)!;
        var declaration = type.GetProperty("AcceptedMembers", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{reader} declares no accepted members.");

        return declaration.GetValue(null) as IEnumerable<string> ?? throw new InvalidOperationException($"{reader}'s accepted members are not names.");
    }
}
