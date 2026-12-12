using System.Net;
using Yello.Contracts.Spaces;

namespace Yello.Client.Sync;

/// <summary>
/// The one ordinary read of the active Space made after an upgrade fails before its welcome.
/// </summary>
/// <remarks>
/// A browser's WebSocket cannot read the status an upgrade was refused with, so a removal looks like any failed connection
/// and would be retried until the window ran out and then shown as the reconciliation failure. The Space's own read says
/// which it is: <c>404</c> for access ended, whatever its cause. A <c>401</c> is the handler's, which ends the Session
/// before this returns; anything else says nothing, and the backoff goes on.
/// </remarks>
internal static class SyncProbe
{
    /// <summary>
    /// Reads the active Space once.
    /// </summary>
    /// <param name="http">The client, through the handler that ends the Session on a <c>401</c>.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="cancellationToken">The connection's token.</param>
    /// <returns>What ended, or <see cref="SyncEnding.None"/>.</returns>
    internal static async Task<SyncEnding> ProbeAsync(HttpClient http, Guid spaceId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(SpaceRoutes.ActiveOf(spaceId), UriKind.Relative), cancellationToken).ConfigureAwait(false);

            return response.StatusCode == HttpStatusCode.NotFound ? SyncEnding.AccessEnded : SyncEnding.None;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return SyncEnding.None;
        }
    }
}
