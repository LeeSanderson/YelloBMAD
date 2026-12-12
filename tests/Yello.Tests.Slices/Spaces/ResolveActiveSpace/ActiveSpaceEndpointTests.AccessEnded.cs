using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Spaces;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

/// <summary>
/// Access ending while a connection is open, on the server side: text the removed editor never had admitted reaches the
/// Space by no later route, what was admitted before the removal stays and is read by a remaining Member, a Task deletion
/// tells every connection present on the Task, an Account deletion closes nothing until its erase commits, a Session's
/// expiry ends an idle connection, the Invitation accept queues on the Space's Memberships lock, and a Membership created
/// with its Space or its Account is published like any other Membership change.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here.</b> These cases need the sync world this class builds (<see cref="SyncWorldAsync"/>,
/// <see cref="JoinedEditorAsync"/>) and its lock helpers, so they reuse its one database and add no engine.
/// </para>
/// <para>
/// <b>Orderings are forced by the Memberships lock</b> (<c>Yello/Memberships/{spaceId:D}</c>) held in a test transaction and
/// read on <c>LCK_M_%</c>, never by time. The Session-expiry case waits on the Host's own deadline, lowered, as the idle
/// case lowers <c>Sync__IdleLimit</c>.
/// </para>
/// <para>
/// <b>Seed constraints.</b> As <see cref="SyncWorldAsync"/>: one Owner per Space (<c>UX_Membership_SpaceId_Owner</c>, a
/// filtered unique index on <c>(SpaceId) WHERE Role = 'Owner'</c>), so the part-way refusal demotes the Owner before it
/// promotes the deleting Account, in that order, in one held transaction under the Space's key; the RLS update predicate
/// admits a row that keeps its Space. Roles are stored by name. Tasks, Projects, Invitations and Memberships made by the
/// product; <c>TaskDescriptionChange</c> rows only by the product
/// (<c>FK_TaskDescriptionChange_Task_SpaceId_TaskId</c>), counted under the Space's session context.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceEndpointTests
{
    /// <summary>
    /// Unsent text never reaches the Space: a joined editor holds a change it has not sent; the Owner removes it; its socket
    /// closes <c>4403 access-ended</c>; the client's late resend finds no socket to send on, because its reconnect is the
    /// boundary <c>404</c>; and the log holds no change after the commit.
    /// </summary>
    /// <returns>A task.</returns>
    /// <remarks>Green before the client half exists, because the server half is 7.3's: a standing gate on the composed path.</remarks>
    [Fact]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "NFR-2")]
    [Trait("Priority", "P0")]
    public async Task Unsent_text_held_across_a_removal_reaches_the_Space_by_no_later_socket()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? reconnect = null;
        int? code = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);

            // Typed and not yet sent: the pending batch the client would resend.
            _ = editor.Insert(0, "never admitted");

            var removed = await RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId);

            Assert.True(removed.StatusCode == HttpStatusCode.NoContent, Described(removed));

            _ = await socket.DrainToCloseAsync();
            code = socket.CloseCode;
            reconnect = await SyncWire.RefusedAsync(world.Editor, world.SpaceId, ClientOrigin, SyncWire.Protocol);
        });

        Assert.Equal(SyncWire.AccessEnded.Code, code);
        Assert.True(reconnect?.StatusCode == HttpStatusCode.NotFound, Described(reconnect));
        Assert.Equal(ProblemTypes.NotAvailable, ProblemType(reconnect));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
        Assert.DoesNotContain("never admitted", await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId) ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// Revocation rolls nothing back: a change admitted before the removal commits is still in the description afterwards,
    /// read over REST by the Owner, a remaining Member.
    /// </summary>
    /// <returns>A task.</returns>
    /// <remarks>Green today (the append commits before the removal); it stands as the read-side regression gate for V-6.</remarks>
    [Fact]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-9")]
    [Trait("Priority", "P0")]
    public async Task Changes_admitted_before_the_removal_are_read_by_a_remaining_Member_after_it()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? read = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, "admitted before the removal");

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            Assert.Equal(0, (await socket.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1].GetProperty("refused").GetArrayLength());

            var removed = await RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId);

            Assert.True(removed.StatusCode == HttpStatusCode.NoContent, Described(removed));

            _ = await socket.DrainToCloseAsync();
            read = await world.Owner.GetAsync(TaskDescriptionWire.Of(world.SpaceId, world.TaskId));
        });

        Assert.True(read?.StatusCode == HttpStatusCode.OK, Described(read));
        Assert.Equal("admitted before the removal", JsonSerializer.Deserialize<TaskDescriptionResponse>(read.Body, JsonOptions)!.Text);
    }

    /// <summary>
    /// A Task deletion tells every connection present on the Task, not only its editors: a Viewer's connection that said
    /// <c>present</c> and never joined receives <c>task-deleted { taskId }</c> after the Owner deletes the Task.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC9 - EndTask sends task-deleted to editing leases only; present connections are not told yet")]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_Task_deletion_tells_a_present_connection_that_never_joined()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> heard = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "viewer");

            await using var viewer = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await viewer.ReceiveUntilAsync(SyncFrameTypes.Welcome);
            await viewer.SendAsync(SyncWire.Present(world.TaskId));

            // The fence: a pong after the present means the server has taken it.
            await viewer.SendAsync(SyncWire.Ping());
            _ = await viewer.ReceiveUntilAsync(SyncFrameTypes.Pong);

            var deleted = await world.Owner.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), content: null, NoKey);

            Assert.True(deleted.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(deleted));

            heard = await viewer.ReceiveUntilAsync(SyncFrameTypes.TaskDeleted);
        });

        Assert.Equal(world.TaskId.ToString("D"), SyncWire.StringIn(heard[^1], "taskId"), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An Account deletion that is refused part-way closes none of the Account's connections: the deletion is held on the
    /// Space's Memberships lock while the held transaction makes the Account that Space's Owner, so its leave meets an
    /// Owner's row and it answers <c>409 account-owns-spaces</c>. The Account's socket, open before the deletion, still
    /// answers a <c>ping</c> afterwards.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC11 - Account deletion ends the Account's connections before its first leave, so a refusal after it has already closed them")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "FR-6")]
    [Trait("Priority", "P1")]
    public async Task An_Account_deletion_refused_part_way_leaves_the_Accounts_socket_open_and_serving()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? refused = null;
        IReadOnlyList<JsonElement> afterwards = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            // The Account owns its Personal Space, which would refuse the deletion before it reaches any leave.
            var owning = await AccountDeletionWire.DeleteAsync(world.Editor);

            foreach (var owned in AccountDeletionWire.OwnedSpacesIn(owning.Body))
            {
                Assert.Equal(HttpStatusCode.NoContent, (await DeleteSpaceOverWireAsync(world.Editor, owned.Id, key: null)).StatusCode);
            }

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await socket.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            var cancellationToken = TestContext.Current.CancellationToken;
            var ownerMembershipId = (await wire.MembershipOfAsync(world.SpaceId, world.OwnerId)).Id;

            await using var holder = await database.OpenForSpaceAsync(world.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, MembershipsLockOf(world.SpaceId), cancellationToken);

            var deletion = AccountDeletionWire.DeleteAsync(world.Editor);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, deletion, cancellationToken);
            await SetRoleUncommittedAsync(holder, held, ownerMembershipId, "Admin", cancellationToken);
            await SetRoleUncommittedAsync(holder, held, world.EditorMembershipId, "Owner", cancellationToken);
            await held.CommitAsync(cancellationToken);

            refused = await deletion;

            await socket.SendAsync(SyncWire.Ping());
            afterwards = await socket.ReceiveUntilAsync(SyncFrameTypes.Pong);
        });

        Assert.True(refused?.StatusCode == HttpStatusCode.Conflict, Described(refused));
        Assert.Equal(ProblemTypes.AccountOwnsSpaces, ProblemType(refused));
        Assert.Equal(SyncFrameTypes.Pong, SyncWire.StringIn(afterwards[^1], "type"));
    }

    /// <summary>
    /// A Session's expiry ends an idle connection: under a short-lived Session the socket, which sends nothing after the
    /// welcome, is closed <c>4401 session-ended</c> by the Host's in-memory deadline, well before the idle limit.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC11 - the Session's expiry is checked only when a frame arrives, so an idle socket outlives its Session")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task An_idle_socket_closes_session_ended_when_its_Session_expires()
    {
        var database = Available();
        var wire = Wire();
        int? code = null;
        string? reason = null;
        IReadOnlyList<JsonElement> sent = [];
        var shortLived = new Dictionary<string, string>(Configured, StringComparer.Ordinal) { ["Session__Lifetime"] = "00:00:20" };

        await HostProcess.RunAsync(fixture.ConnectionString!, shortLived, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            sent = await socket.DrainToCloseAsync();
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.Equal(SyncWire.SessionEnded.Code, code);
        Assert.Equal(SyncWire.SessionEnded.Reason, reason);
        Assert.All(sent, frame => Assert.Equal(SyncFrameTypes.Welcome, SyncWire.StringIn(frame, "type")));
    }

    /// <summary>
    /// The Invitation accept takes the Space's Memberships lock before it inserts the Membership, so a Space deletion reading
    /// the Members sees the new one: with the lock held, the accept waits on it, then the deletion queues behind; on release
    /// the deletion answers <c>204</c> and the accepted Account holds no Membership in a Space that no longer exists.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC11 - the Invitation accept inserts the Membership without taking the Memberships lock")]
    [Trait("Requirement", "FR-34")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "FR-14")]
    [Trait("Priority", "P1")]
    public async Task The_Invitation_accept_queues_on_the_Memberships_lock_ahead_of_a_Space_deletion()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var address = RandomAddress();
        WireResponse? accepted = null;
        WireResponse? deleted = null;

        using var mail = new MailDrop();

        await HostProcess.RunAsync(fixture.ConnectionString!, mail.With(Configured), async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var joiner = await RegisteredAndSignedInAsync(client, address, DisplayName());

            await world.Owner.FetchAntiforgeryTokenAsync();

            var issued = await IssueAsync(world.Owner, world.SpaceId, address, "member");

            Assert.True(issued.StatusCode == HttpStatusCode.NoContent, Described(issued));

            var token = InvitationWire.TokenIn(await mail.WaitForEmailToAsync(address));

            await joiner.FetchAntiforgeryTokenAsync();

            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(world.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, MembershipsLockOf(world.SpaceId), cancellationToken);

            var accepting = AcceptAsync(joiner, token);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, accepting, cancellationToken);

            var deleting = DeleteSpaceOverWireAsync(world.Owner, world.SpaceId, key: null);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, Task.WhenAll(accepting, deleting), cancellationToken);
            await held.CommitAsync(cancellationToken);

            (accepted, deleted) = (await accepting, await deleting);
        });

        Assert.True(deleted?.StatusCode == HttpStatusCode.NoContent, Described(deleted));
        Assert.True(accepted?.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, Described(accepted));
        Assert.Equal(0, await SpaceRowCountAsync(database, world.SpaceId));
    }

    /// <summary>
    /// The Owner Membership a registration and a Space creation insert is published like any other Membership change: the
    /// Host logs <c>MembershipChangedPublished</c> naming the new Account and its Personal Space, and naming the creator and
    /// the created Space.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC11 - Space creation and registration insert the Owner Membership without a publish (Q9)")]
    [Trait("Requirement", "AD-9")]
    [Trait("Priority", "P2")]
    public async Task Registration_and_Space_creation_publish_the_Owner_Membership_they_insert()
    {
        var database = Available();
        var address = RandomAddress();
        var (accountId, personalSpace, createdSpace) = (Guid.Empty, Guid.Empty, Guid.Empty);

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var session = await SignedInAsync(client, address);

            accountId = await AccountIdOfAsync(database, address);
            personalSpace = Assert.Single(IdentityRows(await session.GetAsync(SpaceRoutes.Directory))).Id;

            await session.FetchAntiforgeryTokenAsync();

            var created = await CreateSpaceAsync(session, "Published " + Suffix());

            Assert.True(created.StatusCode == HttpStatusCode.Created, Described(created));
            createdSpace = CreatedSpace(created).Id;
        });

        Assert.Equal(1, PublishesNaming(log, accountId, personalSpace));
        Assert.Equal(1, PublishesNaming(log, accountId, createdSpace));
    }

    /// <summary>
    /// The holder's Role change of one Membership, uncommitted, in the product's statement shape; Roles are stored by name.
    /// </summary>
    private static async Task SetRoleUncommittedAsync(SqlConnection holder, DbTransaction held, Guid membershipId, string role, CancellationToken cancellationToken)
    {
        await using DbCommand command = holder.CreateCommand();

        command.Transaction = held;
        command.CommandText = "UPDATE dbo.[Membership] SET Role = @role WHERE Id = @id";
        command.Parameters.Add(new SqlParameter("@role", role));
        command.Parameters.Add(new SqlParameter("@id", membershipId));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellationToken));
    }

    /// <summary>
    /// Whether the Space's row still exists, read under the Space's own key.
    /// </summary>
    private static async Task<int> SpaceRowCountAsync(RegistrationDatabase database, Guid spaceId)
    {
        await using var connection = await database.OpenForSpaceAsync(spaceId, TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM dbo.[Space] WHERE Id = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
