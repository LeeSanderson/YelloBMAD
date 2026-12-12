namespace Yello.Contracts.Sync;

/// <summary>
/// <c>tasks-changed { taskIds }</c>: Tasks of the connection's Space whose Board-visible fields changed in a committed write.
/// </summary>
/// <remarks>
/// <b>Ids only.</b> A Board shows that something changed and offers a Refresh; what changed is read over REST, under the
/// reader's own authority, so no title, field, author or Project ever travels here.
/// </remarks>
/// <param name="TaskIds">The Tasks.</param>
public sealed record TasksChangedFrame(IReadOnlyList<Guid> TaskIds)
{
    /// <summary>
    /// The frame's type.
    /// </summary>
    public string Type { get; init; } = SyncFrameTypes.TasksChanged;
}
