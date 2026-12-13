using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Yello.Contracts;
using Yello.Contracts.Sync;

namespace Yello.Tests.Shared;

/// <summary>
/// The sync channel as every suite reads it on the wire: one WebSocket per tab at a Space-scoped route, the subprotocol, the
/// frame shapes (JSON text messages discriminated by <c>type</c>, bytes as base64), the close codes and reasons, and the
/// problem types the upgrade can be refused with.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the contract.</b> The route, subprotocol, frame types, close codes and problem types forward to
/// <c>Yello.Contracts.Sync</c> and <c>ProblemTypes</c>, so a suite never restates one.
/// </para>
/// <para>
/// <b>The socket reaches a real Kestrel over loopback https</b> (<see cref="RunningHost"/>), with the same loopback-only
/// certificate callback as <see cref="HostProcess.CreateClientHandler"/>, and the held cookies attached by hand: no container
/// attaches them invisibly. The browser sets <c>Origin</c>; this client sets it explicitly.
/// </para>
/// <para>
/// <b>No wait is a sleep.</b> A receive carries a deadline so a broken server fails the case instead of hanging it; nothing
/// here waits for time to pass. "Nothing was answered" is read by draining to the close, never by waiting for silence.
/// </para>
/// </remarks>
public static class SyncWire
{
    /// <summary>
    /// The deadline on any one receive. A deadline, not a synchronisation: a correct server answers long before it.
    /// </summary>
    public static readonly TimeSpan ReceiveDeadline = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The route template, under the Space like every Space-scoped route.
    /// </summary>
    public static string Route => SyncRoutes.Sync;

    /// <summary>
    /// The subprotocol: <c>yello.sync.v{n}</c>, <c>n</c> the API's path version.
    /// </summary>
    public static string Protocol => SyncProtocol.Current;

    /// <summary>
    /// The client origin the suites configure a Host with (<c>ClientOrigin</c>), and so the <c>Origin</c> an upgrade must carry.
    /// </summary>
    public static string ClientOrigin => "https://client.yello.test";

    /// <summary>
    /// The Host setting, by environment-variable name, that holds <see cref="ClientOrigin"/>.
    /// </summary>
    public static string ClientOriginSetting => "ClientOrigin";

    /// <summary>
    /// <paramref name="settings"/> with <see cref="ClientOrigin"/> configured, for a Host the channel is opened against: with
    /// no client origin every upgrade is refused.
    /// </summary>
    /// <param name="settings">The Host's other settings.</param>
    /// <returns>The settings with the client origin.</returns>
    public static IReadOnlyDictionary<string, string> WithClientOrigin(IReadOnlyDictionary<string, string> settings) =>
        new Dictionary<string, string>(settings, StringComparer.Ordinal) { [ClientOriginSetting] = ClientOrigin };

    /// <summary>
    /// The Host setting, by environment-variable name, that lowers the idle limit for a test (never a 75 s wait).
    /// </summary>
    public static string IdleLimitSetting => "Sync__IdleLimit";

    /// <summary>
    /// The problem type for a plain GET on the route.
    /// </summary>
    public static string UpgradeRequiredType => ProblemTypes.SyncUpgradeRequired;

    /// <summary>
    /// The problem type for an absent or foreign <c>Origin</c>.
    /// </summary>
    public static string OriginRefusedType => ProblemTypes.SyncOriginRefused;

    /// <summary>
    /// The problem type for an upgrade offering no supported subprotocol.
    /// </summary>
    public static string ProtocolUnsupportedType => ProblemTypes.SyncProtocolUnsupported;

    /// <summary>
    /// The <c>refused</c> frame's type for a frame that does not parse or names an unknown type.
    /// </summary>
    public static string InvalidFrameType => ProblemTypes.InvalidSyncFrame;

