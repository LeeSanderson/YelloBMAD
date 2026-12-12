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

    private IWebSocketRoute? _server;

    /// <summary>
    /// Whether the page's <c>changes</c> frames are held rather than forwarded.
    /// </summary>
    public bool HoldChanges { get; set; } = true;

    /// <summary>
    /// How many <c>changes</c> frames are held.
    /// </summary>
    public int HeldCount => _held.Count;

    /// <summary>
    /// How many sockets the page has opened through the proxy.
    /// </summary>
    public int Connections { get; private set; }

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
    /// Forwards every held frame to the server side of the page's latest socket, in order. A socket the server already
    /// closed takes nothing, which is the same outcome as a frame sent after the end.
    /// </summary>
    public void Release()
    {
        HoldChanges = false;

        while (_held.TryDequeue(out var frame))
        {
            if (_server is { } server)
            {
                Forward(server, frame);
            }
        }
    }

    private static bool IsChanges(IWebSocketFrame frame) =>
        frame.Text is { } text && text.Contains($"\"type\":\"{SyncFrameTypes.Changes}\"", StringComparison.Ordinal);

    private static void Forward(IWebSocketRoute to, IWebSocketFrame frame)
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
        }
        catch (PlaywrightException)
        {
            // That side has closed; nothing more reaches it.
        }
    }

    private void Serve(IWebSocketRoute page)
    {
        var server = page.ConnectToServer();

        _server = server;
        Connections++;

        page.OnMessage(frame =>
        {
            if (HoldChanges && IsChanges(frame))
            {
                _held.Enqueue(frame);

                return;
            }

            Forward(server, frame);
        });

        server.OnMessage(frame => Forward(page, frame));
        server.OnClose((code, reason) => _ = page.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason }));
        page.OnClose((code, reason) => _ = server.CloseAsync(new WebSocketRouteCloseOptions { Code = code, Reason = reason }));
    }
}
