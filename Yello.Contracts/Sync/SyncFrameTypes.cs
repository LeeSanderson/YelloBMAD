namespace Yello.Contracts.Sync;

/// <summary>
/// The <c>type</c> every frame carries, which is how frames are told apart. A refusal's problem travels in a separate
/// <c>problem</c> member, never in <c>type</c>.
/// </summary>
public static class SyncFrameTypes
{
    /// <summary>
    /// Inbound: asks for an editing lease on one Task.
    /// </summary>
    public static string Join => "join";

    /// <summary>
    /// Inbound: releases an editing lease.
    /// </summary>
    public static string Leave => "leave";

    /// <summary>
    /// Inbound: a batch of encoded merge changes to a joined Task.
    /// </summary>
    public static string Changes => "changes";

    /// <summary>
    /// Inbound: the application heartbeat.
    /// </summary>
    public static string Ping => "ping";

    /// <summary>
    /// Outbound: the first frame on every connection.
    /// </summary>
    public static string Welcome => "welcome";

    /// <summary>
    /// Outbound: an editing lease granted, with the identity and state the editor starts from.
    /// </summary>
    public static string Joined => "joined";

    /// <summary>
    /// Outbound: what a <see cref="Changes"/> batch came to, after it committed.
    /// </summary>
    public static string Answer => "answer";

    /// <summary>
    /// Outbound: another editor's committed changes to a joined Task.
    /// </summary>
    public static string Arrived => "arrived";

    /// <summary>
    /// Outbound: an editing lease refused at a bound; read access is unaffected.
    /// </summary>
    public static string EditRefused => "edit-refused";

    /// <summary>
    /// Outbound: a frame refused; the connection stays.
    /// </summary>
    public static string Refused => "refused";

    /// <summary>
    /// Outbound: the answer to <see cref="Ping"/>.
    /// </summary>
    public static string Pong => "pong";

    /// <summary>
    /// Outbound: a joined Task was deleted and its editing lease has ended; the connection stays.
    /// </summary>
    public static string TaskDeleted => "task-deleted";

    /// <summary>
    /// Inbound: this tab has one Task open; it replaces any Task the connection was present on.
    /// </summary>
    public static string Present => "present";

    /// <summary>
    /// Inbound: this tab closed the Task it was present on.
    /// </summary>
    public static string Absent => "absent";

    /// <summary>
    /// Outbound: who else has one Task open, as the full state for that Task.
    /// </summary>
    public static string Presence => "presence";

    /// <summary>
    /// Outbound: Tasks of the Space whose Board-visible fields changed, by id only.
    /// </summary>
    public static string TasksChanged => "tasks-changed";
}
