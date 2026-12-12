using Yello.Client.Sessions;
using Yello.Client.Spaces;
using Yello.Client.Sync;

namespace Yello.Client.Components;

/// <summary>
/// What the tab does when the sync channel says access to the active Space, or the Session, has ended.
/// </summary>
/// <remarks>
/// <para>
/// <b>The Session's end is the Session's</b>: the same purge and the same sign-in page a REST <c>401</c> leads to.
/// </para>
/// <para>
/// <b>Access ending purges before it announces, in this order, with nothing rendered in between.</b> The channel stops
/// handing out frames; the person's own unsent text is taken from the open field; the Space's one purge drops everything
/// held about it, live regions and the replica buffer included; only then is "Access ended." shown. The other way round, a
/// Presence or another editor's change already read would render a tick after the banner and disclose who was in, and what
/// was written in, a Space the Account no longer belongs to. The text is taken before the purge because the purge discards
/// the replica it is in, and nothing of it is ever sent.
/// </para>
/// </remarks>
internal sealed class AccessEnding : IDisposable
{
    private readonly SyncConnection _sync;

    private readonly DescriptionBuffer _buffer;

    private readonly TaskPresence _presence;

    private readonly ActiveSpaceState _activeSpace;

    private readonly SessionState _session;

    private readonly AccessEnded _ended;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessEnding"/> class.
    /// </summary>
    /// <param name="sync">The channel that says it.</param>
    /// <param name="buffer">The description sessions, the person's unsent text among them.</param>
    /// <param name="presence">Which Task the tab has open.</param>
    /// <param name="activeSpace">The Space, and its purge.</param>
    /// <param name="session">The Session, and its end.</param>
    /// <param name="ended">What the tab shows after.</param>
    internal AccessEnding(SyncConnection sync, DescriptionBuffer buffer, TaskPresence presence, ActiveSpaceState activeSpace, SessionState session, AccessEnded ended)
    {
        _sync = sync;
        _buffer = buffer;
        _presence = presence;
        _activeSpace = activeSpace;
        _session = session;
        _ended = ended;
        _sync.Endings.Ended += OnEnded;
    }

    /// <inheritdoc />
    public void Dispose() => _sync.Endings.Ended -= OnEnded;

    private void OnEnded(object? sender, SyncEndedEventArgs args)
    {
        if (args.Ending == SyncEnding.SessionEnded)
        {
            _ = _session.SessionEndedAsync();
            return;
        }

        _sync.Stop();

        var retained = _presence.Own is { } open ? _buffer.Unsaved(open) : null;

        _activeSpace.Purge();

        // After the purge, which leaves the channel opening for a Space that will not come.
        _sync.Status.Ended();
        _ended.Show(retained);
    }
}
