using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Merge;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

/// <summary>
/// Reconciling after a disconnection, over a real socket: a rejoin offers the identity and version the editor holds, the
/// server reuses an identity bound to the same Account for the Task and binds no new origin row, refuses a foreign one as
/// it refuses an unknown one, and a resend after the gap is admitted exactly once while the gap's changes reach the editor
/// without it typing. Every Board-visible write sends <c>tasks-changed { taskIds }</c> to every usable lease of its Space
/// and to no other Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here.</b> These cases need the sync world this class builds (<see cref="SyncWorldAsync"/>,
/// <see cref="JoinedEditorAsync"/>) and its write helpers, so they reuse its one database.
/// </para>
/// <para>
/// <b>Ordering, not time.</b> "Nothing else arrived" is read up to a fence: a <c>ping</c> sent after the write under test
/// is answered only after any fan-out the server queued for that connection before it.
/// </para>
/// <para>
/// <b>Seed constraints.</b> As <see cref="SyncWorldAsync"/>: one Owner per Space (<c>UX_Membership_SpaceId_Owner</c>), a
/// <c>StatusDefinition</c>, so Tasks made through the product satisfy <c>(SpaceId, StatusId)</c> and
/// <c>(SpaceId, ProjectId)</c>; other Members once per Space (<c>AK_Membership_SpaceId_AccountId</c>) for Accounts the
/// product registered. Every <c>TaskDescriptionChange</c> and <c>TaskDescriptionOrigin</c> row is written by the product
/// (<c>FK_TaskDescriptionOrigin_Task_SpaceId_TaskId</c>, <c>FK_TaskDescriptionOrigin_Account_AccountId</c>); the origin
/// rows are only counted, under the Space's own session context (the table's BLOCK predicate).
/// </para>
/// <para>
/// <b>The 5-minute workload</b> is the merge suite's 1,500 edits per editor, at full size: the duration is carried by the
/// workload, never by the wall clock.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceEndpointTests
{
    private const int GapWorkloadPerEditor = 1_500;

    /// <summary>
    /// A rejoin offering the identity the editor already holds, with its version, is answered <c>joined</c> under that same
    /// identity, and the Task gains no origin row: an identity is bound once per panel open, never per reconnect.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - the Host ignores a rejoin's replicaId and binds a new identity per join")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-11")]
    [Trait("Priority", "P1")]
    public async Task A_rejoin_with_the_held_identity_reuses_it_and_binds_no_origin_row()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var held = Guid.Empty;
        string? rejoinedAs = null;
        var originsBefore = -1;
        var originsAfter = -1;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            ITextReplica editor;

            await using (var first = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin))
            {
                editor = await JoinedEditorAsync(first, world.TaskId);
                held = editor.Id.Value;
            }

            originsBefore = await OriginCountAsync(database, world.SpaceId, world.TaskId);

            await using var second = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await second.SendAsync(SyncWire.Rejoin(world.TaskId, held, editor.Version.Encoded.ToArray()));
            rejoinedAs = SyncWire.StringIn((await second.ReceiveUntilAsync(SyncFrameTypes.Joined))[^1], "replicaId");
            originsAfter = await OriginCountAsync(database, world.SpaceId, world.TaskId);
        });

        Assert.Equal(held.ToString("D"), rejoinedAs);
        Assert.Equal(originsBefore, originsAfter);
    }

    /// <summary>
    /// A rejoin offering an identity bound to another Account for the Task is refused, byte for byte as a rejoin offering an
    /// identity that exists nowhere, and binds nothing: no origin row and no editing lease (a <c>changes</c> after it is
    /// <c>not-joined</c>).
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4, AC6 - the Host ignores a rejoin's replicaId, so a foreign identity is served as a bare join")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P0")]
    public async Task A_rejoin_under_another_Accounts_identity_is_refused_as_an_unknown_one_and_binds_nothing()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var answers = new List<string>();
        JsonElement? afterRefusal = null;
        var originsBefore = -1;
        var originsAfter = -1;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            ITextReplica owners;

            await using (var ownerSocket = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin))
            {
                owners = await JoinedEditorAsync(ownerSocket, world.TaskId);
            }

            originsBefore = await OriginCountAsync(database, world.SpaceId, world.TaskId);

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var version = owners.Version.Encoded.ToArray();

            foreach (var identity in new[] { owners.Id.Value, Guid.NewGuid() })
            {
                await socket.SendAsync(SyncWire.Rejoin(world.TaskId, identity, version));
                answers.Add((await socket.ReceiveUntilAsync(SyncFrameTypes.Refused))[^1].GetRawText().Replace(identity.ToString("D"), "{replicaId}", StringComparison.OrdinalIgnoreCase));
            }

            var stray = owners.Insert(0, "under a borrowed identity");

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [stray.Encoded.ToArray()], owners.Version.Encoded.ToArray()));
            afterRefusal = (await socket.ReceiveUntilAsync(SyncFrameTypes.Refused))[^1];
            originsAfter = await OriginCountAsync(database, world.SpaceId, world.TaskId);
        });

        Assert.Equal(answers[1], answers[0]);
        Assert.Equal(ProblemTypes.SyncNotJoined, SyncWire.StringIn(afterRefusal!.Value, "problem"));
        Assert.Equal(originsBefore, originsAfter);
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// M-7: changes another editor made while this editor's socket was closed reach it after the rejoin without it typing:
    /// the rejoin keeps its identity, an empty <c>changes</c> carrying its version is answered with the gap in
    /// <c>missing</c>, and applying them gives exactly the stored description.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - a rejoin is served as a bare join under a new identity")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-12")]
    [Trait("Priority", "P0")]
    public async Task Others_changes_made_during_the_gap_reach_the_rejoined_editor_without_it_typing()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var held = Guid.Empty;
        string? rejoinedAs = null;
        var reconciled = string.Empty;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            ITextReplica editor;

            await using (var before = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin))
            {
                editor = await JoinedEditorAsync(before, world.TaskId);
                held = editor.Id.Value;

                var typed = editor.Insert(0, "before the drop. ");

                await before.SendAsync(SyncWire.Changes(world.TaskId, [typed.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
                _ = await before.ReceiveUntilAsync(SyncFrameTypes.Answer);
            }

            await using (var other = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin))
            {
                var owners = await JoinedEditorAsync(other, world.TaskId);
                var gap = owners.Insert(owners.Text.Length, "written during the gap");

                await other.SendAsync(SyncWire.Changes(world.TaskId, [gap.Encoded.ToArray()], owners.Version.Encoded.ToArray()));
                _ = await other.ReceiveUntilAsync(SyncFrameTypes.Answer);
            }

            await using var after = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await after.SendAsync(SyncWire.Rejoin(world.TaskId, held, editor.Version.Encoded.ToArray()));
            rejoinedAs = SyncWire.StringIn((await after.ReceiveUntilAsync(SyncFrameTypes.Joined))[^1], "replicaId");

            await after.SendAsync(SyncWire.Changes(world.TaskId, [], editor.Version.Encoded.ToArray()));

            var answer = (await after.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1];

            ApplyAll(editor, SyncWire.BytesListIn(answer, "missing"));
            reconciled = editor.Text;
        });

        Assert.Equal(held.ToString("D"), rejoinedAs);
        Assert.Equal("before the drop. written during the gap", reconciled);
        Assert.Equal(await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId), reconciled);
    }

    /// <summary>
    /// M-6 (INT), NFR-4: one editor's socket is closed while another appends the 5-minute workload (1,500 edits); the
    /// offline editor types its own 1,500 meanwhile. On the rejoin it keeps its identity, resends everything it typed (then
    /// resends the first batch again), and applies the gap from the answers. Both editors and the stored description hold
    /// the same text, in which each editor's typing appears exactly once and in order; the other editor is relayed each of
    /// the offline editor's changes once; and the duplicate resend appends nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - a rejoin is served as a bare join under a new identity")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "NFR-4")]
    [Trait("Requirement", "AD-12")]
    [Trait("Priority", "P0")]
    public async Task A_five_minute_gap_reconciles_with_no_loss_and_no_duplication()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var (offlineTyped, onlineTyped) = (string.Empty, string.Empty);
        var (offlineText, onlineText) = (string.Empty, string.Empty);
        var held = Guid.Empty;
        string? rejoinedAs = null;
        var relayedToOnline = 0;
        var rowsBeforeDuplicate = -1;
        var rowsAfterDuplicate = -1;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            ITextReplica offline;

            await using (var before = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin))
            {
                offline = await JoinedEditorAsync(before, world.TaskId);
                held = offline.Id.Value;
            }

            await using var onlineSocket = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var online = await JoinedEditorAsync(onlineSocket, world.TaskId);
            var onlineChanges = TypeAtTheEnd(online, Digits(GapWorkloadPerEditor));
            var offlineChanges = TypeAtTheEnd(offline, Letters(GapWorkloadPerEditor));

            (onlineTyped, offlineTyped) = (Digits(GapWorkloadPerEditor), Letters(GapWorkloadPerEditor));

            foreach (var batch in onlineChanges.Chunk(TaskDescriptionWire.MaximumChangesPerBatch))
            {
                await onlineSocket.SendAsync(SyncWire.Changes(world.TaskId, batch.Select(change => change.Encoded.ToArray()), online.Version.Encoded.ToArray()));
                AssertNothingRefused((await onlineSocket.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1]);
            }

            await using var after = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await after.SendAsync(SyncWire.Rejoin(world.TaskId, held, offline.Version.Encoded.ToArray()));
            rejoinedAs = SyncWire.StringIn((await after.ReceiveUntilAsync(SyncFrameTypes.Joined))[^1], "replicaId");

            var batches = offlineChanges.Chunk(TaskDescriptionWire.MaximumChangesPerBatch).ToList();

            foreach (var batch in batches)
            {
                await after.SendAsync(SyncWire.Changes(world.TaskId, batch.Select(change => change.Encoded.ToArray()), offline.Version.Encoded.ToArray()));

                var answer = (await after.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1];

                AssertNothingRefused(answer);
                ApplyAll(offline, SyncWire.BytesListIn(answer, "missing"));
            }

            rowsBeforeDuplicate = (await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId)).Count;

            await after.SendAsync(SyncWire.Changes(world.TaskId, batches[0].Select(change => change.Encoded.ToArray()), offline.Version.Encoded.ToArray()));
            AssertNothingRefused((await after.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1]);
            rowsAfterDuplicate = (await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId)).Count;

            // The fence: anything relayed for the resends, the duplicate's included, is ahead of this pong.
            await onlineSocket.SendAsync(SyncWire.Ping());

            foreach (var frame in await onlineSocket.ReceiveUntilAsync(SyncFrameTypes.Pong))
            {
                if (SyncWire.StringIn(frame, "type") == SyncFrameTypes.Arrived)
                {
                    var arrived = SyncWire.BytesListIn(frame, "changes");

                    relayedToOnline += arrived.Count;
                    ApplyAll(online, arrived);
                }
            }

            (offlineText, onlineText) = (offline.Text, online.Text);
        });

        Assert.Equal(held.ToString("D"), rejoinedAs);
        Assert.Equal(GapWorkloadPerEditor, relayedToOnline);
        Assert.Equal(rowsBeforeDuplicate, rowsAfterDuplicate);
        Assert.Equal(onlineText, offlineText);
        Assert.Equal(await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId), offlineText);
        Assert.Equal(offlineTyped, new string([.. offlineText.Where(char.IsAsciiLetter)]));
        Assert.Equal(onlineTyped, new string([.. offlineText.Where(char.IsAsciiDigit)]));
    }

    /// <summary>
    /// M-8 (INT): the server side of each reconciliation failure a rejoin can meet. At the 10-editor bound (filled during the
    /// gap) the rejoin is <c>edit-refused bound-reached</c>; for a Task deleted during the gap it is
    /// <c>refused not-available</c>. Neither binds an origin row.
    /// </summary>
    /// <param name="cause">Which failure the gap left.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Green before the Host reads a rejoin's identity (it is served as a bare join), so it stands as a regression gate: the
    /// identity path must keep both answers.
    /// </remarks>
    [Theory]
    [InlineData("bound")]
    [InlineData("deleted")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "AD-25")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Priority", "P0")]
    public async Task A_rejoin_after_the_gap_is_answered_with_the_failure_the_gap_left(string cause)
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        JsonElement? answer = null;
        var originsBefore = -1;
        var originsAfter = -1;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            ITextReplica editor;

            await using (var before = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin))
            {
                editor = await JoinedEditorAsync(before, world.TaskId);
            }

            var others = new List<SyncSocket>();

            try
            {
                if (cause == "bound")
                {
                    for (var index = 0; index < 10; index++)
                    {
                        var socket = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

                        others.Add(socket);
                        _ = await JoinedEditorAsync(socket, world.TaskId);
                    }
                }
                else
                {
                    var deleted = await world.Owner.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), content: null, NoKey);

                    Assert.True(deleted.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(deleted));
                }

                originsBefore = cause == "bound" ? await OriginCountAsync(database, world.SpaceId, world.TaskId) : 0;

                await using var after = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

                await after.SendAsync(SyncWire.Rejoin(world.TaskId, editor.Id.Value, editor.Version.Encoded.ToArray()));
                answer = (await after.ReceiveUntilAsync(cause == "bound" ? SyncFrameTypes.EditRefused : SyncFrameTypes.Refused))[^1];
                originsAfter = await OriginCountAsync(database, world.SpaceId, world.TaskId);
            }
            finally
            {
                foreach (var socket in others)
                {
                    await socket.DisposeAsync();
                }
            }
        });

        Assert.NotNull(answer);
        Assert.Equal(cause == "bound" ? ProblemTypes.BoundReached : ProblemTypes.NotAvailable, SyncWire.StringIn(answer.Value, "problem"));
        Assert.Equal(originsBefore, originsAfter);
    }

    /// <summary>
    /// UX-DR38's source: after each Board-visible write commits, every connection of the Space - the author's own included,
    /// a Viewer's included - receives <c>tasks-changed</c> naming the Task, and the frame carries the ids and nothing else.
    /// </summary>
    /// <param name="write">The Board-visible write.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC8 - nothing pushes other people's Task changes to a Board")]
    [InlineData("create")]
    [InlineData("title")]
    [InlineData("project-move")]
    [InlineData("delete")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_Board_visible_write_sends_tasks_changed_naming_the_Task_to_every_connection_of_its_Space(string write)
    {
        var database = Available();
        var wire = Wire();
        var changedTask = Guid.Empty;
        var heard = new List<JsonElement>();

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "viewer");

            await using var author = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var viewer = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await author.ReceiveUntilAsync(SyncFrameTypes.Welcome);
            _ = await viewer.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            changedTask = await BoardVisibleWriteAsync(world, write);

            foreach (var socket in new[] { author, viewer })
            {
                heard.Add((await socket.ReceiveUntilAsync(SyncWire.TasksChangedType))[^1]);
            }
        });

        Assert.All(heard, frame =>
        {
            Assert.Equal(["taskIds", "type"], frame.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
            Assert.Contains(changedTask, SyncWire.TaskIdsIn(frame));
        });
    }

    /// <summary>
    /// A description append and a write the Space refuses publish nothing; the fence is a title edit after them, whose
    /// <c>tasks-changed</c> is the first the other connection receives.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - no tasks-changed is ever sent, so the anchoring title edit is not heard")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task A_description_append_and_a_refused_write_send_no_tasks_changed()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> heard = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "viewer");

            await using var listener = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

            _ = await listener.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            var seed = TaskDescriptionSliceWire.NewEditor();

            TaskDescriptionSliceWire.AssertAnswered(
                await world.Owner.SendWithHeadersAsync(HttpMethod.Post, TaskDescriptionWire.ChangesOf(world.SpaceId, world.TaskId), TaskDescriptionSliceWire.BatchOf(seed, seed.Insert(0, "a description, not a card")), NoKey),
                refused: 0);

            var refused = await world.Editor.SendWithHeadersAsync(HttpMethod.Patch, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), JsonContent.Create(new { title = "A Viewer's title" }, options: JsonOptions), NoKey);

            Assert.True(refused.StatusCode == HttpStatusCode.Forbidden, Described(refused));

            var anchor = await world.Owner.SendWithHeadersAsync(HttpMethod.Patch, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), JsonContent.Create(new { title = "The anchor " + Suffix() }, options: JsonOptions), NoKey);

            Assert.True(anchor.StatusCode == HttpStatusCode.OK, Described(anchor));

            heard = await listener.ReceiveUntilAsync(SyncWire.TasksChangedType);
        });

        Assert.Single(heard, frame => SyncWire.StringIn(frame, "type") == SyncWire.TasksChangedType);
    }

    /// <summary>
    /// A Board-visible write in Space A sends <c>tasks-changed</c> to no connection of Space B, a connection of the same
    /// Account included. The planted signal: the same write is heard in A. The fence: a <c>ping</c> on B's socket after it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - nothing pushes Task changes, so the planted signal in Space A is never heard")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P1")]
    public async Task Tasks_changed_in_one_Space_never_reaches_a_socket_in_another_Space_of_the_same_Account()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var spaceB = Guid.NewGuid();
        IReadOnlyList<JsonElement> inA = [];
        IReadOnlyList<JsonElement> inB = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var ownerBAddress = RandomAddress();
            var ownerB = await SignedInAsync(client, ownerBAddress);

            await SeedAssignableSpaceAsync(database, spaceB, "Other " + Suffix(), await AccountIdOfAsync(database, ownerBAddress));
            await wire.AddMembershipAsync(spaceB, world.EditorId, "member");
            await MadePresentAsync(ownerB, spaceB);
            await MadePresentAsync(world.Editor, spaceB);

            await using var socketA = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var socketB = await SyncWire.ConnectAsync(client, world.Editor, spaceB, ClientOrigin);

            _ = await socketA.ReceiveUntilAsync(SyncFrameTypes.Welcome);
            _ = await socketB.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            var edited = await world.Owner.SendWithHeadersAsync(HttpMethod.Patch, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), JsonContent.Create(new { title = "Only in A " + Suffix() }, options: JsonOptions), NoKey);

            Assert.True(edited.StatusCode == HttpStatusCode.OK, Described(edited));

            inA = await socketA.ReceiveUntilAsync(SyncWire.TasksChangedType);

            await socketB.SendAsync(SyncWire.Ping());
            inB = await socketB.ReceiveUntilAsync(SyncFrameTypes.Pong);
        });

        Assert.Contains(world.TaskId, SyncWire.TaskIdsIn(inA[^1]));
        Assert.DoesNotContain(inB, frame => SyncWire.StringIn(frame, "type") == SyncWire.TasksChangedType);
        Assert.DoesNotContain(inB, frame => frame.GetRawText().Contains(world.TaskId.ToString("D"), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The fan-out logs the Space, the frame type and how many ids it carried, and never the Task's title.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - no tasks-changed is sent or logged")]
    [Trait("Requirement", "NFR-6")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Priority", "P1")]
    public async Task The_tasks_changed_fan_out_logs_no_title()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var secretTitle = "secret-title-" + Suffix();
        IReadOnlyList<JsonElement> heard = [];

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await socket.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            var edited = await world.Owner.SendWithHeadersAsync(HttpMethod.Patch, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), JsonContent.Create(new { title = secretTitle }, options: JsonOptions), NoKey);

            Assert.True(edited.StatusCode == HttpStatusCode.OK, Described(edited));

            heard = await socket.ReceiveUntilAsync(SyncWire.TasksChangedType);
        });

        Assert.Contains(world.TaskId, SyncWire.TaskIdsIn(heard[^1]));
        Assert.Contains(world.SpaceId.ToString("D"), log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secretTitle, log, StringComparison.Ordinal);
        Assert.DoesNotContain(world.TaskTitle, log, StringComparison.Ordinal);
    }

    /// <summary>
    /// One Board-visible write by the Owner; answers the Task it changed.
    /// </summary>
    private static async Task<Guid> BoardVisibleWriteAsync(SyncWorld world, string write)
    {
        switch (write)
        {
            case "create":
                return (await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Created " + Suffix())).TaskId;

            case "title":
                var titled = await world.Owner.SendWithHeadersAsync(HttpMethod.Patch, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), JsonContent.Create(new { title = "Renamed " + Suffix() }, options: JsonOptions), NoKey);

                Assert.True(titled.StatusCode == HttpStatusCode.OK, Described(titled));
                return world.TaskId;

            case "project-move":
                var destination = await NamedProjectAsync(world.Owner, world.SpaceId, "Destination " + Suffix());
                var moved = await world.Owner.SendWithHeadersAsync(HttpMethod.Post, TaskRoutes.ProjectMoveOf(world.SpaceId, world.TaskId), ProjectMoveWire.Body(destination), NoKey);

                Assert.True(moved.StatusCode == HttpStatusCode.OK, Described(moved));
                return world.TaskId;

            default:
                var deleted = await world.Owner.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), content: null, NoKey);

                Assert.True(deleted.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(deleted));
                return world.TaskId;
        }
    }

    /// <summary>
    /// Types <paramref name="text"/> one character at a time at the end of the editor's text; answers each change in order.
    /// </summary>
    private static List<TextChange> TypeAtTheEnd(ITextReplica editor, string text) =>
        [.. text.Select(character => editor.Insert(editor.Text.Length, character.ToString()))];

    /// <summary>
    /// <paramref name="length"/> digits, so one editor's typing can be read back out of the merged text by character class.
    /// </summary>
    private static string Digits(int length) => new([.. Enumerable.Range(0, length).Select(index => "0123456789"[index % 10])]);

    /// <summary>
    /// <paramref name="length"/> lower-case letters, the other editor's character class.
    /// </summary>
    private static string Letters(int length) => new([.. Enumerable.Range(0, length).Select(index => "abcdefghijklmnopqrstuvwxyz"[index % 26])]);

    private static void ApplyAll(ITextReplica editor, IReadOnlyList<byte[]> encoded)
    {
        foreach (var bytes in encoded)
        {
            Assert.Equal(ChangeAdmission.Admitted, editor.Apply(Port(TaskDescriptionSliceWire.Strategy.DecodeChange(bytes))));
        }
    }

    private static void AssertNothingRefused(JsonElement answer) =>
        Assert.Equal(0, answer.GetProperty("refused").GetArrayLength());

    /// <summary>
    /// The origin rows bound for a Task, counted under the Space's own session context.
    /// </summary>
    private static async Task<int> OriginCountAsync(RegistrationDatabase database, Guid spaceId, Guid taskId)
    {
        await using var connection = await database.OpenForSpaceAsync(spaceId, TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM dbo.[TaskDescriptionOrigin] WHERE TaskId = @task";
        command.Parameters.Add(new SqlParameter("@task", taskId));

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
