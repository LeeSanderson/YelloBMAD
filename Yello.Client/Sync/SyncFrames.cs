using System.Text.Json;
using Yello.Contracts;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// Reads the server's frames an editor waits for.
/// </summary>
internal static class SyncFrames
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The <c>joined</c> frame, or <c>null</c> when the frame is another.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The frame read.</returns>
    internal static JoinedFrame? Joined(JsonElement frame) =>
        Is(frame, SyncFrameTypes.Joined) ? frame.Deserialize<JoinedFrame>(JsonOptions) : null;

    /// <summary>
    /// The <c>answer</c> frame, or <c>null</c> when the frame is another (a <c>refused</c> one, which refuses the batch).
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The frame read.</returns>
    internal static AnswerFrame? Answered(JsonElement frame) =>
        Is(frame, SyncFrameTypes.Answer) ? frame.Deserialize<AnswerFrame>(JsonOptions) : null;

    /// <summary>
    /// The limit an <c>edit-refused</c> frame states for the editors-per-Task bound, or <c>null</c> for any other frame.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The limit.</returns>
    internal static int? BoundLimit(JsonElement frame) =>
        Is(frame, SyncFrameTypes.EditRefused)
        && frame.Deserialize<EditRefusedFrame>(JsonOptions) is { } refused
        && string.Equals(refused.Problem, ProblemTypes.BoundReached, StringComparison.Ordinal)
            ? refused.Limit
            : null;

    /// <summary>
    /// The problem a <c>refused</c> frame states, or <c>null</c> for any other frame.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The problem type.</returns>
    internal static string? Refused(JsonElement frame) =>
        Is(frame, SyncFrameTypes.Refused) && frame.Deserialize<RefusedFrame>(JsonOptions) is { } refused ? refused.Problem : null;

    /// <summary>
    /// Whether the frame says the Task was deleted.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it is <c>task-deleted</c>.</returns>
    internal static bool TaskDeleted(JsonElement frame) => Is(frame, SyncFrameTypes.TaskDeleted);

    private static bool Is(JsonElement frame, string type) =>
        frame.TryGetProperty("type", out var typed) && string.Equals(typed.GetString(), type, StringComparison.Ordinal);
}
