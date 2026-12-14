using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

public abstract partial class ActiveSpaceEndpointTests
{

    /// <summary>
    /// The holder's demotion of a Member to Viewer, uncommitted, in the product's statement shape: one guarded row that keeps
    /// its Space, so the policy's update predicate admits it under the holder's key. Roles are stored by name.
    /// </summary>
    internal static async Task DemoteMemberToViewerUncommittedAsync(SqlConnection holder, DbTransaction held, Guid membershipId, CancellationToken cancellationToken)
    {
        await using DbCommand command = holder.CreateCommand();

        command.Transaction = held;
        command.CommandText = "UPDATE dbo.[Membership] SET Role = N'Viewer' WHERE Id = @id AND Role = N'Member'";
        command.Parameters.Add(new SqlParameter("@id", membershipId));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellationToken));
    }
}

/// <summary>
/// Both orderings of an in-flight description append against the removal of its author, forced by the database, never by
/// time. The append takes the Space's Memberships application lock (<c>Yello/Memberships/{spaceId:D}</c>) <b>Shared</b> and
/// re-reads the author's Membership and Role under it before it takes the Task row; a removal takes the same lock
/// <b>Exclusive</b>. So whichever commits first decides, and a test decides which that is by holding a lock and waiting on
/// <c>LCK_M_%</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Admitted, then revoked:</b> the Task row is held (<see cref="TaskDescriptionSliceWire.HoldTaskAsync"/>), so the append
/// blocks after its Shared lock; the removal then blocks behind that Shared lock; the Task row is released. The change
/// commits, then the removal. <b>Revoked, then arrives:</b> the Memberships lock is held Exclusive in a test transaction that
/// deletes the Membership; the append blocks on it; the transaction commits; the append finds no Membership.
/// </para>
/// <para>
/// <b>The REST route gets the same protection</b>, because the check is in the store; its two orderings need no socket and
/// are the first to activate.
/// </para>
/// <para>
/// <b>Seed constraints.</b> As <c>ActiveSpaceEndpointTests.Sync.cs</c>: the Space, its Owner, one Status and the Member are
/// seeded under the Space's key; the Task and every description row are the product's. The holder's statements are the
/// product's shapes: <c>DELETE FROM dbo.[Membership] WHERE Id = @id</c> and the Role <c>UPDATE</c> of one row.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceSyncTests
{
    /// <summary>
    /// Admitted, then revoked, over the channel: the Member's <c>changes</c> frame takes the Memberships lock Shared and
    /// waits on the held Task row; the Owner's removal of the Member waits on the Memberships lock; the Task row is released.
    /// The change is answered and stays in the log (a removal never erases what its subject wrote); the removal answers
    /// <c>204</c>; the socket then closes <c>4403 access-ended</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-9")]
    [Trait("BurnIn", "100x")]
    public async Task Admitted_then_revoked_the_change_is_kept_and_the_socket_closes_access_ended()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> frames = [];
        WireResponse? removed = null;
        int? code = null;
        string? reason = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, "admitted first");
            var cancellationToken = TestContext.Current.CancellationToken;
            var (holder, held) = await TaskDescriptionSliceWire.HoldTaskAsync(database, world.SpaceId, world.TaskId);

            await using (holder)
            await using (held)
            {
                await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
                await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));

                var answering = socket.ReceiveUntilAsync("answer");

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, answering, cancellationToken);

                var removal = RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId);

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, removal, cancellationToken);
                await held.CommitAsync(cancellationToken);

                frames = await answering;
                removed = await removal;
            }

            _ = await socket.DrainToCloseAsync();
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.Equal(0, frames[^1].GetProperty("refused").GetArrayLength());
        Assert.True(removed?.StatusCode == HttpStatusCode.NoContent, Described(removed));
        Assert.Single(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
        Assert.Equal(SyncWire.AccessEnded.Code, code);
        Assert.Equal(SyncWire.AccessEnded.Reason, reason);
    }

    /// <summary>
    /// Revoked, then arrives, over the channel: the test holds the Memberships lock Exclusive and deletes the Member's
    /// Membership in its own transaction; the Member's <c>changes</c> frame waits on the lock; the test commits. The frame finds
    /// no Membership: nothing is written, no <c>answer</c> is sent, and the socket closes <c>4403 access-ended</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-9")]
    [Trait("BurnIn", "100x")]
    public async Task Revoked_then_arrives_nothing_is_written_nothing_is_answered_and_the_socket_closes_access_ended()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> frames = [];
        int? code = null;
        string? reason = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, "arrives too late");
            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(world.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, MembershipsLockOf(world.SpaceId), cancellationToken);
            await RemoveUncommittedAsync(holder, held, world.EditorMembershipId, cancellationToken);
            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));

            var draining = socket.DrainToCloseAsync();

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, draining, cancellationToken);
            await held.CommitAsync(cancellationToken);

            frames = await draining;
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == "answer");
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
        Assert.Equal(SyncWire.AccessEnded.Code, code);
        Assert.Equal(SyncWire.AccessEnded.Reason, reason);
    }

    /// <summary>
    /// Retried after invalidation: a second connection of the same Member, opened and joined before the removal, sends a
    /// <c>changes</c> frame after the removal has committed and its lease has been invalidated. The frame is discarded
    /// unanswered, the socket closes <c>access-ended</c>, a reconnect is the boundary <c>404</c>, and nothing from either
    /// attempt reaches the log.
    /// </summary>
    /// <remarks>
    /// Either defence would discard the frame here: the in-memory lease check and the append's re-read of the Membership.
    /// Each is proved alone elsewhere. With the re-read's close removed this case stays green, so the lease check suffices;
    /// the revocation row <c>REV-MEMBERSHIP-REMOVED</c> on the channel removes the Membership with raw SQL, which pushes
    /// nothing, so there only the re-read can refuse.
    /// </remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-9")]
    [Trait("BurnIn", "100x")]
    public async Task Retried_after_invalidation_the_frame_is_discarded_and_a_reconnect_is_the_boundary_404()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> frames = [];
        WireResponse? reconnect = null;
        int? code = null;
        string? reason = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var watched = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var retrying = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(retrying, world.TaskId);

            _ = await watched.ReceiveAsync();

            var removed = await RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId);

            Assert.True(removed.StatusCode == HttpStatusCode.NoContent, Described(removed));

            // The watched socket's close shows the invalidation has run; the retrying one's frame is sent after it.
            _ = await watched.DrainToCloseAsync();

            var change = editor.Insert(0, "retried");

            try
            {
                await retrying.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            }
            catch (System.Net.WebSockets.WebSocketException)
            {
                // The server may already have closed it: the frame then never left, which is the same outcome.
            }

            frames = await retrying.DrainToCloseAsync();
            (code, reason) = (retrying.CloseCode, retrying.CloseReason);
            reconnect = await SyncWire.RefusedAsync(world.Editor, world.SpaceId, ClientOrigin, SyncWire.Protocol);
        });

        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == "answer");
        Assert.Equal(SyncWire.AccessEnded.Code, code);
        Assert.Equal(SyncWire.AccessEnded.Reason, reason);
        Assert.True(reconnect?.StatusCode == HttpStatusCode.NotFound, Described(reconnect));
        Assert.Equal(ProblemTypes.NotAvailable, ProblemType(reconnect));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// The REST route, revoked then arrives: the test holds the Memberships lock Exclusive and deletes the Member's
    /// Membership; the Member's change batch waits on the lock (which shows the append takes it); the test commits. The
    /// batch is the boundary <c>404 not-available</c> and nothing is written.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "AD-1")]
    public async Task A_REST_append_queued_behind_the_removal_of_its_author_is_the_boundary_404_and_writes_nothing()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? queued = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var editor = TaskDescriptionSliceWire.NewEditor();
            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(world.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, MembershipsLockOf(world.SpaceId), cancellationToken);
            await RemoveUncommittedAsync(holder, held, world.EditorMembershipId, cancellationToken);

            var append = world.Editor.SendWithHeadersAsync(HttpMethod.Post, TaskDescriptionWire.ChangesOf(world.SpaceId, world.TaskId), TaskDescriptionSliceWire.BatchOf(editor, editor.Insert(0, "too late")), NoKey);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, append, cancellationToken);
            await held.CommitAsync(cancellationToken);

            queued = await append;
        });

        Assert.True(queued?.StatusCode == HttpStatusCode.NotFound, Described(queued));
        Assert.Equal(ProblemTypes.NotAvailable, ProblemType(queued));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// The REST route, demoted then arrives: the Member is demoted to Viewer in the holder's transaction while its batch waits
    /// on the Memberships lock; the batch is then the recorded <c>403 insufficient-role</c> and nothing is written.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "AD-1")]
    [Trait("Requirement", "AD-20")]
    public async Task A_REST_append_queued_behind_the_demotion_of_its_author_is_403_recorded_and_writes_nothing()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? queued = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var editor = TaskDescriptionSliceWire.NewEditor();
            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(world.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, MembershipsLockOf(world.SpaceId), cancellationToken);

            var append = world.Editor.SendWithHeadersAsync(HttpMethod.Post, TaskDescriptionWire.ChangesOf(world.SpaceId, world.TaskId), TaskDescriptionSliceWire.BatchOf(editor, editor.Insert(0, "demoted")), NoKey);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, append, cancellationToken);
            await DemoteMemberToViewerUncommittedAsync(holder, held, world.EditorMembershipId, cancellationToken);
            await held.CommitAsync(cancellationToken);

            queued = await append;
        });

        Assert.True(queued?.StatusCode == HttpStatusCode.Forbidden, Described(queued));
        Assert.Equal(ProblemTypes.InsufficientRole, ProblemType(queued));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
        Assert.Contains(await RefusalsOfAsync(database, world.EditorId), row => row.TargetSpaceId == world.SpaceId && row.Kind == "InsufficientRole");
    }
}
