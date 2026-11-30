using Microsoft.Playwright;

namespace Yello.Tests.Client;

/// <summary>
/// One sync channel shared by several pages, so two editors can edit one Task: one real-strategy replica per Task, editing
/// leases per socket, admitted changes relayed to the other sockets, an injected one-way delay in each direction, and remote
/// edits anywhere in the text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not built yet.</b> Every member that would route or edit throws with that reason, so a case that uses the hub is red for
/// it and never passes vacuously. Build it behind these members; a single page keeps using <see cref="FakeYelloApi"/>'s own
/// channel unchanged.
/// </para>
/// <para>
/// <b>Latency is the hub's own awaited delay</b> before it forwards a frame, never a delay in the test.
/// </para>
/// </remarks>
internal sealed class FakeSyncHub
{
    private readonly string _notBuilt = "The shared sync hub is not built yet.";

    /// <summary>
    /// The delay before a frame a page sent reaches the hub.
    /// </summary>
    public TimeSpan Upstream { get; set; }

    /// <summary>
    /// The delay before a frame the hub sends reaches a page.
    /// </summary>
    public TimeSpan Downstream { get; set; }

    /// <summary>
    /// When set, every <c>changes</c> frame is held unanswered until it is cleared, so a case can show typing renders without
    /// the network.
    /// </summary>
    public bool HoldEveryChangesFrame { get; set; }

    /// <summary>
    /// Routes <paramref name="page"/>'s sync channel to this hub, with <paramref name="api"/> serving its REST routes.
    /// </summary>
    /// <param name="api">The page's fake API.</param>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    public Task ConnectAsync(FakeYelloApi api, IPage page) => throw new InvalidOperationException(_notBuilt);

    /// <summary>
    /// Another editor inserts <paramref name="text"/> at a UTF-16 index of the Task's text. Relayed, it reaches every page
    /// joined to the Task as <c>arrived</c>; not relayed, it waits in the Task's replica for the next answer's <c>missing</c>.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="index">Where in the hub's text.</param>
    /// <param name="text">The text.</param>
    /// <param name="relay">Whether to relay it now.</param>
    public void Insert(Guid taskId, int index, string text, bool relay = true) => throw new InvalidOperationException(_notBuilt);

    /// <summary>
    /// Another editor deletes a UTF-16 range of the Task's text, relayed to every page joined to the Task.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="index">Where the range starts.</param>
    /// <param name="length">How long it is.</param>
    public void Delete(Guid taskId, int index, int length) => throw new InvalidOperationException(_notBuilt);

    /// <summary>
    /// Sends <c>task-deleted { taskId }</c> to every page joined to the Task and releases their leases.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    public void EndTask(Guid taskId) => throw new InvalidOperationException(_notBuilt);

    /// <summary>
    /// The Task's text in the hub's replica.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <returns>The text.</returns>
    public string TextOf(Guid taskId) => throw new InvalidOperationException(_notBuilt);
}
