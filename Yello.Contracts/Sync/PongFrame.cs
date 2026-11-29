namespace Yello.Contracts.Sync;

/// <summary>
/// <c>pong</c>: the answer to <c>ping</c>, from memory.
/// </summary>
public sealed record PongFrame
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Pong;
}
