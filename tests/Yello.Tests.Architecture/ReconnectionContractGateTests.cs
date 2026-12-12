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
/// <remarks>
/// The new members are found by reflection so the scaffolds compile before they exist; activation replaces each lookup with
/// a direct reference.
/// </remarks>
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
    [Fact(Skip = "red: AC8 - SyncFrameTypes declares no TasksChanged and the contract has no TasksChangedFrame")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-19")]
    public void Tasks_changed_is_declared_outbound_only_and_carries_Task_ids_and_nothing_else()
    {
        var declared = typeof(SyncFrameTypes).GetProperty("TasksChanged", BindingFlags.Public | BindingFlags.Static);

        Assert.True(declared is not null, "SyncFrameTypes declares no TasksChanged yet.");
        Assert.Equal("tasks-changed", declared.GetValue(null));

        var frameType = typeof(SyncFrameTypes).Assembly.GetType("Yello.Contracts.Sync.TasksChangedFrame");

        Assert.True(frameType is not null, "Yello.Contracts.Sync declares no TasksChangedFrame yet.");
        Assert.Equal(["TaskIds", "Type"], PropertiesOf(frameType));
        Assert.True(typeof(IEnumerable<Guid>).IsAssignableFrom(frameType.GetProperty("TaskIds")!.PropertyType), "TaskIds is not a collection of Task ids.");

        var frame = Activator.CreateInstance(frameType, new object[] { new[] { Task } })!;

        Assert.Equal("""{"taskIds":["11111111-1111-1111-1111-111111111111"],"type":"tasks-changed"}""", JsonSerializer.Serialize(frame, frameType, WebDefaults));
        Assert.False(SyncFrameCatalogue.Equivalents.ContainsKey("tasks-changed"));
    }

    /// <summary>
    /// A <c>join</c> may carry <c>replicaId</c> and <c>version</c>, and both are optional: a bare join holds neither, and a
    /// rejoin's wire shape reads back into the frame with both.
    /// </summary>
    [Fact(Skip = "red: AC4 - JoinFrame carries no replicaId or version")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-8")]
    public void A_join_may_offer_the_held_identity_and_version_and_both_are_optional()
    {
        var replicaId = typeof(JoinFrame).GetProperty("ReplicaId", BindingFlags.Public | BindingFlags.Instance);
        var version = typeof(JoinFrame).GetProperty("Version", BindingFlags.Public | BindingFlags.Instance);

        Assert.True(replicaId is not null, "JoinFrame declares no ReplicaId yet.");
        Assert.True(version is not null, "JoinFrame declares no Version yet.");
        Assert.Equal(typeof(Guid?), replicaId.PropertyType);

        var bare = new JoinFrame(Task);

        Assert.Null(replicaId.GetValue(bare));
        Assert.True(IsAbsent(version.GetValue(bare)), "A bare join carries a version.");

        var rejoin = JsonSerializer.Deserialize<JoinFrame>(
            """{"type":"join","taskId":"11111111-1111-1111-1111-111111111111","replicaId":"33333333-3333-3333-3333-333333333333","version":"AQID"}""",
            WebDefaults)!;

        Assert.Equal(Task, rejoin.TaskId);
        Assert.Equal(Held, replicaId.GetValue(rejoin));
        Assert.False(IsAbsent(version.GetValue(rejoin)), "The rejoin's version did not read back.");
    }

    private static bool IsAbsent(object? value) => value switch
    {
        null => true,
        byte[] bytes => bytes.Length == 0,
        ReadOnlyMemory<byte> memory => memory.IsEmpty,
        _ => false,
    };

    private static List<string> PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Where(property => property != "EqualityContract").Order(StringComparer.Ordinal)];
}
