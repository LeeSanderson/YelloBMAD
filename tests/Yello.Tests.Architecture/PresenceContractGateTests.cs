using System.Reflection;
using System.Text.Json;
using Xunit;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;

namespace Yello.Tests.Architecture;

/// <summary>
/// The contract Presence adds to the channel: <c>present</c> and <c>absent</c> in, <c>presence</c> out, each carrying the
/// Task and, outbound, MembershipIds only. A MembershipId is scoped to one Space, so nothing in these frames can correlate an
/// Account across Spaces, and no name, email or AccountId has a member to travel in.
/// </summary>
/// <remarks>
/// <b>Reflection until the members exist.</b> The frame records and the <c>SyncFrameTypes</c> values are read by name, so this
/// file compiles before the contract declares them. The dev phase replaces each lookup with a direct reference.
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
public sealed class PresenceContractGateTests
{
    private const string SyncNamespace = "Yello.Contracts.Sync";

    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    private static readonly Guid Task = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid Someone = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>
    /// The three types are declared, and each frame serialises, with the web defaults both ends use, to exactly its locked
    /// shape: <c>{ taskId, type }</c> for <c>present</c> and <c>absent</c>, <c>{ others, taskId, type }</c> for
    /// <c>presence</c>, <c>others</c> an array of ids.
    /// </summary>
    [Fact(Skip = "red: AC1, AC3 - the Presence frames are not declared yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-19")]
    public void The_presence_frames_are_declared_and_serialise_to_their_locked_shapes()
    {
        Assert.Equal("present", FrameType("Present"));
        Assert.Equal("absent", FrameType("Absent"));
        Assert.Equal("presence", FrameType("Presence"));

        Assert.Equal(
            """{"taskId":"11111111-1111-1111-1111-111111111111","type":"present"}""",
            Serialise(Frame("PresentFrame", Task)));
        Assert.Equal(
            """{"taskId":"11111111-1111-1111-1111-111111111111","type":"absent"}""",
            Serialise(Frame("AbsentFrame", Task)));

        using var presence = JsonDocument.Parse(Serialise(Frame("PresenceFrame", Task, new[] { Someone })));

        Assert.Equal(["others", "taskId", "type"], presence.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal("presence", presence.RootElement.GetProperty("type").GetString());
        Assert.Equal([Someone], presence.RootElement.GetProperty("others").EnumerateArray().Select(item => item.GetGuid()));
    }

    /// <summary>
    /// No Presence frame has a member that could carry a name, an email address or an AccountId: the public properties are
    /// <c>TaskId</c> and <c>Type</c>, and on <c>presence</c> also <c>Others</c>, a collection of <see cref="Guid"/>.
    /// </summary>
    [Fact(Skip = "red: AC3 - the Presence frames are not declared yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "UX-DR34")]
    [Trait("Requirement", "AD-19")]
    public void No_presence_frame_has_a_member_for_a_name_an_email_or_an_AccountId()
    {
        Assert.Equal(["TaskId", "Type"], PropertiesOf("PresentFrame"));
        Assert.Equal(["TaskId", "Type"], PropertiesOf("AbsentFrame"));
        Assert.Equal(["Others", "TaskId", "Type"], PropertiesOf("PresenceFrame"));

        var others = TypeOf("PresenceFrame").GetProperty("Others")!.PropertyType;

        Assert.True(typeof(IEnumerable<Guid>).IsAssignableFrom(others), $"Others is {others}, not a collection of MembershipIds.");
    }

    /// <summary>
    /// The catalogue maps <c>present</c> to the Task's own read, which is what it reaches (the Task exists in the lease's
    /// Space), so the isolation suites run it over a socket; <c>absent</c> reaches no Space data and is not catalogued.
    /// </summary>
    [Fact(Skip = "red: AC1, AC3 - present is not catalogued yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "FR-34")]
    public void Present_is_equivalent_to_the_Task_read_and_absent_reaches_no_Space_data()
    {
        Assert.Equal(TaskRoutes.Task, SyncFrameCatalogue.Equivalents[FrameType("Present")]);
        Assert.False(SyncFrameCatalogue.Equivalents.ContainsKey(FrameType("Absent")));
    }

    private static string Serialise(object frame) => JsonSerializer.Serialize(frame, frame.GetType(), WebDefaults);

    private static string FrameType(string name) =>
        typeof(SyncFrameTypes).GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string
        ?? throw new InvalidOperationException($"SyncFrameTypes declares no {name} yet.");

    private static Type TypeOf(string name) =>
        typeof(SyncFrameTypes).Assembly.GetType($"{SyncNamespace}.{name}")
        ?? throw new InvalidOperationException($"{SyncNamespace} declares no {name} yet.");

    private static object Frame(string name, params object[] arguments) =>
        Activator.CreateInstance(TypeOf(name), arguments) ?? throw new InvalidOperationException($"{name} could not be made.");

    private static List<string> PropertiesOf(string name) =>
        [.. TypeOf(name).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Where(property => property != "EqualityContract").Order(StringComparer.Ordinal)];
}
