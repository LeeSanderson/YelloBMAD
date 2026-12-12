using System.Reflection;
using System.Text.Json;
using Xunit;
using Yello.Contracts.Sync;

namespace Yello.Tests.Architecture;

/// <summary>
/// The contract reconciliation adds to the channel: a <c>join</c> may offer the identity and version the editor already
/// holds, and an outbound <c>tasks-changed</c> names the Tasks whose Board-visible fields changed, by id and nothing else.
/// Both are additive under <c>yello.sync.v1</c>.
/// </summary>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
public sealed class ReconnectionContractGateTests
{
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    private static readonly Guid Task = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid Held = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// <c>tasks-changed</c> is declared, is outbound only (no route is equivalent to it, so it is not catalogued), and
    /// serialises with the web defaults both ends use to exactly <c>{ taskIds, type }</c>. Its only members are
    /// <c>TaskIds</c>, a collection of <see cref="Guid"/>, and <c>Type</c>: no title, field, author or Project can travel in it.
    /// </summary>
    [Fact]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-19")]
    public void Tasks_changed_is_declared_outbound_only_and_carries_Task_ids_and_nothing_else()
    {
        Assert.Equal("tasks-changed", SyncFrameTypes.TasksChanged);
        Assert.Equal(["TaskIds", "Type"], PropertiesOf(typeof(TasksChangedFrame)));
        Assert.True(typeof(IEnumerable<Guid>).IsAssignableFrom(typeof(TasksChangedFrame).GetProperty(nameof(TasksChangedFrame.TaskIds))!.PropertyType), "TaskIds is not a collection of Task ids.");

        var frame = new TasksChangedFrame([Task]);

        Assert.Equal("""{"taskIds":["11111111-1111-1111-1111-111111111111"],"type":"tasks-changed"}""", JsonSerializer.Serialize(frame, WebDefaults));
        Assert.False(SyncFrameCatalogue.Equivalents.ContainsKey(SyncFrameTypes.TasksChanged));
    }

    /// <summary>
    /// A <c>join</c> may carry <c>replicaId</c> and <c>version</c>, and both are optional: a bare join holds neither, and a
    /// rejoin's wire shape reads back into the frame with both.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-8")]
    public void A_join_may_offer_the_held_identity_and_version_and_both_are_optional()
    {
        var bare = new JoinFrame(Task);

        Assert.Null(bare.ReplicaId);
        Assert.Null(bare.Version);
        Assert.Equal("""{"taskId":"11111111-1111-1111-1111-111111111111","type":"join"}""", JsonSerializer.Serialize(bare, WebDefaults));

        var rejoin = JsonSerializer.Deserialize<JoinFrame>(
            """{"type":"join","taskId":"11111111-1111-1111-1111-111111111111","replicaId":"33333333-3333-3333-3333-333333333333","version":"AQID"}""",
            WebDefaults)!;

        Assert.Equal(Task, rejoin.TaskId);
        Assert.Equal(Held, rejoin.ReplicaId);
        Assert.Equal(new byte[] { 1, 2, 3 }, rejoin.Version?.ToArray());
    }

    private static List<string> PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Where(property => property != "EqualityContract").Order(StringComparer.Ordinal)];
}
