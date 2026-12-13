namespace Yello.Host;

/// <summary>
/// Decides whether a rate-limit refusal is the first of its partition in the current window, and so is logged.
/// </summary>
/// <remarks>
/// <para>
/// <b>A line means "one partition was refused at least once in one window"</b>, so the alert counts how many callers hit
/// a limit and for how long, not how hard they pushed.
/// </para>
/// <para>
/// <b>Bounded, with no timer</b>: entries whose window has ended are dropped on the next call, so nothing wakes while the
/// Host is idle. The partition is only a key here and never reaches the log.
/// </para>
/// </remarks>
/// <param name="time">The clock the current instant is read from.</param>
/// <param name="window">How long a partition stays quiet after its line.</param>
internal sealed class RefusalLogThrottle(TimeProvider time, TimeSpan window)
{
    private readonly Dictionary<(string Limit, string Partition), DateTimeOffset> _quietUntil = [];

    private readonly Lock _gate = new();

    private DateTimeOffset _earliestEnd = DateTimeOffset.MaxValue;

    /// <summary>
    /// Gets how many partition-windows are remembered.
    /// </summary>
    internal int Tracked
    {
        get
        {
            lock (_gate)
            {
                return _quietUntil.Count;
            }
        }
    }

    /// <summary>
    /// Whether this refusal is the first of its partition in the current window.
    /// </summary>
    /// <param name="limit">The limit's name.</param>
    /// <param name="partition">The partition the limit counted the request in.</param>
    /// <returns><c>true</c> when the refusal is to be logged.</returns>
    internal bool ShouldLog(string limit, string partition)
    {
        var now = time.GetUtcNow();

        lock (_gate)
        {
            if (now >= _earliestEnd)
            {
                Forget(now);
            }

            if (_quietUntil.TryGetValue((limit, partition), out var until) && now < until)
            {
                return false;
            }

            var end = now + window;

            _quietUntil[(limit, partition)] = end;
            _earliestEnd = end < _earliestEnd ? end : _earliestEnd;

            return true;
        }
    }

    private void Forget(DateTimeOffset now)
    {
        _earliestEnd = DateTimeOffset.MaxValue;

        foreach (var (key, until) in _quietUntil.ToList())
        {
            if (until <= now)
            {
                _quietUntil.Remove(key);
            }
            else if (until < _earliestEnd)
            {
                _earliestEnd = until;
            }
            else
            {
                // Still quiet, and not the earliest to end.
            }
        }
    }
}
