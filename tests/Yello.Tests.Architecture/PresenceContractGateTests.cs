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
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
public sealed class PresenceContractGateTests
{
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    private static readonly Guid Task = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid Someone = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>
    /// The three types are declared, and each frame serialises, with the web defaults both ends use, to exactly its locked
    /// shape: <c>{ taskId, type }</c> for <c>present</c> and <c>absent</c>, <c>{ others, taskId, type }</c> for
    /// <c>presence</c>, <c>others</c> an array of ids.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-19")]
    public void The_presence_frames_are_declared_and_serialise_to_their_locked_shapes()
    {
        Assert.Equal("present", SyncFrameTypes.Present);
        Assert.Equal("absent", SyncFrameTypes.Absent);
        Assert.Equal("presence", SyncFrameTypes.Presence);

        Assert.Equal(
            """{"taskId":"11111111-1111-1111-1111-111111111111","type":"present"}""",
            Serialise(new PresentFrame(Task)));
        Assert.Equal(
            """{"taskId":"11111111-1111-1111-1111-111111111111","type":"absent"}""",
            Serialise(new AbsentFrame(Task)));

        using var presence = JsonDocument.Parse(Serialise(new PresenceFrame(Task, [Someone])));

        Assert.Equal(["others", "taskId", "type"], presence.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal("presence", presence.RootElement.GetProperty("type").GetString());
        Assert.Equal([Someone], presence.RootElement.GetProperty("others").EnumerateArray().Select(item => item.GetGuid()));
    }

    /// <summary>
    /// No Presence frame has a member that could carry a name, an email address or an AccountId: the public properties are
    /// <c>TaskId</c> and <c>Type</c>, and on <c>presence</c> also <c>Others</c>, a collection of <see cref="Guid"/>.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "UX-DR34")]
    [Trait("Requirement", "AD-19")]
    public void No_presence_frame_has_a_member_for_a_name_an_email_or_an_AccountId()
    {
        Assert.Equal(["TaskId", "Type"], PropertiesOf(typeof(PresentFrame)));
        Assert.Equal(["TaskId", "Type"], PropertiesOf(typeof(AbsentFrame)));
        Assert.Equal(["Others", "TaskId", "Type"], PropertiesOf(typeof(PresenceFrame)));

        var others = typeof(PresenceFrame).GetProperty(nameof(PresenceFrame.Others))!.PropertyType;

        Assert.True(typeof(IEnumerable<Guid>).IsAssignableFrom(others), $"Others is {others}, not a collection of MembershipIds.");
    }

    /// <summary>
    /// The catalogue maps <c>present</c> to the Task's own read - <c>GET</c>, not the edit or the deletion on the same
    /// route - which is what it reaches (the Task exists in the lease's Space), so the isolation suites run it over a socket;
    /// <c>absent</c> reaches no Space data and is not catalogued.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "FR-34")]
    public void Present_is_equivalent_to_the_Task_read_and_absent_reaches_no_Space_data()
    {
        Assert.Equal(TaskRoutes.Task, SyncFrameCatalogue.Equivalents[SyncFrameTypes.Present]);
        Assert.Equal("GET", SyncFrameCatalogue.Methods[SyncFrameTypes.Present]);
        Assert.True(SyncFrameCatalogue.Reaches("GET", TaskRoutes.Task));
        Assert.False(SyncFrameCatalogue.Reaches("PATCH", TaskRoutes.Task));
        Assert.False(SyncFrameCatalogue.Reaches("DELETE", TaskRoutes.Task));
        Assert.False(SyncFrameCatalogue.Equivalents.ContainsKey(SyncFrameTypes.Absent));
        Assert.Equal(SyncFrameCatalogue.Equivalents.Keys.Order(StringComparer.Ordinal), SyncFrameCatalogue.Methods.Keys.Order(StringComparer.Ordinal));
    }

    private static string Serialise(object frame) => JsonSerializer.Serialize(frame, frame.GetType(), WebDefaults);

    private static List<string> PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Where(property => property != "EqualityContract").Order(StringComparer.Ordinal)];
}
