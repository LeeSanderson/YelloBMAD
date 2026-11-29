namespace Yello.Contracts.Sync;

/// <summary>
/// <c>answer { taskId, refused, version, missing }</c>: what a <c>changes</c> batch came to, sent after it committed. The
/// same shape as the REST change route's answer.
/// </summary>
/// <param name="TaskId">The Task.</param>
/// <param name="Refused">The positions, from zero, in the batch as sent, of the changes refused.</param>
/// <param name="Version">The server's encoded version after the batch.</param>
/// <param name="Missing">The encoded changes the editor's version lacks.</param>
public sealed record AnswerFrame(Guid TaskId, IReadOnlyList<int> Refused, ReadOnlyMemory<byte> Version, IReadOnlyList<ReadOnlyMemory<byte>> Missing)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Answer;
}
