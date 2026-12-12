namespace Yello.Client.Sync;

/// <summary>
/// How long the channel and its surfaces wait for each thing. Every wait is a <see cref="Task.Delay(TimeSpan)"/> or a
/// timeout on one awaited task, never a timer, so a test drives them all with the browser's clock.
/// </summary>
public sealed class SyncTimings
{
    /// <summary>
    /// Gets how long the channel must stay down before a surface says so.
    /// </summary>
    public TimeSpan Grace { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets how long the channel waits for anything to arrive after its own <c>ping</c> while the tab has a Task open:
    /// above the 3 s beat, and below the server's 8 s Presence silence plus a beat.
    /// </summary>
    public TimeSpan SilenceWhilePresent { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Gets how long the channel waits for anything to arrive after its own <c>ping</c> otherwise: above the 30 s beat and
    /// the server's own 60 s idle close.
    /// </summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(65);

    /// <summary>
    /// Gets how long a batch of changes waits for its answer before the connection is taken as lost.
    /// </summary>
    public TimeSpan Answer { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets how long the channel keeps reconnecting on its own once it is down. Never less than five minutes: that is the gap
    /// a person's unsent text must survive.
    /// </summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets how long other people's Task changes are collected before the Board or the List says how many there were.
    /// </summary>
    public TimeSpan Summary { get; init; } = TimeSpan.FromSeconds(5);
}
