using System.Text.Json.Serialization;

namespace Yello.Contracts.Sync;

/// <summary>
/// <c>refused { taskId, problem }</c>: a frame refused; nothing was applied and the connection stays.
/// </summary>
/// <param name="TaskId">The Task the refused frame named, when it named one.</param>
/// <param name="Problem">The problem type.</param>
public sealed record RefusedFrame(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TaskId,
    string Problem)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Refused;
}