    /// <summary>
    /// The close code and reason when the Membership or the Space is gone.
    /// </summary>
    public static (int Code, string Reason) AccessEnded => (SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

    /// <summary>
    /// The close code and reason on sign-out, Session expiry or Account deletion.
    /// </summary>
    public static (int Code, string Reason) SessionEnded => (SyncCloseReasons.SessionEndedCode, SyncCloseReasons.SessionEnded);

    /// <summary>
    /// The close code and reason when the Role changed and the Membership stays.
    /// </summary>
    public static (int Code, string Reason) RoleChanged => (SyncCloseReasons.RoleChangedCode, SyncCloseReasons.RoleChanged);

    /// <summary>
    /// The close code and reason on <c>ApplicationStopping</c>.
    /// </summary>
    public static (int Code, string Reason) Restarting => (SyncCloseReasons.RestartingCode, SyncCloseReasons.Restarting);

    /// <summary>
    /// The close code and reason for a binary message or one over 1 MiB.
    /// </summary>
    public static (int Code, string Reason) ProtocolError => (SyncCloseReasons.ProtocolErrorCode, SyncCloseReasons.ProtocolError);

    /// <summary>
    /// The close code and reason after the idle limit passes with nothing received.
    /// </summary>
    public static (int Code, string Reason) Idle => (SyncCloseReasons.IdleCode, SyncCloseReasons.Idle);

    /// <summary>
    /// The path of one Space's channel.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string RouteOf(Guid spaceId) => SyncRoutes.SyncOf(spaceId);

    /// <summary>
    /// The headers a browser's upgrade carries, for the refusal cases that read the status and the problem body over plain
    /// HTTP (<see cref="WireSession.SendWithHeadersAsync"/>). A refused upgrade is an ordinary response.
    /// </summary>
    /// <param name="origin">The <c>Origin</c>, or <c>null</c> to send none.</param>
    /// <param name="protocol">The offered subprotocol, or <c>null</c> to offer none.</param>
    /// <returns>The headers.</returns>
    public static Dictionary<string, string> UpgradeHeaders(string? origin, string? protocol)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Connection"] = "Upgrade",
            ["Upgrade"] = "websocket",
            ["Sec-WebSocket-Version"] = "13",
            ["Sec-WebSocket-Key"] = Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
        };

        if (origin is not null)
        {
            headers["Origin"] = origin;
        }

        if (protocol is not null)
        {
            headers["Sec-WebSocket-Protocol"] = protocol;
        }

