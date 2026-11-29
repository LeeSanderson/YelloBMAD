namespace Yello.Contracts.Sync;

/// <summary>
/// <c>ping</c>: the application heartbeat.
/// </summary>
public sealed record PingFrame
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Ping;
}
