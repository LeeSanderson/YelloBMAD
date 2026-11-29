using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// One editor's hold on the channel: the answer to its join, the answer to the batch it has out (one at a time), and what
/// runs when another editor's changes arrive.
/// </summary>
/// <param name="arrived">What runs for another editor's committed changes.</param>
internal sealed class SyncEditorLink(Func<ArrivedFrame, Task> arrived)
{
    private TaskCompletionSource<JsonElement?>? _answer;

    /// <summary>
    /// Gets the answer to the join: <c>joined</c>, <c>edit-refused</c> or <c>refused</c>; <c>null</c> when the channel went.
    /// </summary>
    internal TaskCompletionSource<JsonElement?> Join { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets what runs for another editor's committed changes.
    /// </summary>
    internal Func<ArrivedFrame, Task> Arrived => arrived;

    /// <summary>
    /// Waits for the answer to the batch about to be sent.
    /// </summary>
    /// <returns>The answer, or <c>null</c> when none came.</returns>
    internal Task<JsonElement?> NextAnswerAsync()
    {
        _answer = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);

        return _answer.Task;
    }

    /// <summary>
    /// The batch out was answered, refused, or lost with the channel (<c>null</c>).
    /// </summary>
    /// <param name="frame">The frame, or <c>null</c>.</param>
    internal void Settle(JsonElement? frame) => _answer?.TrySetResult(frame);

    /// <summary>
    /// The editor left, or the Space was purged: nothing it waits for will come.
    /// </summary>
    internal void Abandon()
    {
        Join.TrySetResult(null);
        Settle(null);
    }
}
