using Yello.Client.Sessions;
using Yello.Client.Spaces;
using Yello.Client.Sync;
using Yello.Merge;

namespace Yello.Client.Components;

/// <summary>
/// The description sessions of the active Space, each with its replica and the changes the server has not yet admitted:
/// a panel closed while the channel is down leaves its session here, and the reconnect sends what it holds, once.
/// </summary>
/// <remarks>
/// <para>
/// <b>In memory only.</b> Nothing Space-scoped may be written to a browser store, so a reload or a closed tab loses what
/// was unsent; nothing here claims otherwise.
/// </para>
/// <para>
/// <b>Never outlives the Space or the Session.</b> Leaving the Space, signing out, the Session ending and an Account switch
/// all discard every session synchronously, before anything renders, and a discarded session never sends: text typed under
/// one Session is never submitted under the next.
/// </para>
/// </remarks>
internal sealed class DescriptionBuffer : IDisposable
{
    private readonly Dictionary<Guid, DescriptionSession> _sessions = [];

    private readonly HttpClient _http;

    private readonly ITextMergeStrategy _merge;

    private readonly SyncConnection _sync;

    private readonly IDisposable _spacePurge;

    private readonly IDisposable _sessionPurge;

    private readonly SessionState _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="DescriptionBuffer"/> class.
    /// </summary>
    /// <param name="activeSpace">The active Space, whose purge discards every session.</param>
    /// <param name="session">The Session, whose end discards every session.</param>
    /// <param name="http">The API client.</param>
    /// <param name="merge">The merge port.</param>
    /// <param name="sync">The tab's sync channel.</param>
    internal DescriptionBuffer(ActiveSpaceState activeSpace, SessionState session, HttpClient http, ITextMergeStrategy merge, SyncConnection sync)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);
        ArgumentNullException.ThrowIfNull(session);

        _http = http;
        _merge = merge;
        _sync = sync;
        _session = session;
        _spacePurge = activeSpace.RegisterPurge(Purge);
        _sessionPurge = session.RegisterPurge(() =>
        {
            Purge();
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// The Task's session in the Space: the one held, when one is, or a new one.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The session.</returns>
    internal DescriptionSession SessionFor(Guid spaceId, Guid taskId)
    {
        if (_sessions.TryGetValue(taskId, out var held) && held.SpaceId == spaceId && StillOpen(held))
        {
            return held;
        }

        var mark = _session.Mark();
        var session = new DescriptionSession(_http, _merge, _sync, spaceId, taskId, Release, () => _session.Holds(mark));

        _sessions[taskId] = session;

        return session;
    }

    /// <summary>
    /// The person's own text on a Task that the server never admitted, taken from its field first, or <c>null</c>.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>The text, or <c>null</c>.</returns>
    internal string? Unsaved(Guid taskId) => _sessions.TryGetValue(taskId, out var held) && !held.Discarded ? held.Unsaved() : null;

    /// <summary>
    /// The panel let the session go: dropped, with its lease, when nothing in it is left to send or to show.
    /// </summary>
    /// <param name="session">The session.</param>
    internal void Release(DescriptionSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.Settled && !session.Deleted && !session.Discarded && !session.Demoted)
        {
            return;
        }

        session.Leave();

        if (_sessions.TryGetValue(session.TaskId, out var held) && ReferenceEquals(held, session))
        {
            _sessions.Remove(session.TaskId);
        }
    }

    /// <summary>
    /// The panel that showed the session's failure closed: dropped, with what it held, which the panel kept on screen.
    /// </summary>
    /// <param name="session">The session.</param>
    internal void Drop(DescriptionSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.Leave();
        session.Discard();

        if (_sessions.TryGetValue(session.TaskId, out var held) && ReferenceEquals(held, session))
        {
            _sessions.Remove(session.TaskId);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _spacePurge.Dispose();
        _sessionPurge.Dispose();
    }

    private static bool StillOpen(DescriptionSession session) => !session.Discarded && !session.Deleted && !session.Demoted;

    private void Purge()
    {
        foreach (var session in _sessions.Values)
        {
            session.Discard();
        }

        _sessions.Clear();
    }
}
