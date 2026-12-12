using Yello.Client.Spaces;
using Yello.Contracts.Sync;

namespace Yello.Client.Sync;

/// <summary>
/// Who else has each Task of the active Space open, as the channel last said, and the one Task this tab has open.
/// Space-scoped state, purged with the Space.
/// </summary>
/// <remarks>
/// Each <c>presence</c> frame is the whole state for its Task, so it replaces what was held rather than adding to it, and a
/// frame for a departed Space never reaches here: the channel drops it by its generation.
/// </remarks>
public sealed class TaskPresence : IDisposable
{
    private readonly Dictionary<Guid, IReadOnlyList<Guid>> _others = [];

    private readonly IDisposable _purgeRegistration;

    private CancellationTokenSource _pace = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TaskPresence"/> class.
    /// </summary>
    /// <param name="activeSpace">The active Space, whose purge drops everything held.</param>
    public TaskPresence(ActiveSpaceState activeSpace)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);

        _purgeRegistration = activeSpace.RegisterPurge(Purge);
    }

    /// <summary>
    /// Raised when who is here changed on any Task, or the Task this tab has open changed.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets the Task this tab has open, or <c>null</c>.
    /// </summary>
    public Guid? Own { get; private set; }

    /// <summary>
    /// Gets a value indicating whether what the channel last said about who is here still stands: false from a lost
    /// connection until the reconnect's snapshot has been read, so nothing settles on, or says, a count the gap emptied.
    /// </summary>
    public bool Known { get; private set; } = true;

    /// <summary>
    /// Gets a value indicating whether the tab is hidden: a hidden tab is not "here", whatever it has open.
    /// </summary>
    internal bool Hidden { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the tab is here on a Task: one is open and the tab is not hidden.
    /// </summary>
    internal bool Here => Own is not null && !Hidden;

    /// <summary>
    /// Gets a token cancelled whenever <see cref="Here"/> may have changed, so the heartbeat takes up the pace it now calls
    /// for.
    /// </summary>
    internal CancellationToken Pace => _pace.Token;

    /// <summary>
    /// The other people's Memberships with the Task open, never this Account's own.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>Their Memberships.</returns>
    public IReadOnlyList<Guid> OthersOn(Guid taskId) => _others.GetValueOrDefault(taskId) ?? [];

    /// <summary>
    /// How many distinct people have the Task open, this tab's person included when it has it open.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>The count; zero for nobody.</returns>
    public int CountOn(Guid taskId) => OthersOn(taskId).Count + (Own == taskId ? 1 : 0);

    /// <inheritdoc />
    public void Dispose()
    {
        _purgeRegistration.Dispose();
        _pace.Dispose();
    }

    /// <summary>
    /// Takes a Task's whole state from the channel.
    /// </summary>
    /// <param name="frame">The frame.</param>
    public void Take(PresenceFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (frame.Others.Count == 0)
        {
            _others.Remove(frame.TaskId);
        }
        else
        {
            _others[frame.TaskId] = [.. frame.Others.Distinct()];
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Marks the Task this tab has open, or none.
    /// </summary>
    /// <param name="taskId">The Task, or <c>null</c>.</param>
    internal void MarkOwn(Guid? taskId)
    {
        if (Own == taskId)
        {
            return;
        }

        Own = taskId;
        Repace();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The channel went: what it said is no longer known, and the snapshot after the reconnect says it again. The Task this
    /// tab has open stays, so the reconnect can say it.
    /// </summary>
    internal void Forget()
    {
        if (_others.Count == 0 && !Known)
        {
            return;
        }

        _others.Clear();
        Known = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The reconnect's snapshot has been read: what the channel says from now on stands again.
    /// </summary>
    internal void Know()
    {
        if (Known)
        {
            return;
        }

        Known = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The tab was hidden or shown again.
    /// </summary>
    /// <param name="hidden">Whether it is hidden.</param>
    internal void Hide(bool hidden)
    {
        if (Hidden == hidden)
        {
            return;
        }

        Hidden = hidden;
        Repace();
    }

    private void Repace()
    {
        var ending = _pace;

        _pace = new CancellationTokenSource();
        ending.Cancel();
        ending.Dispose();
    }

    // Silent: everything that listens is Space-scoped too and drops its own state in the same purge.
    private void Purge()
    {
        _others.Clear();
        Known = true;

        if (Own is not null)
        {
            Own = null;
            Repace();
        }
    }
}
