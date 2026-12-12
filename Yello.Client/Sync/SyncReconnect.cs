namespace Yello.Client.Sync;

/// <summary>
/// The channel's way back after a loss: a capped backoff that starts over once a socket is welcomed, inside a
/// reconnection window that starts with the loss. Once the window has run out the channel fails and waits for the person's
/// Try again; nothing retries in silence for ever.
/// </summary>
internal sealed class SyncReconnect
{
    private const int DoublingAttempts = 3;

    private const int LongestBackoffSeconds = 30;

    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private bool _atOnceBefore;

    /// <summary>
    /// An attempt is wanted now: the network came back during the backoff, or the person asked to try again.
    /// </summary>
    internal void Wake() => _wake.TrySetResult();

    /// <summary>
    /// Attempts, and attempts again after each loss, until the channel ends for good or <paramref name="current"/> stops
    /// holding.
    /// </summary>
    /// <param name="attempt">Connects and reads until the socket closes.</param>
    /// <param name="current">Whether the run is still the tab's.</param>
    /// <param name="status">Where the channel stands.</param>
    /// <param name="lost">Told each time the channel is not open.</param>
    /// <param name="endings">Told once the channel has ended for good, with what ended.</param>
    /// <param name="lifetime">The Space's lifetime.</param>
    /// <returns>A task.</returns>
    internal async Task RunAsync(Func<Task<SyncOutcome>> attempt, Func<bool> current, SyncStatus status, Action lost, SyncEndings endings, CancellationToken lifetime)
    {
        var attempts = 0;

        _atOnceBefore = false;
        Task? windowEnds = null;

        while (current())
        {
            var outcome = await attempt().ConfigureAwait(false);

            if (!current())
            {
                return;
            }

            lost();

            if (outcome.Final)
            {
                endings.Finish(outcome.Ending, status);
                return;
            }

            // A welcomed socket's loss starts the backoff and the window over; an attempt that failed does neither.
            attempts = outcome.Welcomed ? 0 : attempts;
            windowEnds = outcome.Welcomed || windowEnds is null ? Task.Delay(status.Timings.Window, lifetime) : windowEnds;

            if (status.State != SyncState.Failed)
            {
                status.Down();
            }

            if (!SkipsBackoff(outcome) && !await WaitToAttemptAsync(BackoffAfter(attempts++), windowEnds, current, status, lifetime).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Waits out the backoff while the window lasts; once it has run out, the channel fails and waits for Try again.
    /// </summary>
    /// <returns>Whether to attempt again.</returns>
    private async Task<bool> WaitToAttemptAsync(TimeSpan backoff, Task windowEnds, Func<bool> current, SyncStatus status, CancellationToken lifetime)
    {
        if (status.State != SyncState.Failed && await WaitAsync(Task.Delay(backoff, lifetime), windowEnds).ConfigureAwait(false))
        {
            return true;
        }

        if (!current())
        {
            return false;
        }

        status.Failed();

        return await WaitAsync(Task.Delay(Timeout.InfiniteTimeSpan, lifetime), null).ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for <paramref name="delay"/> or a wake.
    /// </summary>
    /// <returns><c>false</c> when <paramref name="windowEnds"/> ended first, or the Space was left.</returns>
    private async Task<bool> WaitAsync(Task delay, Task? windowEnds)
    {
        var wake = _wake.Task;
        var first = windowEnds is null
            ? await Task.WhenAny(delay, wake).ConfigureAwait(false)
            : await Task.WhenAny(windowEnds, delay, wake).ConfigureAwait(false);

        if (first == wake)
        {
            _wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            return true;
        }

        return first == delay && !delay.IsCanceled;
    }

    /// <summary>
    /// Whether the next attempt goes at once. Only the first of consecutive at-once closes skips the backoff: a server that
    /// sheds the tab each time it catches up would otherwise be asked again in a tight loop.
    /// </summary>
    private bool SkipsBackoff(SyncOutcome outcome)
    {
        var atOnce = outcome.AtOnce && !_atOnceBefore;

        _atOnceBefore = outcome.AtOnce;

        return atOnce;
    }

    // 1 s, 2 s, 4 s, then the cap.
    private static TimeSpan BackoffAfter(int attempts) =>
        TimeSpan.FromSeconds(attempts < DoublingAttempts ? 1 << attempts : LongestBackoffSeconds);
}
