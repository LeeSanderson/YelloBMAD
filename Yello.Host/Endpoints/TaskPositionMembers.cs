using System.Text.Json;

namespace Yello.Host.Endpoints;

/// <summary>
/// The members that would name a Task's place in its column, which only the Board's move may carry.
/// </summary>
/// <remarks>
/// A body that is not the move's and names one is refused, never ignored, so a caller that sends a position learns it was
/// not written. Names match in any letter case, because an exact match would let <c>PositionKey</c> through as an ignored
/// member; they match whole, so a member that merely contains "position" is not one.
/// </remarks>
internal static class TaskPositionMembers
{
    /// <summary>
    /// The position members, in the contract's spelling.
    /// </summary>
    internal static readonly string[] All = ["positionKey", "afterTaskId"];

    /// <summary>
    /// Whether <paramref name="root"/> carries a member named, in any letter case, as one of <paramref name="members"/>.
    /// </summary>
    /// <param name="root">The body's root object.</param>
    /// <param name="members">The member names refused.</param>
    /// <returns><c>true</c> when one is present.</returns>
    internal static bool AnyIn(JsonElement root, IReadOnlyCollection<string> members) =>
        root.ValueKind == JsonValueKind.Object
        && root.EnumerateObject().Any(property => members.Contains(property.Name, StringComparer.OrdinalIgnoreCase));
}
