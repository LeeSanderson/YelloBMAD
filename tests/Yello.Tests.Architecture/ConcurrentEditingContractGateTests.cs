using System.Reflection;
using System.Text.Json;
using Xunit;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;

namespace Yello.Tests.Architecture;

/// <summary>
/// The contract changes concurrent editing makes: a Task's end reaches its editors as a <c>task-deleted</c> frame, per Task
/// and not per connection; and the state an editor bootstraps from moves off the plain read onto its own route, which the
/// channel's <c>join</c> is now equivalent to.
/// </summary>
/// <remarks>
/// The members are reached by name so the cases compile before the contract declares them; once it does, read them directly.
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
public sealed class ConcurrentEditingContractGateTests
{
    private static readonly Assembly Contracts = typeof(SyncFrameTypes).Assembly;

    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// <c>SyncFrameTypes.TaskDeleted</c> is <c>task-deleted</c>, and its frame serialises to <c>{ taskId, type }</c> with
    /// the web defaults both ends use: nothing else, so no title or text travels with it.
    /// </summary>
    [Fact(Skip = "red: AC6 - SyncFrameTypes.TaskDeleted and TaskDeletedFrame do not exist yet")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "FR-23")]
    public void The_task_deleted_frame_is_declared_and_carries_only_the_Task()
    {
        var type = typeof(SyncFrameTypes).GetProperty("TaskDeleted", BindingFlags.Public | BindingFlags.Static);

        Assert.True(type is not null, "SyncFrameTypes declares no TaskDeleted.");
        Assert.Equal("task-deleted", type.GetValue(null));

        var frame = Contracts.GetType("Yello.Contracts.Sync.TaskDeletedFrame");

        Assert.True(frame is not null, "Yello.Contracts.Sync declares no TaskDeletedFrame.");

        var task = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var instance = Activator.CreateInstance(frame, task);

        Assert.Equal(
            """{"taskId":"11111111-1111-1111-1111-111111111111","type":"task-deleted"}""",
            JsonSerializer.Serialize(instance, frame, WebDefaults));
    }

    /// <summary>
    /// The state route is the plain read's path with <c>/state</c>, and the frame catalogue maps <c>join</c> to it, so the
    /// isolation suites run a <c>join</c> as the state read it is equivalent to; <c>changes</c> stays mapped to the change
    /// route.
    /// </summary>
    [Fact(Skip = "red: AC8 - TaskRoutes.DescriptionState does not exist and join still maps to the plain read")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "FR-31")]
    public void Join_is_equivalent_to_the_state_route_and_changes_to_the_change_route()
    {
        var state = typeof(TaskRoutes).GetProperty("DescriptionState", BindingFlags.Public | BindingFlags.Static);

        Assert.True(state is not null, "TaskRoutes declares no DescriptionState.");
        Assert.Equal(TaskRoutes.Description + "/state", state.GetValue(null));
        Assert.Equal(TaskRoutes.Description + "/state", SyncFrameCatalogue.Equivalents[SyncFrameTypes.Join]);
        Assert.Equal(TaskRoutes.DescriptionChanges, SyncFrameCatalogue.Equivalents[SyncFrameTypes.Changes]);
    }
}
