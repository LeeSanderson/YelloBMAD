using Yello.Client.Spaces;

namespace Yello.Client.Sync;

/// <summary>
/// Other people's Task changes in the active Space, as the channel's <c>tasks-changed</c> names them: collected, and
/// counted once they settle, for the Board and the List to offer a reread. Space-scoped state, purged with the Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>A count, never one sentence per Task.</b> A Board of 5,000 Tasks watched by 50 Sessions sees changes faster than any
/// screen reader can say them, so a sentence per Task would drown the page; saying nothing would leave it silently stale.
/// What is said is how many Tasks changed, once the changes have stopped arriving for <see cref="SyncTimings.Summary"/>.
/// </para>
/// <para>
/// <b>The tab's own writes are not news to it.</b> The server tells every connection of the Space, the writer's included,
/// so a Task this tab wrote is left out of the count that settles after it.
/// </para>
/// <para>
/// <b>Nothing is applied.</b> The frame carries ids only; the surface rereads when the person asks it to.
/// </para>
/// </remarks>
public sealed class TaskChanges : IDisposable
{
    private readonly HashSet<Guid> _collected = [];

    private readonly HashSet<Guid> _counted = [];

    private readonly IDisposable _purgeRegistration;

    private readonly TimeSpan _settle;

    private readonly OwnTaskWrites _own;

    private CancellationTokenSource _settling = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TaskChanges"/> class.
    /// </summary>
    /// <param name="activeSpace">The active Space, whose purge drops everything collected.</param>
    /// <param name="status">The channel's state, whose timings set how long changes settle.</param>
    /// <param name="own">The Tasks this tab has written to.</param>
    public TaskChanges(ActiveSpaceState activeSpace, SyncStatus status, OwnTaskWrites own)
    {
        ArgumentNullException.ThrowIfNull(activeSpace);
        ArgumentNullException.ThrowIfNull(status);

        _settle = status.Timings.Summary;
        _own = own;
        _purgeRegistration = activeSpace.RegisterPurge(Purge);
    }

    /// <summary>
    /// Raised when a count settled, or the count was cleared.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised when the channel says a Task was deleted, for the surface that has it open.
    /// </summary>
    public event EventHandler<TaskDeletedEventArgs>? Deleted;

    /// <summary>
    /// Gets how many distinct Tasks other people changed since the surface last reread.
    /// </summary>
    public int Count => _counted.Count;

    /// <summary>
    /// Gets how many times a count has settled: a surface says the count once for each.
    /// </summary>
    public int Settled { get; private set; }

    /// <inheritdoc />
    public void Dispose()
    {
        _purgeRegistration.Dispose();
        _settling.Cancel();
        _settling.Dispose();
    }

    /// <summary>
    /// The surface reread: everything counted so far is in what it now shows.
    /// </summary>
    public void Clear()
    {
        _collected.Clear();
        _counted.Clear();
        Restart();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// A Task the channel says was deleted.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    internal void TakeDeleted(Guid taskId) => Deleted?.Invoke(this, new TaskDeletedEventArgs(taskId));

    /// <summary>
    /// Tasks the channel says changed; the wait for them to settle starts again.
    /// </summary>
    /// <param name="taskIds">The Tasks.</param>
    internal void Take(IEnumerable<Guid> taskIds)
    {
        _collected.UnionWith(taskIds);
        _ = SettleAsync(Restart());
    }

    private CancellationToken Restart()
    {
        var ending = _settling;

        _settling = new CancellationTokenSource();
        ending.Cancel();
        ending.Dispose();

        return _settling.Token;
    }

    private async Task SettleAsync(CancellationToken settling)
    {
        try
        {
            await Task.Delay(_settle, settling).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _collected.ExceptWith(_own.Take());

        var before = _counted.Count;

        _counted.UnionWith(_collected);
        _collected.Clear();

        if (_counted.Count == before)
        {
            return;
        }

        Settled++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Silent: every reader is Space-scoped and drops its own state in the same purge.
    private void Purge()
    {
        _collected.Clear();
        _counted.Clear();
        _own.Take();
        Restart();
    }
}
