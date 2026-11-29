namespace Yello.Tests.Shared;

/// <summary>
/// Groups of <see cref="IsolationSurface"/> members.
/// </summary>
public static class IsolationSurfaces
{
    /// <summary>
    /// The surfaces that send HTTP requests: the Session and the Token. A loop that sends a request on every surface loops
    /// over these; the channel sends frames.
    /// </summary>
    public static IReadOnlyList<IsolationSurface> Http { get; } = [IsolationSurface.Session, IsolationSurface.ApiToken];
}
