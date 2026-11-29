using System.Collections.Concurrent;

namespace Yello.Tests.Client;

/// <summary>
/// The sync channel on the fake: the frames the page sent, the sockets it opened and closed, and the controls a case uses to
/// hold the next <c>changes</c> frame, refuse the next <c>join</c> at the editors-per-Task bound, deliver another editor's
/// change as <c>arrived</c>, or close the socket with a reason.
/// </summary>
/// <remarks>
/// <para>
/// <b>Inert until routed.</b> These are the case-facing controls only. Routing them through
/// <c>page.RouteWebSocketAsync</c> on the channel's <c>wss</c> URL, and backing <c>join</c>, <c>changes</c> and
/// <c>arrived</c> with the same per-Task replica of the real strategy the REST description routes use, is the develop
/// phase's; until then nothing populates <see cref="SyncFramesSent"/> and the cases that read it fail.
/// </para>
/// <para>
/// <b>Frames are recorded as the page sent them</b>, as JSON text, so a case reads their <c>type</c> and payload exactly as
/// the Host would.
/// </para>
/// </remarks>
internal sealed partial class FakeYelloApi
{
    private readonly ConcurrentQueue<string> _syncFrames = new();

    private readonly ConcurrentQueue<string> _syncUrls = new();

    private readonly ConcurrentQueue<(Guid TaskId, string Text)> _pendingArrivals = new();

    private TaskEditHold? _changesFrameHold;

    /// <summary>
    /// Every frame the page sent on any socket, in order, as JSON text.
    /// </summary>
    public IReadOnlyList<string> SyncFramesSent => [.. _syncFrames];

    /// <summary>
    /// The URL of every socket the page opened, in order.
    /// </summary>
    public IReadOnlyList<string> SyncUrls => [.. _syncUrls];

    /// <summary>
    /// How many sockets the page has open now.
    /// </summary>
    public int OpenSyncSockets => _syncUrls.Count - SyncSocketsClosed;

    /// <summary>
    /// How many sockets the page opened and then closed, or the fake closed.
    /// </summary>
    public int SyncSocketsClosed { get; set; }

    /// <summary>
    /// When set, the next <c>join</c> is answered <c>edit-refused</c> at the editors-per-Task bound of 10.
    /// </summary>
    public bool RefuseTheNextJoinAtTheBound { get; set; }

    /// <summary>
    /// Another editor's text waiting to be delivered as <c>arrived</c> on the Task's open editing lease.
    /// </summary>
    public IReadOnlyList<(Guid TaskId, string Text)> PendingArrivals => [.. _pendingArrivals];

    /// <summary>
    /// The close the next socket event delivers, if one is armed: a code and its stable reason.
    /// </summary>
    public (int Code, string Reason)? ArmedClose { get; private set; }

    /// <summary>
    /// The armed hold on the next <c>changes</c> frame, if any.
    /// </summary>
    public TaskEditHold? ChangesFrameHold => _changesFrameHold;

    /// <summary>
    /// The frames of one <c>type</c> the page sent, in order.
    /// </summary>
    /// <param name="type">The frame type.</param>
    /// <returns>The frames, as JSON text.</returns>
    public IReadOnlyList<string> SyncFramesOfType(string type) =>
        [.. _syncFrames.Where(frame => frame.Contains($"\"type\":\"{type}\"", StringComparison.Ordinal))];

    /// <summary>
    /// Holds the <b>next</b> <c>changes</c> frame unanswered until <see cref="ReleaseChangesFrame"/>.
    /// </summary>
    /// <returns>A task that completes when the held frame has arrived.</returns>
    public Task HoldChangesFrameAsync()
    {
        var hold = new TaskEditHold();

        _changesFrameHold = hold;

        return hold.Arrived.Task;
    }

    /// <summary>
    /// Lets the held <c>changes</c> frame be answered.
    /// </summary>
    public void ReleaseChangesFrame() => _changesFrameHold?.Released.TrySetResult(TaskEditOutcome.Admitted);

    /// <summary>
    /// Queues another editor's insertion of <paramref name="text"/> at the start of the Task's description, delivered as an
    /// <c>arrived</c> frame to the page's editing lease on that Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="text">The other editor's text.</param>
    public void ArriveFromAnotherEditor(Guid taskId, string text) => _pendingArrivals.Enqueue((taskId, text));

    /// <summary>
    /// Arms a close of the page's open socket with a code and its stable reason.
    /// </summary>
    /// <param name="code">The WebSocket close status.</param>
    /// <param name="reason">The reason.</param>
    public void CloseSync(int code, string reason) => ArmedClose = (code, reason);
}
