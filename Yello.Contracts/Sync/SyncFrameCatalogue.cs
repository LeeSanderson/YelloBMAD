using System.Collections.Frozen;
using Yello.Contracts.Tasks;

namespace Yello.Contracts.Sync;

/// <summary>
/// For each inbound frame that reads or writes Space data, the REST request it is equivalent to: the route template and the
/// method. The isolation suites read it to decide which rows run a real socket and which assert that no frame reaches their
/// request.
/// </summary>
/// <remarks>
/// A new frame type that reaches Space data must be added here, or a row on its request would assert nothing reaches it
/// while something does. The method matters because one template carries several requests: <c>present</c> reads a Task as
/// <c>GET</c> on the Task's route does, and reaches nothing the <c>PATCH</c> or <c>DELETE</c> on the same route does.
/// </remarks>
public static class SyncFrameCatalogue
{
    /// <summary>
    /// The inbound frame type, mapped to the route template it is equivalent to.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Equivalents { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SyncFrameTypes.Join] = TaskRoutes.DescriptionState,
        [SyncFrameTypes.Changes] = TaskRoutes.DescriptionChanges,
        [SyncFrameTypes.Present] = TaskRoutes.Task,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The inbound frame type, mapped to the HTTP method of the request it is equivalent to.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Methods { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SyncFrameTypes.Join] = "GET",
        [SyncFrameTypes.Changes] = "POST",
        [SyncFrameTypes.Present] = "GET",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Whether a frame is equivalent to the request <paramref name="method"/> <paramref name="route"/>.
    /// </summary>
    /// <param name="method">The request's HTTP method.</param>
    /// <param name="route">The request's route template.</param>
    /// <returns>Whether any frame reaches it.</returns>
    public static bool Reaches(string method, string route) =>
        Equivalents.Any(pair => string.Equals(pair.Value, route, StringComparison.Ordinal)
            && string.Equals(Methods[pair.Key], method, StringComparison.OrdinalIgnoreCase));
}
