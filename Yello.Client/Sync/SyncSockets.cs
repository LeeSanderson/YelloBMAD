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
    /// tab is here on a Task, every 30 s otherwise. A change of pace starts the wait again at the new pace. After each
    /// <c>ping</c> something must arrive within the silence deadline, or the connection is taken as lost: the browser's
    /// socket has no keep-alive of its own, and a dead network can leave it open for minutes.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="ping">Sends one <c>ping</c>.</param>
    /// <param name="heard">A task that completes when the next frame is read.</param>
    /// <param name="presence">The tab's Presence, whose open Task sets the pace.</param>
    /// <param name="timings">The silence deadlines.</param>
    /// <param name="lost">Ends the connection as lost.</param>
    /// <param name="lifetime">The connection's lifetime.</param>
    /// <returns>A task.</returns>
    internal static async Task HeartbeatAsync(WebSocket socket, Func<Task<bool>> ping, Func<Task> heard, TaskPresence presence, SyncTimings timings, Action lost, CancellationToken lifetime)
    {
        while (socket.State == WebSocketState.Open && !lifetime.IsCancellationRequested)
        {
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(lifetime, presence.Pace))
            {
                try
                {
                    await Task.Delay(presence.Here ? PresentHeartbeat : Heartbeat, wait.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // The pace changed, or the connection went: the loop's condition tells which.
                    continue;
                }
            }

            var answered = heard();

            if (!await ping().ConfigureAwait(false))
            {
                lost();
                return;
            }

            try
            {
                await answered.WaitAsync(presence.Here ? timings.SilenceWhilePresent : timings.Silence, lifetime).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                lost();
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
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
    /// The application heartbeat's frame.
    /// </summary>
    /// <returns>A <c>ping</c>.</returns>
    internal static object Ping() => new PingFrame();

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
    /// Opens a socket to the Space's channel and reads its first frame. Nothing may go on a socket the server has not
    /// welcomed: it may yet be closed as refused.
    /// </summary>
    /// <param name="hostAddress">The Host's address.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="welcomeWithin">How long the open and the <c>welcome</c> may take.</param>
    /// <param name="lifetime">The connection's lifetime.</param>
    /// <returns>The socket, when it opened, whether it was welcomed, and the Role the welcome said is held.</returns>
    internal static async Task<(ClientWebSocket? Socket, bool Welcomed, string? Role)> OpenAsync(Uri hostAddress, Guid spaceId, TimeSpan welcomeWithin, CancellationToken lifetime)
    {
        var socket = new ClientWebSocket();

        socket.Options.AddSubProtocol(SyncProtocol.Current);

        // A dead network can leave an opening socket waiting for ever, and nothing else can end it before it is published.
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(lifetime);

        opening.CancelAfter(welcomeWithin);

        try
        {
            await socket.ConnectAsync(AddressOf(hostAddress, spaceId), opening.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or InvalidOperationException)
        {
            // A server that closed the socket as it opened still said why, and the caller reads the reason.
            if (socket.CloseStatus is not null)
            {
                return (socket, false, null);
            }

            socket.Dispose();
            return (null, false, null);
        }

        if (await SyncInbound.FirstAsync(socket, opening.Token).ConfigureAwait(false) is not { } first
            || !first.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String
            || type.GetString() != SyncFrameTypes.Welcome)
        {
            return (socket, false, null);
        }

        var role = first.TryGetProperty("role", out var held) && held.ValueKind == JsonValueKind.String ? held.GetString() : null;

        return (socket, true, role);
    }

    /// <summary>
    /// Waits for a batch's answer within the answer deadline.
    /// </summary>
    /// <param name="answer">The answer, when it comes.</param>
    /// <param name="deadline">The answer deadline.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The answer, or <c>null</c>; and whether the deadline passed.</returns>
    internal static async Task<(JsonElement? Answer, bool Late)> AnswerWithinAsync(Task<JsonElement?> answer, TimeSpan deadline, CancellationToken cancellationToken)
    {
        try
        {
            return (await answer.WaitAsync(deadline, cancellationToken).ConfigureAwait(false), false);
        }
        catch (TimeoutException)
        {
            return (null, true);
        }
        catch (OperationCanceledException)
        {
            return (null, false);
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
    /// What the server's close ended for good: access or the Session, so reconnecting cannot help; or nothing.
    /// </summary>
    /// <param name="socket">The closed socket.</param>
    /// <returns>What ended.</returns>
    internal static SyncEnding EndingOf(WebSocket socket)
    {
        var code = socket.CloseStatus is { } status ? Convert.ToInt32(status, CultureInfo.InvariantCulture) : 0;

        if (code == SyncCloseReasons.AccessEndedCode)
        {
            return SyncEnding.AccessEnded;
        }

        return code == SyncCloseReasons.SessionEndedCode ? SyncEnding.SessionEnded : SyncEnding.None;
    }

    /// <summary>
    /// Whether the server's close asks the tab to reconnect at once: its Role changed, and the new connection reads it; or
    /// the server is restarting, or shed a connection it could not keep up with, and another can take the tab now. Either
    /// way the tab says nothing, since it is back inside the grace.
    /// </summary>
    /// <param name="socket">The closed socket.</param>
    /// <returns>Whether it does.</returns>
    internal static bool ReconnectsAtOnce(WebSocket socket)
    {
        var code = socket.CloseStatus is { } status ? Convert.ToInt32(status, CultureInfo.InvariantCulture) : 0;

        return code == SyncCloseReasons.RoleChangedCode || code == SyncCloseReasons.RestartingCode;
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
    /// Starts the socket's close without waiting for the server's.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <returns>A task.</returns>
    internal static async Task CloseOutputQuietlyAsync(WebSocket socket)
    {
        try
        {
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Closed already.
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
