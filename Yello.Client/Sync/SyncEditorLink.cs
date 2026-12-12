using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// One editor's hold on the channel: the answer to its join, the answer to the batch it has out (one at a time), and what
/// runs when another editor's changes arrive, the Task is deleted, or the editor joins again on a new connection.
/// </summary>
/// <param name="callbacks">What runs for the editor's events.</param>
internal sealed class SyncEditorLink(SyncEditorLink.Callbacks callbacks)
{
    private TaskCompletionSource<JsonElement?>? _answer;

    /// <summary>
    /// Gets the answer to the join: <c>joined</c>, <c>edit-refused</c> or <c>refused</c>; <c>null</c> when the channel went.
    /// </summary>
    internal TaskCompletionSource<JsonElement?> Join { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets what runs for the editor's events; it also names the editor's hold.
    /// </summary>
    internal Callbacks Editor => callbacks;

    /// <summary>
    /// Gets or sets a value indicating whether a join sent by the channel itself, on a new connection, is still unanswered:
    /// its answer goes to <see cref="Callbacks.Rejoined"/>, not to <see cref="Join"/>, which answered long ago.
    /// </summary>
    internal bool Rejoining { get; set; }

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
        Rejoining = false;
        Join.TrySetResult(null);
        Settle(null);
    }

    /// <summary>
    /// What an editor is told about its Task.
    /// </summary>
    /// <param name="Arrived">Another editor's committed changes.</param>
    /// <param name="Deleted">The Task was deleted, so the editing lease has ended.</param>
    /// <param name="Rejoin">The join to send on a new connection: the identity and version the editor holds.</param>
    /// <param name="Rejoined">The answer to that join.</param>
    internal sealed record Callbacks(Func<ArrivedFrame, Task> Arrived, Func<Task> Deleted, Func<JoinFrame> Rejoin, Func<JsonElement, Task> Rejoined);
}
