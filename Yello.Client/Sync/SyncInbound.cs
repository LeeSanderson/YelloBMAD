using System.Net.WebSockets;
using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// Reads the channel's frames and hands each to the editor it names.
/// </summary>
internal static class SyncInbound
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads whole frames until the channel closes, handing each to <paramref name="dispatch"/> while
    /// <paramref name="current"/> still holds; a frame read for a Space the tab has left is dropped unread.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="current">Whether the connection is still the tab's.</param>
    /// <param name="dispatch">What each frame goes to.</param>
    /// <param name="lifetime">The Space's lifetime.</param>
    /// <returns>A task that completes when the channel has gone.</returns>
    internal static async Task ReadAsync(ClientWebSocket socket, Func<bool> current, Func<JsonElement, Task> dispatch, CancellationToken lifetime)
    {
        var buffer = new byte[16 * 1024];

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var message = await MessageAsync(socket, buffer, lifetime).ConfigureAwait(false);

                if (message is null)
                {
                    return;
                }

                if (current())
                {
                    using var document = JsonDocument.Parse(message);

                    await dispatch(document.RootElement.Clone()).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException)
        {
            // The channel is gone: the connection decides whether to reconnect.
        }
    }

    /// <summary>
    /// Hands one frame to the editor whose Task it names: the answer to its join or its batch, or another editor's changes.
    /// A <c>presence</c> frame goes to <paramref name="presence"/> instead.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="editors">The editors, by Task.</param>
    /// <param name="presence">Who else has each Task open.</param>
    /// <returns>A task.</returns>
    internal static Task DispatchAsync(JsonElement frame, IReadOnlyDictionary<Guid, SyncEditorLink> editors, TaskPresence presence)
    {
        var type = frame.TryGetProperty("type", out var typed) ? typed.GetString() : null;

        // Presence is about every Task of the Space, the Board's cards included, so it never needs an editor's link.
        if (type == SyncFrameTypes.Presence)
        {
            if (frame.Deserialize<PresenceFrame>(JsonOptions) is { } said)
            {
                presence.Take(said);
            }

            return Task.CompletedTask;
        }

        if (!frame.TryGetProperty("taskId", out var named) || !named.TryGetGuid(out var taskId) || !editors.TryGetValue(taskId, out var link))
        {
            return Task.CompletedTask;
        }

        if (type == SyncFrameTypes.Arrived)
        {
            return ArrivedAsync(frame, link);
        }

        if (type == SyncFrameTypes.TaskDeleted)
        {
            return DeletedAsync(frame, link);
        }

        Answer(type, frame, link);

        return Task.CompletedTask;
    }

    private static Task ArrivedAsync(JsonElement frame, SyncEditorLink link) =>
        frame.Deserialize<ArrivedFrame>(JsonOptions) is { } arrived ? link.Editor.Arrived(arrived) : Task.CompletedTask;

    /// <summary>
    /// The Task was deleted: a batch out is answered by it, since the server answers a batch for a gone Task this way, and
    /// the editor is told.
    /// </summary>
    private static Task DeletedAsync(JsonElement frame, SyncEditorLink link)
    {
        link.Settle(frame);

        return link.Editor.Deleted();
    }

    private static void Answer(string? type, JsonElement frame, SyncEditorLink link)
    {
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
