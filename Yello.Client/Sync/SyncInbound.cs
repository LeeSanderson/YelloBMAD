using System.Net.WebSockets;
using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// Reads the channel's frames and hands each to the editor it names.
/// </summary>
internal static class SyncInbound
{
    private const int BufferBytes = 16 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads whole frames until the channel closes, handing each to <paramref name="dispatch"/> while
    /// <paramref name="current"/> still holds; a frame read for a Space the tab has left is dropped unread.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="current">Whether the connection is still the tab's.</param>
    /// <param name="heard">Told of every frame read, whatever it is: the channel is alive.</param>
    /// <param name="dispatch">What each frame goes to.</param>
    /// <param name="lifetime">The connection's lifetime.</param>
    /// <returns>A task that completes when the channel has gone.</returns>
    internal static async Task ReadAsync(ClientWebSocket socket, Func<bool> current, Action heard, Func<JsonElement, Task> dispatch, CancellationToken lifetime)
    {
        var buffer = new byte[BufferBytes];

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var message = await MessageAsync(socket, buffer, lifetime).ConfigureAwait(false);

                if (message is null)
                {
                    return;
                }

                heard();

                if (current() && Parse(message) is { } frame)
                {
                    await ContainedAsync(() => dispatch(frame)).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
        {
            // The channel is gone: the connection decides whether to reconnect.
        }
    }

    /// <summary>
    /// Reads the first frame of a new socket, or <c>null</c> when the socket closed first.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="lifetime">The connection's lifetime.</param>
    /// <returns>The frame, or <c>null</c>.</returns>
    internal static async Task<JsonElement?> FirstAsync(ClientWebSocket socket, CancellationToken lifetime)
    {
        try
        {
            return await MessageAsync(socket, new byte[BufferBytes], lifetime).ConfigureAwait(false) is { } message ? Parse(message) : null;
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Hands one frame to the editor whose Task it names: the answer to its join or its batch, or another editor's changes.
    /// A <c>presence</c> frame goes to <paramref name="presence"/>, and <c>tasks-changed</c> to <paramref name="changes"/>.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="editors">The editors, by Task.</param>
    /// <param name="presence">Who else has each Task open.</param>
    /// <param name="changes">Other people's Task changes, for the Board and the List.</param>
    /// <returns>A task.</returns>
    internal static Task DispatchAsync(JsonElement frame, IReadOnlyDictionary<Guid, SyncEditorLink> editors, TaskPresence presence, TaskChanges changes)
    {
        var type = frame.TryGetProperty("type", out var typed) && typed.ValueKind == JsonValueKind.String ? typed.GetString() : null;

        if (TakeForTheSpace(type, frame, presence, changes))
        {
            return Task.CompletedTask;
        }

        if (!frame.TryGetProperty("taskId", out var named) || !named.TryGetGuid(out var taskId))
        {
            return Task.CompletedTask;
        }

        // Not the editor's alone: anyone with the Task open is told, a Viewer that never joined it included.
        if (type == SyncFrameTypes.TaskDeleted)
        {
            return TaskDeletedAsync(taskId, frame, editors, changes);
        }

        if (!editors.TryGetValue(taskId, out var link))
        {
            return Task.CompletedTask;
        }

        if (type == SyncFrameTypes.Arrived)
        {
            return ArrivedAsync(frame, link);
        }

        return AnswerAsync(type, frame, link);
    }

    /// <summary>
    /// Takes a frame about every Task of the Space, the Board's cards included, which never needs an editor's link:
    /// Presence, other people's Task changes, and the <c>pong</c> that follows the reconnect's Presence snapshot.
    /// </summary>
    /// <returns>Whether the frame was one of them.</returns>
    private static bool TakeForTheSpace(string? type, JsonElement frame, TaskPresence presence, TaskChanges changes)
    {
        if (type == SyncFrameTypes.Presence)
        {
            if (frame.Deserialize<PresenceFrame>(JsonOptions) is { } said)
            {
                presence.Take(said);
            }

            return true;
        }

        if (type == SyncFrameTypes.TasksChanged)
        {
            if (frame.Deserialize<TasksChangedFrame>(JsonOptions) is { TaskIds: { } taskIds })
            {
                changes.Take(taskIds);
            }

            return true;
        }

        if (type == SyncFrameTypes.Pong)
        {
            presence.Know();

            return true;
        }

        return false;
    }

    // The editor first, so its last keystrokes are in the session before the Board takes the person's text from it.
    private static async Task TaskDeletedAsync(Guid taskId, JsonElement frame, IReadOnlyDictionary<Guid, SyncEditorLink> editors, TaskChanges changes)
    {
        if (editors.TryGetValue(taskId, out var link))
        {
            await DeletedAsync(frame, link).ConfigureAwait(false);
        }

        changes.TakeDeleted(taskId);
    }

    private static Task ArrivedAsync(JsonElement frame, SyncEditorLink link) =>
        frame.Deserialize<ArrivedFrame>(JsonOptions) is { } arrived ? link.Editor.Arrived(arrived) : Task.CompletedTask;

    /// <summary>
    /// The Task was deleted: a batch out is answered by it, since the server answers a batch for a gone Task this way, and
    /// the editor is told.
    /// </summary>
    private static Task DeletedAsync(JsonElement frame, SyncEditorLink link)
    {
        link.Rejoining = false;
        link.Settle(frame);

        return link.Editor.Deleted();
    }

    private static Task AnswerAsync(string? type, JsonElement frame, SyncEditorLink link)
    {
        var answersJoin = type == SyncFrameTypes.Joined || type == SyncFrameTypes.EditRefused || type == SyncFrameTypes.Refused;

        // A join the channel sent on a new connection is answered before any batch: the server serves a socket's frames in
        // order, and no batch goes until the socket is published, after the joins.
        if (answersJoin && link.Rejoining)
        {
            link.Rejoining = false;

            return link.Editor.Rejoined(frame);
        }

        if (type == SyncFrameTypes.Joined || type == SyncFrameTypes.EditRefused)
        {
            link.Join.TrySetResult(frame);
        }
        else if (type == SyncFrameTypes.Answer || (type == SyncFrameTypes.Refused && !link.Join.TrySetResult(frame)))
        {
            // A refusal answers whatever the editor is waiting for: its join, or its batch.
            link.Settle(frame);
        }
        else
        {
            // Nothing else is about an editor.
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The message as a JSON object, or <c>null</c> for anything else: a frame the contract never sends is skipped, never
    /// allowed to end the channel.
    /// </summary>
    private static JsonElement? Parse(byte[] message)
    {
        try
        {
            using var document = JsonDocument.Parse(message);

            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            Console.WriteLine("A sync frame that is not JSON was skipped.");

            return null;
        }
    }

    /// <summary>
    /// Runs what a frame goes to, so that a fault in an editor's or a surface's handling skips that frame and never ends the
    /// read loop, which would leave the channel down for good with nothing to say so.
    /// </summary>
    private static async Task ContainedAsync(Func<Task> handle)
    {
        try
        {
            await handle().ConfigureAwait(false);
        }
#pragma warning disable S2221 // A handler is any surface's code: what it can throw is not a list this loop can know.
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
#pragma warning restore S2221
        {
            Console.WriteLine($"A sync frame's handling failed and was skipped: {exception.GetType().Name}.");
        }
    }

    private static async Task<byte[]?> MessageAsync(ClientWebSocket socket, byte[] buffer, CancellationToken lifetime)
    {
        using var message = new MemoryStream();
        WebSocketReceiveResult received;

        do
        {
            received = await socket.ReceiveAsync(buffer, lifetime).ConfigureAwait(false);

            if (received.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            await message.WriteAsync(buffer.AsMemory(0, received.Count), lifetime).ConfigureAwait(false);
        }
        while (!received.EndOfMessage);

        return message.ToArray();
    }
}
