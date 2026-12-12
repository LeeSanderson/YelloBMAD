using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// The channel's socket plumbing: its address, its close, and waits that give up quietly when the Space is left.
/// </summary>
internal static class SyncSockets
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(30);

    // The server drops a connection's Presence after 8 s with nothing heard, so a tab with a Task open must be heard more
    // often than that; a tab without one keeps the slow beat, which costs a quiet Board nothing more.
    private static readonly TimeSpan PresentHeartbeat = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Sends the application heartbeat while the socket is open, from a delay loop rather than a timer: every 3 s while the
    /// tab has a Task open, every 30 s otherwise. A change of pace starts the wait again at the new pace.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="ping">Sends one <c>ping</c>.</param>
    /// <param name="presence">The tab's Presence, whose open Task sets the pace.</param>
    /// <param name="lifetime">The Space's lifetime.</param>
    /// <returns>A task.</returns>
    internal static async Task HeartbeatAsync(WebSocket socket, Func<Task<bool>> ping, TaskPresence presence, CancellationToken lifetime)
    {
        while (socket.State == WebSocketState.Open && !lifetime.IsCancellationRequested)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(lifetime, presence.Pace);

            try
            {
                await Task.Delay(presence.Own is null ? Heartbeat : PresentHeartbeat, wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The pace changed, or the channel's Space was left: the loop's condition tells which.
                continue;
            }

            await ping().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The frame that says the tab has a Task open, or has closed it.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="present">Whether it is open.</param>
    /// <returns>The frame.</returns>
    internal static object PresenceOf(Guid taskId, bool present) => present ? new PresentFrame(taskId) : new AbsentFrame(taskId);

    /// <summary>
    /// The frame that brings the server from the Task it was told the tab has open to the one it has open now, or
    /// <c>null</c> when they are the same.
    /// </summary>
    /// <param name="said">The Task the server was told, or <c>null</c>.</param>
    /// <param name="now">The Task open now, or <c>null</c>.</param>
    /// <returns>The frame, or <c>null</c>.</returns>
    internal static object? PresenceSince(Guid? said, Guid? now) => (said, now) switch
    {
        (_, { } open) when open != said => new PresentFrame(open),
        ({ } closed, null) => new AbsentFrame(closed),
        _ => null,
    };

    /// <summary>
    /// Sends one frame as JSON text, one send at a time: a socket throws on concurrent sends.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="sending">The connection's send gate.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it was sent.</returns>
    internal static async Task<bool> SendAsync(WebSocket socket, SemaphoreSlim sending, object frame)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(frame, frame.GetType(), JsonOptions);

        await sending.WaitAsync(CancellationToken.None).ConfigureAwait(false);

        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);

            return true;
        }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
        finally
        {
            sending.Release();
        }
    }

    /// <summary>
    /// The channel's address for a Space: the Host's, with <c>https</c> made <c>wss</c>.
    /// </summary>
    /// <param name="hostAddress">The Host's address.</param>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The address.</returns>
    internal static Uri AddressOf(Uri hostAddress, Guid spaceId)
    {
        var builder = new UriBuilder(new Uri(hostAddress, SyncRoutes.SyncOf(spaceId)))
        {
            Scheme = hostAddress.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
        };

        return builder.Uri;
    }

    /// <summary>
    /// Whether the server's close ends the channel for good: access or the Session ended, so reconnecting cannot help.
    /// </summary>
    /// <param name="socket">The closed socket.</param>
    /// <returns>Whether it does.</returns>
    internal static bool EndsForGood(WebSocket socket)
    {
        var code = socket.CloseStatus is { } status ? Convert.ToInt32(status, CultureInfo.InvariantCulture) : 0;

        return code == SyncCloseReasons.AccessEndedCode || code == SyncCloseReasons.SessionEndedCode;
    }

    /// <summary>
    /// The task's result, or the default once the token is cancelled.
    /// </summary>
    /// <typeparam name="T">The result's type.</typeparam>
    /// <param name="waited">The task.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The result.</returns>
    internal static async Task<T?> WaitAsync<T>(Task<T> waited, CancellationToken cancellationToken)
    {
        try
        {
            return await waited.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return default;
        }
    }

    /// <summary>
    /// Closes the socket if it is open, and disposes it.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <returns>A task.</returns>
    internal static async Task CloseQuietlyAsync(WebSocket socket)
    {
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Closed already.
        }
        finally
        {
            socket.Dispose();
        }
    }
}
