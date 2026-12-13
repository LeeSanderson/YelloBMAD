using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Yello.Contracts.Sync;

namespace Yello.Tests.Client;

/// <summary>
/// The page's sync socket, proxied to the real Host: every frame passes through unchanged, both ways, except the page's
/// <c>changes</c> frames while <see cref="HoldChanges"/> is set, which are held until <see cref="Release"/>. The server's
/// close reaches the page with its code and reason, because the client branches on them.
/// </summary>
/// <remarks>
/// Once a handler is set on either side of a routed socket, Playwright forwards nothing on that side by itself, so each
/// direction is forwarded here explicitly. Install it before the page loads the Board whose socket it should carry: a page
/// load that unloads a routed socket breaks Playwright's connection.
/// </remarks>
internal sealed class SyncProxy
{
    private static readonly Regex SyncAddress = new("/api/v1/spaces/[0-9a-fA-F-]{36}/sync$", RegexOptions.None, TimeSpan.FromSeconds(1));

    private readonly ConcurrentQueue<IWebSocketFrame> _held = new();

    private readonly TaskCompletionSource _firstHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Lock _fromServerGate = new();

    private readonly List<string> _fromServer = [];

    private readonly List<(Func<IReadOnlyList<string>, bool> Seen, TaskCompletionSource Done)> _awaited = [];

    private IWebSocketRoute? _server;

    private bool _serverClosed;

    /// <summary>
    /// Whether the page's <c>changes</c> frames are held rather than forwarded.
    /// </summary>
    public bool HoldChanges { get; set; } = true;

    /// <summary>
    /// How many <c>changes</c> frames are held.
    /// </summary>
    public int HeldCount => _held.Count;

    /// <summary>
    /// Completes when the first <c>changes</c> frame is held.
    /// </summary>
    public Task FirstHeld => _firstHeld.Task;

    /// <summary>
    /// How many sockets the page has opened through the proxy.
    /// </summary>
    public int Connections { get; private set; }

    /// <summary>
    /// Whether the server side of the page's latest socket has closed.
    /// </summary>
    public bool ServerClosed => _serverClosed;

    /// <summary>
    /// Routes every sync socket the page opens through a new proxy.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The proxy.</returns>
    public static async Task<SyncProxy> RouteAsync(IPage page)
    {
        var proxy = new SyncProxy();

        await page.RouteWebSocketAsync(SyncAddress, proxy.Serve);

        return proxy;
    }

    /// <summary>
    /// Forwards every held frame to the server side of the page's latest socket, in order, unless that side has closed.
    /// </summary>
    /// <returns>How many held frames were forwarded to an open server socket.</returns>
    public int Release()
    {
        HoldChanges = false;

        var forwarded = 0;

        while (_held.TryDequeue(out var frame))
        {
            if (_server is { } server && !_serverClosed && Forward(server, frame))
            {
                forwarded++;
            }
        }

        return forwarded;
    }

    /// <summary>
    /// How many text frames the server has sent the page, on every socket so far.
    /// </summary>
    public int ServerFrameCount
    {
        get
        {
            lock (_fromServerGate)
            {
                return _fromServer.Count;
            }
        }
    }

    /// <summary>
    /// Completes once the text frames the server has sent the page, in order, satisfy <paramref name="seen"/>.
    /// </summary>
    /// <param name="seen">The condition, re-read after every frame.</param>
    /// <returns>The wait.</returns>
    public Task ServerSendsAsync(Func<IReadOnlyList<string>, bool> seen)
    {
        lock (_fromServerGate)
        {
            if (seen(_fromServer))
            {
                return Task.CompletedTask;
            }

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            _awaited.Add((seen, done));

            return done.Task;
        }
    }

    private static bool IsOfType(string text, string type) =>
        text.Contains($"\"type\":\"{type}\"", StringComparison.Ordinal);

    private static bool IsChanges(IWebSocketFrame frame) =>
        frame.Text is { } text && IsOfType(text, SyncFrameTypes.Changes);

    private static bool Forward(IWebSocketRoute to, IWebSocketFrame frame)
    {
        try
        {
            if (frame.Text is { } text)
            {
                to.Send(text);
            }
            else
            {
                to.Send(frame.Binary ?? []);
            }

            return true;
        }
        catch (PlaywrightException)
        {
            // That side has closed; nothing more reaches it.
            return false;
        }
    }

    private void Serve(IWebSocketRoute page)
    {
        var server = page.ConnectToServer();

        _server = server;
        _serverClosed = false;
        Connections++;

        page.OnMessage(frame =>
        {
            if (HoldChanges && IsChanges(frame))
            {
                _held.Enqueue(frame);
                _firstHeld.TrySetResult();

                return;
            }

            Forward(server, frame);
        });

        server.OnMessage(frame =>
        {
            if (frame.Text is { } text)
            {
                lock (_fromServerGate)
                {
                    _fromServer.Add(text);
                    _awaited.RemoveAll(awaited => awaited.Seen(_fromServer) && awaited.Done.TrySetResult());
                }
            }

            Forward(page, frame);
        });

        server.OnClose((code, reason) =>
        {
            if (ReferenceEquals(_server, server))
            {
                _serverClosed = true;
            }

            _ = page.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason });
        });
        page.OnClose((code, reason) => _ = server.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason }));
    }
}
