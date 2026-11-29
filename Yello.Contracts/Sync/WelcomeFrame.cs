namespace Yello.Contracts.Sync;

/// <summary>
/// <c>welcome { protocol, role }</c>: the first frame on every connection. It grants nothing; it reports the Role the lease
/// carries, because a browser cannot read the upgrade's headers.
/// </summary>
/// <param name="Protocol">The subprotocol.</param>
/// <param name="Role">The lease's Role, as its stable code.</param>
public sealed record WelcomeFrame(string Protocol, string Role)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.Welcome;
}
