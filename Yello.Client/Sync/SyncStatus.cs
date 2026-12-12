using Yello.Client.Spaces;

namespace Yello.Client.Sync;

/// <summary>
/// Where the tab's sync channel stands, for the surfaces that must say so: written only by the channel, read by the
/// description editor, the Board and the List View. Space-scoped state, purged with the Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stated only past a grace.</b> A Host restart closes every socket and the channel is back within a second; saying
/// "Disconnected" for that would flash on every deployment. <see cref="Stated"/> turns true only once the channel has
/// stayed down for <see cref="SyncTimings.Grace"/>, and a reconnect inside it says nothing at all.
/// </para>
/// <para>
/// <b>Connected means welcomed.</b> A socket the server closes before its <c>welcome</c> was never authorised, so nothing
/// waiting for the channel may go on it.
/// </para>
/// </remarks>
public sealed class SyncStatus : IDisposable
{
    private readonly IDisposable _purgeRegistration;

    private CancellationTokenSource _grace = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SyncStatus"/> class.
    /// </summary>
    /// <param name="activeSpace">The active Space, whose purge forgets the channel's state.</param>
    public SyncStatus(ActiveSpaceState activeSpace)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);

        _purgeRegistration = activeSpace.RegisterPurge(Purge);
    }

    /// <summary>
    /// Raised when <see cref="State"/>, <see cref="Stated"/> or <see cref="Reconnections"/> changed.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets where the channel stands.
    /// </summary>
    public SyncState State { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the channel has been down long enough to say so, or has stopped trying.
    /// </summary>
    public bool Stated { get; private set; }

    /// <summary>
    /// Gets how many times the channel came back after being down long enough to say so: a surface that said it had stopped
    /// updating offers a reread from then on.
    /// </summary>
    public int Reconnections { get; private set; }

    /// <summary>
    /// Gets the timings the channel and its surfaces keep.
    /// </summary>
    public SyncTimings Timings { get; } = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _purgeRegistration.Dispose();
        _grace.Cancel();
        _grace.Dispose();
    }

    /// <summary>
    /// The channel's <c>welcome</c> was read.
    /// </summary>
    internal void Connected()
    {
        var wasStated = Stated;

        RestartGrace();
        State = SyncState.Connected;
        Stated = false;
        Reconnections += wasStated ? 1 : 0;
        Raise();
    }

    /// <summary>
    /// The channel was lost and is reconnecting; said once it has stayed so for the grace.
    /// </summary>
    internal void Down()
    {
        if (State is SyncState.Down or SyncState.Ended)
        {
            return;
        }

        var wasFailed = State == SyncState.Failed;

        State = SyncState.Down;

        if (!wasFailed)
        {
            _ = StateAfterGraceAsync(RestartGrace());
        }

        Raise();
    }

    /// <summary>
    /// The reconnection window ran out: automatic attempts have stopped.
    /// </summary>
    internal void Failed()
    {
        RestartGrace();
        State = SyncState.Failed;
        Stated = true;
        Raise();
    }

    /// <summary>
    /// The channel ended for good: access or the Session ended.
    /// </summary>
    internal void Ended()
    {
        RestartGrace();
        State = SyncState.Ended;
        Stated = false;
        Raise();
    }

    private CancellationToken RestartGrace()
    {
        var ending = _grace;

        _grace = new CancellationTokenSource();
        ending.Cancel();
        ending.Dispose();

        return _grace.Token;
    }

    private async Task StateAfterGraceAsync(CancellationToken grace)
    {
        try
        {
            await Task.Delay(Timings.Grace, grace).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (State == SyncState.Down)
        {
            Stated = true;
            Raise();
        }
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    // Silent: every reader is Space-scoped and drops its own state in the same purge.
    private void Purge()
    {
        RestartGrace();
        State = SyncState.Opening;
        Stated = false;
        Reconnections = 0;
    }
}
