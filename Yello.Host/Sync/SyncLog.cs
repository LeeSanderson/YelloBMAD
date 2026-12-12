namespace Yello.Host.Sync;

/// <summary>
/// Source-generated log messages for the sync channel.
/// </summary>
/// <remarks>
/// <b>EventIds 1050-1058 and 1060. The Space and the frame type, never a payload</b>: no description, change, title, Space name or
/// address reaches a line. A frame type the client invented is logged as <c>unknown</c>, never echoed. The event's
/// name leads each message the suites read, as <c>MembershipChangedPublished</c>'s does.
/// </remarks>
internal static partial class SyncLog
{
    [LoggerMessage(
        EventId = 1050,
        Level = LogLevel.Information,
        Message = "SyncConnectionOpened: a sync connection opened in Space {SpaceId}.")]
    internal static partial void ConnectionOpened(ILogger logger, Guid spaceId);

    [LoggerMessage(
        EventId = 1051,
        Level = LogLevel.Debug,
        Message = "A {FrameType} frame arrived in Space {SpaceId}.")]
    internal static partial void FrameReceived(ILogger logger, Guid spaceId, string frameType);

    [LoggerMessage(
        EventId = 1052,
        EventName = "SyncLeaseInvalidated",
        Level = LogLevel.Information,
        Message = "SyncLeaseInvalidated: a sync lease in Space {SpaceId} was invalidated ({Reason}).")]
    internal static partial void LeaseInvalidated(ILogger logger, Guid spaceId, string reason);

    [LoggerMessage(
        EventId = 1053,
        Level = LogLevel.Information,
        Message = "SyncConnectionClosed: a sync connection in Space {SpaceId} closed ({Reason}).")]
    internal static partial void ConnectionClosed(ILogger logger, Guid spaceId, string reason);

    [LoggerMessage(
        EventId = 1054,
        Level = LogLevel.Information,
        Message = "A {FrameType} frame in Space {SpaceId} was refused ({Problem}).")]
    internal static partial void FrameRefused(ILogger logger, Guid spaceId, string frameType, string problem);

    [LoggerMessage(
        EventId = 1055,
        Level = LogLevel.Warning,
        Message = "Deciding what a Membership change in Space {SpaceId} means for its sync leases failed; they were closed.")]
    internal static partial void InvalidationFailed(ILogger logger, Guid spaceId, Exception exception);

    [LoggerMessage(
        EventId = 1056,
        Level = LogLevel.Error,
        Message = "A frame in Space {SpaceId} could not be served; the connection was closed.")]
    internal static partial void FrameFailed(ILogger logger, Guid spaceId, Exception exception);

    [LoggerMessage(
        EventId = 1057,
        Level = LogLevel.Information,
        Message = "A sync upgrade was refused before any Space was resolved ({Problem}).")]
    internal static partial void UpgradeRefused(ILogger logger, string problem);

    [LoggerMessage(
        EventId = 1058,
        EventName = "SyncTaskEnded",
        Level = LogLevel.Information,
        Message = "SyncTaskEnded: an editing lease on Task {TaskId} in Space {SpaceId} ended because the Task was deleted.")]
    internal static partial void TaskEnded(ILogger logger, Guid spaceId, Guid taskId);

    [LoggerMessage(
        EventId = 1060,
        EventName = "SyncTasksChanged",
        Level = LogLevel.Information,
        Message = "SyncTasksChanged: a {FrameType} frame naming {Count} Tasks went to {Connections} connections in Space {SpaceId}.")]
    internal static partial void TasksChanged(ILogger logger, Guid spaceId, string frameType, int count, int connections);
}
