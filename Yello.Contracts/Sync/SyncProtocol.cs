namespace Yello.Contracts.Sync;

/// <summary>
/// The sync channel's route and WebSocket subprotocol.
/// </summary>
/// <remarks>
/// <b>Versioned alongside the API</b>: the subprotocol's number is the API's path version, so a frame shape changes only
/// with a new subprotocol, and an upgrade offering none the server speaks is refused.
/// </remarks>
public static class SyncProtocol
{
    /// <summary>
    /// The one subprotocol the server speaks.
    /// </summary>
    public static string Current => ApiVersions.V1.Subprotocol;
}

/// <summary>
/// The sync channel's route: one WebSocket per tab, under the Space like every Space-scoped route.
/// </summary>
public static class SyncRoutes
{
    /// <summary>
    /// The route template.
    /// </summary>
    public static string Sync => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/sync";

    /// <summary>
    /// One Space's channel.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string SyncOf(Guid spaceId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/sync";
}
