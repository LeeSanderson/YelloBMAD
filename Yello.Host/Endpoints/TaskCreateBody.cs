using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Yello.Contracts;
using Yello.Contracts.Tasks;

namespace Yello.Host.Endpoints;

/// <summary>
/// Reads a Task creation's body inside the endpoint, after the pipeline has run.
/// </summary>
/// <remarks>
/// Read as a document first, so a position member is seen and refused; then bound with the options the framework's own
/// binding uses, so every other member reads exactly as a bound body would.
/// </remarks>
internal static class TaskCreateBody
{
    /// <summary>
    /// Reads the request, or the refusal that answers a body naming a position.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The bound request (<c>null</c> for a body that is not one), or a refusal.</returns>
    internal static async Task<(CreateTaskRequest? Request, IResult? Refusal)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (await JsonRequestBody.ReadAsync(request, typeof(JsonElement), cancellationToken).ConfigureAwait(false) is not JsonElement root)
        {
            return (null, null);
        }

        if (TaskPositionMembers.AnyIn(root, TaskPositionMembers.All))
        {
            return (null, PositionRefused());
        }

        var options = request.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        try
        {
            return (root.Deserialize<CreateTaskRequest>(options), null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static IResult PositionRefused() =>
        Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            type: ProblemTypes.InvalidTaskEdit,
            title: "A new Task names its title; the server places it at the end of its column.");
}