        return headers;
    }

    /// <summary>
    /// Opens the channel as the browser does: the held cookies, the <c>Origin</c>, the subprotocol. Throws
    /// <see cref="WebSocketException"/> when the upgrade is refused; <see cref="RefusedAsync"/> reads a refusal instead.
    /// </summary>
    /// <param name="client">The started Host's client, whose base address the socket follows.</param>
    /// <param name="session">The signed-in session whose cookies are sent.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="origin">The <c>Origin</c> header.</param>
    /// <returns>The open socket.</returns>
    public static Task<SyncSocket> ConnectAsync(HttpClient client, WireSession session, Guid spaceId, string origin)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(session);

        return OpenAsync(client, session, spaceId, origin, overHttp2: false);
    }

    /// <summary>
    /// Opens the channel as a browser that speaks HTTP/2 to the Host does: an extended <c>CONNECT</c> (RFC 8441), never an
    /// HTTP/1.1 upgrade.
    /// </summary>
    /// <param name="client">The started Host's client, whose base address the socket follows.</param>
    /// <param name="session">The signed-in session whose cookies are sent.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="origin">The <c>Origin</c> header.</param>
    /// <returns>The open socket.</returns>
    public static Task<SyncSocket> ConnectOverHttp2Async(HttpClient client, WireSession session, Guid spaceId, string origin)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(session);

        return OpenAsync(client, session, spaceId, origin, overHttp2: true);
    }

    /// <summary>
    /// Sends the extended <c>CONNECT</c> upgrade and reads only its status, for the cases that assert a refusal over HTTP/2:
    /// a refused WebSocket hides the body, so the status is what the client can see.
    /// </summary>
    /// <param name="client">The started Host's client, whose base address the socket follows.</param>
    /// <param name="session">The session whose cookies are sent.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="origin">The <c>Origin</c>, or <c>null</c> for none.</param>
    /// <returns>The upgrade's status: <c>200</c> when it was accepted.</returns>
    public static Task<HttpStatusCode> UpgradeStatusOverHttp2Async(HttpClient client, WireSession session, Guid spaceId, string? origin)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(session);

        return UpgradeStatusAsync(client, session, spaceId, origin);
    }

    private static async Task<HttpStatusCode> UpgradeStatusAsync(HttpClient client, WireSession session, Guid spaceId, string? origin)
    {
        using var socket = NewSocket(session, origin);
        using var invoker = Http2Invoker(socket, client);
        using var deadline = new CancellationTokenSource(ReceiveDeadline);

        try
        {
            await socket.ConnectAsync(SocketUriOf(client, spaceId), invoker, deadline.Token).ConfigureAwait(false);
            socket.Abort();
        }
        catch (WebSocketException)
        {
            // A refused upgrade throws; its status is still collected on the socket.
        }

        return socket.HttpStatusCode;
    }

    private static ClientWebSocket NewSocket(WireSession session, string? origin)
    {
        var socket = new ClientWebSocket();

        socket.Options.AddSubProtocol(Protocol);
        socket.Options.CollectHttpResponseDetails = true;

        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }

        if (session.Cookies.Count > 0)
        {
            socket.Options.SetRequestHeader("Cookie", string.Join("; ", session.Cookies.Select(pair => $"{pair.Key}={pair.Value}")));
        }

        return socket;
    }

    // HTTP/2 needs an invoker, which takes the TLS settings the socket's own options may not then carry.
    private static HttpMessageInvoker Http2Invoker(ClientWebSocket socket, HttpClient client)
    {
        socket.Options.HttpVersion = HttpVersion.Version20;
        socket.Options.HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact;

        return new HttpMessageInvoker(new SocketsHttpHandler
        {
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => client.BaseAddress?.IsLoopback == true },
        });
    }

    private static async Task<SyncSocket> OpenAsync(HttpClient client, WireSession session, Guid spaceId, string origin, bool overHttp2)
    {
        var socket = NewSocket(session, origin);

        using var deadline = new CancellationTokenSource(ReceiveDeadline);

        if (!overHttp2)
        {
            socket.Options.RemoteCertificateValidationCallback = (_, _, _, _) => client.BaseAddress?.IsLoopback == true;

            await socket.ConnectAsync(SocketUriOf(client, spaceId), deadline.Token).ConfigureAwait(false);

            return new SyncSocket(socket);
        }

        // The invoker carries the connection, so the socket owns it.
        var invoker = Http2Invoker(socket, client);

        try
        {
            await socket.ConnectAsync(SocketUriOf(client, spaceId), invoker, deadline.Token).ConfigureAwait(false);
        }
        catch
        {
            invoker.Dispose();
            throw;
        }

        return new SyncSocket(socket, invoker);
    }

    /// <summary>
    /// Sends the upgrade as plain HTTP and reads the answer, for the cases that assert a refusal's status and problem type.
    /// </summary>
    /// <param name="session">The session whose cookies are sent.</param>
    /// <param name="spaceId">The Space.</param>
    /// <param name="origin">The <c>Origin</c>, or <c>null</c>.</param>
    /// <param name="protocol">The offered subprotocol, or <c>null</c>.</param>
    /// <returns>The answer.</returns>
    public static Task<WireResponse> RefusedAsync(WireSession session, Guid spaceId, string? origin, string? protocol)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.SendWithHeadersAsync(HttpMethod.Get, RouteOf(spaceId), content: null, UpgradeHeaders(origin, protocol), withAntiforgeryToken: false);
    }

    /// <summary>
    /// <c>join { taskId }</c>: asks for an editing lease on one Task.
    /// </summary>
    public static string Join(Guid taskId) => Serialize(new { type = "join", taskId });

    /// <summary>
    /// <c>leave { taskId }</c>: releases the editing lease.
    /// </summary>
    public static string Leave(Guid taskId) => Serialize(new { type = "leave", taskId });

    /// <summary>
    /// <c>join { taskId, replicaId, version }</c>: a rejoin after a reconnect, offering the identity the editor already holds
    /// and the version it has, so the server can reuse the identity instead of binding a new one.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="replicaId">The identity the editor holds.</param>
    /// <param name="version">The editor's encoded version.</param>
    /// <returns>The frame.</returns>
    public static string Rejoin(Guid taskId, Guid replicaId, byte[] version) =>
        Serialize(new JoinFrame(taskId, replicaId, version));

    /// <summary>
    /// The outbound frame that names the Tasks whose Board-visible fields changed, by id only.
    /// </summary>
    public static string TasksChangedType => SyncFrameTypes.TasksChanged;

    /// <summary>
    /// The Task ids a <c>tasks-changed</c> frame names; empty when it names none.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The ids.</returns>
    public static IReadOnlyList<Guid> TaskIdsIn(JsonElement frame) =>
        frame.ValueKind == JsonValueKind.Object && SyncFrameTypes.TasksChanged == StringIn(frame, "type")
            ? frame.Deserialize<TasksChangedFrame>(JsonOptions)?.TaskIds ?? []
            : [];

    /// <summary>
    /// <c>ping</c>: the application heartbeat.
    /// </summary>
    public static string Ping() => Serialize(new { type = "ping" });

    /// <summary>
    /// The Host setting, by environment-variable name, that lowers the Presence silence deadline for a behaviour case. A
    /// timing case runs at the default and never sets it.
    /// </summary>
    public static string PresenceSilenceSetting => "Sync__PresenceSilence";

    /// <summary>
    /// <c>present { taskId }</c>: this connection has the Task open.
    /// </summary>
    public static string Present(Guid taskId) => Serialize(new { type = SyncFrameTypes.Present, taskId });

    /// <summary>
    /// <c>absent { taskId }</c>: this connection closed the Task.
    /// </summary>
    public static string Absent(Guid taskId) => Serialize(new { type = SyncFrameTypes.Absent, taskId });

    /// <summary>
    /// Whether a frame is <c>presence</c> for <paramref name="taskId"/>.
    /// </summary>
    public static bool IsPresenceFor(JsonElement frame, Guid taskId) =>
        StringIn(frame, "type") == SyncFrameTypes.Presence && Guid.TryParse(StringIn(frame, "taskId"), out var named) && named == taskId;

    /// <summary>
    /// The MembershipIds a <c>presence</c> frame names in <c>others</c>; empty when it names none.
    /// </summary>
    public static IReadOnlyList<Guid> OthersIn(JsonElement frame) =>
        frame.TryGetProperty("others", out var others) && others.ValueKind == JsonValueKind.Array
            ? [.. others.EnumerateArray().Select(item => item.GetGuid())]
            : [];

    /// <summary>
    /// <c>changes { taskId, changes[], version }</c>: a batch of encoded merge changes and the editor's encoded version,
    /// never text.
    /// </summary>
    public static string Changes(Guid taskId, IEnumerable<byte[]> encoded, byte[] version) =>
        Serialize(new { type = "changes", taskId, changes = encoded.Select(Convert.ToBase64String).ToArray(), version = Convert.ToBase64String(version) });

    /// <summary>
    /// The base64 bytes a frame's property carries, or <c>null</c>.
    /// </summary>
    public static byte[]? BytesIn(JsonElement frame, string property) =>
        frame.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetBytesFromBase64() : null;

    /// <summary>
    /// The base64 byte arrays a frame's array property carries; empty when absent.
    /// </summary>
    public static IReadOnlyList<byte[]> BytesListIn(JsonElement frame, string property) =>
        frame.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Select(item => item.GetBytesFromBase64())]
            : [];

    /// <summary>
    /// A frame's string property, or <c>null</c>.
    /// </summary>
    public static string? StringIn(JsonElement frame, string property) =>
        frame.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Serialize(object frame) => JsonSerializer.Serialize(frame, JsonOptions);

    private static Uri SocketUriOf(HttpClient client, Guid spaceId)
    {
        var baseAddress = client.BaseAddress ?? throw new InvalidOperationException("The Host's client has no base address.");
        var builder = new UriBuilder(new Uri(baseAddress, RouteOf(spaceId)))
        {
            Scheme = baseAddress.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
        };

        return builder.Uri;
    }
}

