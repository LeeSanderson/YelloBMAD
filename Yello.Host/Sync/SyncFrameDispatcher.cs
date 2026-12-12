using System.Text.Json;
using Yello.Contracts;
using Yello.Contracts.Sync;

namespace Yello.Host.Sync;

/// <summary>
/// Judges and serves one inbound frame: a named member of the request pipeline, which does for each frame what the
/// pipeline does for each request - the capability against the lease's Role, the refusal recorded, and a persisting frame
/// in its own scope and unit of work.
/// </summary>
/// <remarks>
/// <para>
/// <b>The lease is checked first</b>, by the connection, in memory. A frame that persists then opens its own unit of work
/// from the resolver with the lease's Account and Space; no Membership there ends the connection <c>access-ended</c> and the
/// frame is dropped. The description append re-reads the author's Membership under the Memberships lock, so a removal or
/// demotion that commits first wins even when its push has not arrived.
/// </para>
/// <para>
/// <b>Durable before broadcast.</b> The answer and the other editors' <c>arrived</c> frames are sent only after the unit of
/// work commits.
/// </para>
/// <para>
/// <b>Nothing here logs a payload</b>: the Space and the frame's type, never a change, a description or a title. A type the
/// client made up is logged as <c>unknown</c>.
/// </para>
/// <para>
/// The steps are nested types only to keep each inside its dependency budget (S1200); they are still this member.
/// </para>
/// </remarks>
/// <param name="scopes">Opens each frame's scope.</param>
/// <param name="registry">The editing leases and the other editors.</param>
/// <param name="logger">The channel's log.</param>
internal sealed partial class SyncFrameDispatcher(IServiceScopeFactory scopes, SyncLeaseRegistry registry, ILogger<SyncFrameDispatcher> logger)
{
    private const string UnknownFrameType = "unknown";

    private readonly Joining _joining = new(scopes, registry, new Judge(scopes, logger), logger);

    private readonly Writing _writing = new(scopes, registry, new Judge(scopes, logger), logger);

    private readonly Presence _presence = new(scopes, registry, logger);

    /// <summary>
    /// The registry the dispatcher serves frames against, which each connection it serves also reports to.
    /// </summary>
    internal SyncLeaseRegistry Registry => registry;

    /// <summary>
    /// Serves one text frame on a connection whose lease stands.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="message">The frame's UTF-8 bytes.</param>
    /// <returns>A task.</returns>
    internal async Task DispatchAsync(SyncConnection connection, ReadOnlyMemory<byte> message)
    {
        var type = UnknownFrameType;

        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;

            type = KnownTypeOf(root);
            SyncLog.FrameReceived(logger, connection.Lease.SpaceId, type);

            if (type == SyncFrameTypes.Ping)
            {
                connection.Send(new PongFrame());
            }
            else if (type == SyncFrameTypes.Join)
            {
                await _joining.JoinAsync(connection, root.Deserialize<JoinFrame>(SyncJson.Options)!.TaskId).ConfigureAwait(false);
            }
            else if (type == SyncFrameTypes.Leave)
            {
                _joining.Leave(connection, root.Deserialize<LeaveFrame>(SyncJson.Options)!.TaskId);
            }
            else if (type == SyncFrameTypes.Changes)
            {
                await _writing.ChangesAsync(connection, root.Deserialize<ChangesFrame>(SyncJson.Options)!, message.Length).ConfigureAwait(false);
            }
            else if (type == SyncFrameTypes.Present)
            {
                await _presence.PresentAsync(connection, root.Deserialize<PresentFrame>(SyncJson.Options)!.TaskId).ConfigureAwait(false);
            }
            else if (type == SyncFrameTypes.Absent)
            {
                _presence.Absent(connection, root.Deserialize<AbsentFrame>(SyncJson.Options)!.TaskId);
            }
            else
            {
                Judge.Refuse(connection, logger, type, taskId: null, ProblemTypes.InvalidSyncFrame);
            }
        }
        catch (JsonException)
        {
            Judge.Refuse(connection, logger, type, taskId: null, ProblemTypes.InvalidSyncFrame);
        }
    }

    private static string KnownTypeOf(JsonElement root)
    {
        var claimed = root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("type", out var element)
            && element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;

        string[] known = [SyncFrameTypes.Join, SyncFrameTypes.Leave, SyncFrameTypes.Changes, SyncFrameTypes.Ping, SyncFrameTypes.Present, SyncFrameTypes.Absent];

        return Array.Find(known, candidate => string.Equals(candidate, claimed, StringComparison.Ordinal)) ?? UnknownFrameType;
    }
}
