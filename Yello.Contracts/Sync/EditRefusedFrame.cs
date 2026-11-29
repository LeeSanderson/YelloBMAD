namespace Yello.Contracts.Sync;

/// <summary>
/// <c>edit-refused { taskId, problem, bound, limit }</c>: an editing lease refused at a bound. Read access is unaffected and
/// the connection stays.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="Problem">The problem type, as the REST bound refusal carries it.</param>
/// <param name="Bound">The bound's stable code.</param>
/// <param name="Limit">The bound's limit.</param>
public sealed record EditRefusedFrame(Guid TaskId, string Problem, string Bound, int Limit)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.EditRefused;
}