/// <summary>
/// One open channel: send a frame, receive the next, drain to the close and read its code and reason.
/// </summary>
/// <param name="socket">The connected socket, owned from here.</param>
/// <param name="connection">What carries an HTTP/2 socket, owned from here too, or <c>null</c>.</param>
public sealed class SyncSocket(ClientWebSocket socket, IDisposable? connection = null) : IAsyncDisposable
{
    private int _sent;

    /// <summary>
    /// The upgrade's status, collected so a case can assert the <c>101</c>.
    /// </summary>
    public HttpStatusCode UpgradeStatus => socket.HttpStatusCode;

    /// <summary>
    /// The subprotocol the server chose.
    /// </summary>
    public string? SubProtocol => socket.SubProtocol;

    /// <summary>
    /// The close code the server sent, once the socket has closed.
    /// </summary>
    public int? CloseCode => socket.CloseStatus is { } status ? Convert.ToInt32(status, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// The close reason the server sent, once the socket has closed.
    /// </summary>
    public string? CloseReason => socket.CloseStatusDescription;

    /// <summary>
    /// How many messages this side has sent, so a case can assert that a connection sent nothing across a span.
    /// </summary>
    public int SentCount => _sent;

    /// <summary>
    /// Sends one text frame.
    /// </summary>
    /// <param name="json">The frame.</param>
    /// <returns>A task.</returns>
    public Task SendAsync(string json) => SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text);

