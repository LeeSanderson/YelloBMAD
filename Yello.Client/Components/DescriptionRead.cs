using System.Net.Http.Json;
using System.Text.Json;
using Yello.Contracts.Tasks;

namespace Yello.Client.Components;

/// <summary>
/// Reads a Task's description projection over REST, for a Role that reads it and for an editor waiting to join.
/// </summary>
internal static class DescriptionRead
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads the projection.
    /// </summary>
    /// <param name="http">The API client.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>
    /// The text, when it was read; <c>Failed</c> when the read failed without the Space being left - a refusal, a server
    /// failure, a network failure or an answer that could not be read.
    /// </returns>
    internal static async Task<(string? Text, bool Failed)> ReadAsync(HttpClient http, Guid spaceId, Guid taskId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(TaskRoutes.DescriptionOf(spaceId, taskId), UriKind.Relative), cancellationToken);

            return response.IsSuccessStatusCode
                && await response.Content.ReadFromJsonAsync<TaskDescriptionResponse>(JsonOptions, cancellationToken) is { } read
                ? (read.Text, false)
                : (null, true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The Space was left: nothing is shown for it.
            return (null, false);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or OperationCanceledException)
        {
            // A cancellation the Space did not ask for is the client's timeout.
            return (null, true);
        }
    }
}
