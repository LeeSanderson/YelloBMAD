using Microsoft.JSInterop;

namespace Yello.Client.Sync;

/// <summary>
/// The browser's word on the tab and the network, passed to the channel: the tab hidden or shown, the network gone or
/// back. Observed once for the life of the tab, by events, never by polling.
/// </summary>
/// <param name="visibility">Told whether the tab is now hidden.</param>
/// <param name="online">Told whether the browser is now online.</param>
public sealed class ConnectivityEvents(Action<bool> visibility, Action<bool> online) : IDisposable
{
    private DotNetObjectReference<ConnectivityEvents>? _self;

    /// <summary>
    /// The tab was hidden, or shown again.
    /// </summary>
    /// <param name="hidden">Whether it is hidden.</param>
    [JSInvokable]
    public void Visibility(bool hidden) => visibility(hidden);

    /// <summary>
    /// The browser went offline, or came back.
    /// </summary>
    /// <param name="isOnline">Whether it is online.</param>
    [JSInvokable]
    public void Online(bool isOnline) => online(isOnline);

    /// <summary>
    /// Starts observing, once.
    /// </summary>
    /// <param name="js">The JavaScript runtime.</param>
    /// <returns>A task.</returns>
    internal async Task ObserveAsync(IJSRuntime js)
    {
        if (_self is not null)
        {
            return;
        }

        _self = DotNetObjectReference.Create(this);

        try
        {
            var module = await js.InvokeAsync<IJSObjectReference>("import", "./js/connectivity.js").ConfigureAwait(false);

            if (await module.InvokeAsync<bool>("observe", _self).ConfigureAwait(false))
            {
                visibility(true);
            }
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            // Without the events the channel still detects a loss by its own silence deadline.
        }
    }

    /// <inheritdoc />
    public void Dispose() => _self?.Dispose();
}