    /// <summary>
    /// Sends one message of any type, for the cases that send a binary message or an oversized one.
    /// </summary>
    /// <param name="bytes">The payload.</param>
    /// <param name="type">The message type.</param>
    /// <returns>A task.</returns>
    public async Task SendAsync(byte[] bytes, WebSocketMessageType type)
    {
        using var deadline = new CancellationTokenSource(SyncWire.ReceiveDeadline);

        Interlocked.Increment(ref _sent);
        await socket.SendAsync(bytes, type, endOfMessage: true, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// The next frame, or <c>null</c> once the server has closed.
    /// </summary>
    /// <returns>The frame.</returns>
    public async Task<JsonElement?> ReceiveAsync()
    {
        using var deadline = new CancellationTokenSource(SyncWire.ReceiveDeadline);
        using var message = new MemoryStream();
        var buffer = new byte[16 * 1024];

        while (true)
        {
            var received = await socket.ReceiveAsync(buffer, deadline.Token).ConfigureAwait(false);

            if (received.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            await message.WriteAsync(buffer.AsMemory(0, received.Count), deadline.Token).ConfigureAwait(false);

            if (received.EndOfMessage)
            {
                using var document = JsonDocument.Parse(message.ToArray());

                return document.RootElement.Clone();
            }
        }
    }

    /// <summary>
    /// The next frame, asserted to be of <paramref name="type"/>; frames of other types before it are returned too, in
    /// order, so a case can assert nothing it did not expect arrived.
    /// </summary>
    /// <param name="type">The frame type awaited.</param>
    /// <returns>The frames up to and including the first of that type.</returns>
    public async Task<IReadOnlyList<JsonElement>> ReceiveUntilAsync(string type)
    {
        var frames = new List<JsonElement>();

        while (await ReceiveAsync().ConfigureAwait(false) is { } frame)
        {
            frames.Add(frame);

            if (SyncWire.StringIn(frame, "type") == type)
            {
                return frames;
            }
        }

        throw new InvalidOperationException(
            $"The channel closed ({CloseCode} {CloseReason}) before a '{type}' frame; received: {string.Join(", ", frames.Select(frame => SyncWire.StringIn(frame, "type")))}.");
    }

    /// <summary>
    /// Reads frames until a <c>presence</c> frame for <paramref name="taskId"/> whose <c>others</c> satisfies
    /// <paramref name="settled"/>, and returns every frame read, that one last.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="settled">What the awaited frame's <c>others</c> must hold.</param>
    /// <returns>The frames up to and including the awaited one.</returns>
    public Task<IReadOnlyList<JsonElement>> ReceivePresenceAsync(Guid taskId, Func<IReadOnlyList<Guid>, bool> settled)
    {
        ArgumentNullException.ThrowIfNull(settled);

        return ReceivePresenceCoreAsync(taskId, settled);
    }

    private async Task<IReadOnlyList<JsonElement>> ReceivePresenceCoreAsync(Guid taskId, Func<IReadOnlyList<Guid>, bool> settled)
    {
        var frames = new List<JsonElement>();

        while (await ReceiveAsync().ConfigureAwait(false) is { } frame)
        {
            frames.Add(frame);

            if (SyncWire.IsPresenceFor(frame, taskId) && settled(SyncWire.OthersIn(frame)))
            {
                return frames;
            }
        }

        throw new InvalidOperationException(
            $"The channel closed ({CloseCode} {CloseReason}) before the awaited 'presence' frame for {taskId:D}; received: {string.Join(", ", frames.Select(frame => frame.GetRawText()))}.");
    }

    /// <summary>
    /// Every frame until the server closes, so "nothing was answered" is read from what arrived, never from a silence.
    /// </summary>
    /// <returns>The frames received before the close.</returns>
    public async Task<IReadOnlyList<JsonElement>> DrainToCloseAsync()
    {
        var frames = new List<JsonElement>();

        while (await ReceiveAsync().ConfigureAwait(false) is { } frame)
        {
            frames.Add(frame);
        }

        return frames;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (socket.State == WebSocketState.Open)
        {
            using var deadline = new CancellationTokenSource(SyncWire.ReceiveDeadline);

            try
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", deadline.Token).ConfigureAwait(false);
            }
            catch (WebSocketException)
            {
                // The server may already have gone; the case has its answer either way.
            }
        }

        socket.Dispose();
        connection?.Dispose();
    }
}
