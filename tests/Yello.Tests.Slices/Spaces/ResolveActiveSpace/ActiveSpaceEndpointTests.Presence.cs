using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Spaces;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

/// <summary>
/// Who else has a Task open, over a real socket: <c>present</c> and <c>absent</c> in, a per-recipient full-state
/// <c>presence { taskId, others }</c> out to every connection of the Space, MembershipIds only, never the recipient's own
/// Account; a snapshot after <c>welcome</c>; one Task per connection; Viewers and refused editors are present; a Task of
/// another Space is refused as one that exists nowhere and reaches no one; a removed Member leaves at once; a silent tab
/// leaves after the Presence silence deadline while its connection stays; and nothing of it reaches another Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here.</b> These cases need the sync world this class already builds (<see cref="SyncWorldAsync"/>), the removal over
/// the wire and the Session-bound helpers (<see cref="SeedCrowdedSpaceAsync"/>, <see cref="RecordPresenceAsync"/>), so they
/// reuse its one database.
/// </para>
/// <para>
/// <b>Ordering, not time.</b> "Nothing else arrived" is read up to a fence: a <c>ping</c> sent after the frame under test is
/// answered only after it, and a fan-out the server queued before that <c>pong</c> is ahead of it in the same outbox.
/// </para>
/// <para>
/// <b>Seed constraints.</b> As <see cref="SyncWorldAsync"/>: one Owner per Space (<c>UX_Membership_SpaceId_Owner</c>), a
/// <c>StatusDefinition</c> so Tasks made through the product satisfy <c>(SpaceId, StatusId)</c>; other Members once per Space
/// (<c>AK_Membership_SpaceId_AccountId</c>), for Accounts the product registered. The <c>SpacePresence</c> rows are touched
/// only under the Space's own session context (its BLOCK predicate), keyed <c>(SpaceId, AccountId)</c> for an Account that
/// holds a Membership there.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceEndpointTests
{
    /// <summary>
    /// The Exclusive application lock the newcomer path of the Session bound takes, per Space.
    /// </summary>
    private static string SpacePresenceLockOf(Guid spaceId) => $"Yello/SpacePresence/{spaceId:D}";

    /// <summary>
    /// After the Owner's tab says <c>present</c>, every connection of the Space receives <c>presence</c> for the Task: the
    /// Member's names the Owner's Membership; the Owner's own tabs (the sender and a second one) receive an empty
    /// <c>others</c>, because the recipient's own Account is never "someone else". When the Member says <c>present</c> too,
    /// each side names only the other. Every frame is <c>{ type, taskId, others }</c> and nothing more.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1 - no present frame or presence fan-out yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task Presence_fans_out_per_recipient_and_never_names_the_recipients_own_Account()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var ownerMembership = Guid.Empty;
        var frames = new List<JsonElement>();
        IReadOnlyList<Guid> memberSawAtFirst = [];
        IReadOnlyList<Guid> senderSaw = [];
        IReadOnlyList<Guid> secondTabSaw = [];
        IReadOnlyList<Guid> ownerSawAfter = [];
        IReadOnlyList<Guid> memberSawAfter = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            ownerMembership = (await wire.MembershipOfAsync(world.SpaceId, world.OwnerId)).Id;

            await using var sender = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var secondTab = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var member = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await sender.SendAsync(SyncWire.Present(world.TaskId));

            var memberFrames = await member.ReceivePresenceAsync(world.TaskId, others => others.Count > 0);
            var senderFrames = await sender.ReceivePresenceAsync(world.TaskId, _ => true);
            var secondTabFrames = await secondTab.ReceivePresenceAsync(world.TaskId, _ => true);

            memberSawAtFirst = SyncWire.OthersIn(memberFrames[^1]);
            senderSaw = SyncWire.OthersIn(senderFrames[^1]);
            secondTabSaw = SyncWire.OthersIn(secondTabFrames[^1]);

            await member.SendAsync(SyncWire.Present(world.TaskId));

            var ownerFrames = await sender.ReceivePresenceAsync(world.TaskId, others => others.Count > 0);
            var memberAfter = await member.ReceivePresenceAsync(world.TaskId, others => others.Count > 0);

            ownerSawAfter = SyncWire.OthersIn(ownerFrames[^1]);
            memberSawAfter = SyncWire.OthersIn(memberAfter[^1]);
            frames.AddRange([.. memberFrames, .. senderFrames, .. secondTabFrames, .. ownerFrames, .. memberAfter]);
        });

        Assert.Equal([ownerMembership], memberSawAtFirst);
        Assert.Empty(senderSaw);
        Assert.Empty(secondTabSaw);
        Assert.Equal([world.EditorMembershipId], ownerSawAfter);
        Assert.Equal([ownerMembership], memberSawAfter);
        Assert.All(
            frames.Where(frame => SyncWire.StringIn(frame, "type") == "presence"),
            frame => Assert.Equal(["others", "taskId", "type"], frame.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
    }

    /// <summary>
    /// A connection that opens while the Owner has a Task open receives, right after <c>welcome</c>, one <c>presence</c> frame
    /// for that Task naming the Owner's Membership, and none for a Task nobody has open.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1 - no presence snapshot after welcome yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_new_connection_receives_a_snapshot_of_every_Task_someone_has_open()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var ownerMembership = Guid.Empty;
        var quietTask = Guid.Empty;
        IReadOnlyList<JsonElement> snapshot = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            ownerMembership = (await wire.MembershipOfAsync(world.SpaceId, world.OwnerId)).Id;
            (_, quietTask) = await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Nobody here " + Suffix());

            await using var owner = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

            await owner.SendAsync(SyncWire.Present(world.TaskId));
            _ = await owner.ReceivePresenceAsync(world.TaskId, _ => true);

            await using var arriving = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await arriving.SendAsync(SyncWire.Ping());
            snapshot = await arriving.ReceiveUntilAsync("pong");
        });

        Assert.Equal("welcome", SyncWire.StringIn(snapshot[0], "type"));

        var presence = Assert.Single(snapshot, frame => SyncWire.StringIn(frame, "type") == "presence");

        Assert.True(SyncWire.IsPresenceFor(presence, world.TaskId), presence.GetRawText());
        Assert.Equal([ownerMembership], SyncWire.OthersIn(presence));
        Assert.DoesNotContain(snapshot, frame => SyncWire.IsPresenceFor(frame, quietTask));
    }

    /// <summary>
    /// A connection is present on at most one Task: a <c>present</c> for a second Task removes it from the first (the Member
    /// hears the first Task emptied and the second naming the Owner); an <c>absent</c> for a Task it is not on changes
    /// nothing (no frame before the fence); and closing the socket removes it from the Task it was on.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1 - no present/absent handling yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Priority", "P1")]
    public async Task A_connection_is_present_on_one_Task_at_a_time_and_leaves_when_it_closes()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var ownerMembership = Guid.Empty;
        var second = Guid.Empty;
        IReadOnlyList<Guid> firstAfterMove = [];
        IReadOnlyList<Guid> secondAfterMove = [];
        IReadOnlyList<JsonElement> afterStrayAbsent = [];
        IReadOnlyList<Guid> secondAfterClose = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            ownerMembership = (await wire.MembershipOfAsync(world.SpaceId, world.OwnerId)).Id;
            (_, second) = await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Second " + Suffix());

            await using var member = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var owner = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

            try
            {
                await owner.SendAsync(SyncWire.Present(world.TaskId));
                _ = await member.ReceivePresenceAsync(world.TaskId, others => others.Count == 1);

                await owner.SendAsync(SyncWire.Present(second));
                firstAfterMove = SyncWire.OthersIn((await member.ReceivePresenceAsync(world.TaskId, others => others.Count == 0))[^1]);
                secondAfterMove = SyncWire.OthersIn((await member.ReceivePresenceAsync(second, others => others.Count == 1))[^1]);

                await owner.SendAsync(SyncWire.Absent(world.TaskId));
                await owner.SendAsync(SyncWire.Ping());
                _ = await owner.ReceiveUntilAsync("pong");
                await member.SendAsync(SyncWire.Ping());
                afterStrayAbsent = await member.ReceiveUntilAsync("pong");
            }
            finally
            {
                await owner.DisposeAsync();
            }

            secondAfterClose = SyncWire.OthersIn((await member.ReceivePresenceAsync(second, others => others.Count == 0))[^1]);
        });

        Assert.Empty(firstAfterMove);
        Assert.Equal([ownerMembership], secondAfterMove);
        Assert.DoesNotContain(afterStrayAbsent, frame => SyncWire.StringIn(frame, "type") == "presence");
        Assert.Empty(secondAfterClose);
    }

    /// <summary>
    /// Presence needs only read access, and a refused editing lease leaves it untouched: a Viewer's <c>present</c> is seen by
    /// the Owner, and its <c>join</c>, refused <c>insufficient-role</c>, removes nothing; a Member refused
    /// <c>edit-refused</c> at the ten-editor bound stays present too. Only the <c>absent</c> after it empties the Task.
    /// </summary>
    /// <param name="refusal">How the editing lease is refused.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC1 - no present frame yet; a refused lease must leave Presence untouched")]
    [InlineData("viewer")]
    [InlineData("bound")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Priority", "P1")]
    public async Task A_Viewer_and_an_editor_refused_at_the_bound_are_both_present(string refusal)
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<Guid> seen = [];
        IReadOnlyList<JsonElement> afterRefusal = [];
        IReadOnlyList<Guid> afterAbsent = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, refusal == "viewer" ? "viewer" : "member");

            var editors = new List<SyncSocket>();

            try
            {
                if (refusal == "bound")
                {
                    for (var index = 0; index < 10; index++)
                    {
                        var socket = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

                        editors.Add(socket);
                        _ = await JoinedEditorAsync(socket, world.TaskId);
                    }
                }

                await using var watcher = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
                await using var present = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

                await present.SendAsync(SyncWire.Present(world.TaskId));
                seen = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => others.Contains(world.EditorMembershipId)))[^1]);

                await present.SendAsync(SyncWire.Join(world.TaskId));
                _ = await present.ReceiveUntilAsync(refusal == "viewer" ? "refused" : "edit-refused");
                await watcher.SendAsync(SyncWire.Ping());
                afterRefusal = await watcher.ReceiveUntilAsync("pong");

                await present.SendAsync(SyncWire.Absent(world.TaskId));
                afterAbsent = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => !others.Contains(world.EditorMembershipId)))[^1]);
            }
            finally
            {
                foreach (var socket in editors)
                {
                    await socket.DisposeAsync();
                }
            }
        });

        Assert.Contains(world.EditorMembershipId, seen);
        Assert.DoesNotContain(afterRefusal, frame => SyncWire.IsPresenceFor(frame, world.TaskId) && !SyncWire.OthersIn(frame).Contains(world.EditorMembershipId));
        Assert.DoesNotContain(world.EditorMembershipId, afterAbsent);
    }

    /// <summary>
    /// A <c>present</c> naming a Task of another Space, on a valid lease, is answered <c>refused { taskId, not-available }</c>,
    /// byte-identical (but for the id) to one naming a Task that exists nowhere; no <c>presence</c> frame reaches the sender,
    /// a watcher in its Space, or a watcher in the other Space.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1, AC3 - present is today an unknown frame type")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P1")]
    public async Task A_present_naming_another_Spaces_Task_is_refused_as_a_Task_that_exists_nowhere()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var other = default(SyncWorld);
        var answers = new List<string>();
        var heard = new List<JsonElement>();

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            other = await SyncWorldAsync(client, database, wire, "member");

            await using var sender = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var ownWatcher = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var otherWatcher = await SyncWire.ConnectAsync(client, other.Owner, other.SpaceId, ClientOrigin);

            foreach (var taskId in new[] { other.TaskId, Guid.NewGuid() })
            {
                await sender.SendAsync(SyncWire.Present(taskId));

                var frames = await sender.ReceiveUntilAsync("refused");

                heard.AddRange(frames);
                answers.Add(frames[^1].GetRawText().Replace(taskId.ToString("D"), "{taskId}", StringComparison.OrdinalIgnoreCase));
            }

            foreach (var watcher in new[] { sender, ownWatcher, otherWatcher })
            {
                await watcher.SendAsync(SyncWire.Ping());
                heard.AddRange(await watcher.ReceiveUntilAsync("pong"));
            }
        });

        Assert.Contains(ProblemTypes.NotAvailable, answers[0], StringComparison.Ordinal);
        Assert.Contains("\"type\":\"refused\"", answers[0], StringComparison.Ordinal);
        Assert.Equal(answers[0], answers[1]);
        Assert.DoesNotContain(heard, frame => SyncWire.StringIn(frame, "type") == "presence");
    }

    /// <summary>
    /// A Member removed while present: its connection closes <c>4403 access-ended</c>, and the Owner's socket receives a
    /// <c>presence</c> for the Task without that Membership.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC2 - no present frame yet; removal must take the Member out of the others")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-3")]
    [Trait("Requirement", "AR-16")]
    [Trait("Priority", "P1")]
    public async Task A_Member_removed_while_present_is_closed_access_ended_and_leaves_the_others()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        int? code = null;
        IReadOnlyList<Guid> before = [];
        IReadOnlyList<Guid> after = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var watcher = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var removed = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await removed.SendAsync(SyncWire.Present(world.TaskId));
            before = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => others.Count > 0))[^1]);

            var answered = await RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId);

            Assert.True(answered.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(answered));

            _ = await removed.DrainToCloseAsync();
            code = removed.CloseCode;
            after = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => !others.Contains(world.EditorMembershipId)))[^1]);
        });

        Assert.Equal([world.EditorMembershipId], before);
        Assert.Equal(SyncWire.AccessEnded.Code, code);
        Assert.Empty(after);
    }

    /// <summary>
    /// Behaviour, not the bound (the bound is <c>PresenceTimingTests</c>' at the default): with the Presence silence deadline
    /// lowered, a present tab that stops sending drops out of the others while its connection stays open, so its next
    /// <c>ping</c> is answered. The idle limit is unchanged.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC2 - no Presence silence deadline yet")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "NFR-3")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task A_silent_present_tab_drops_out_of_the_others_and_keeps_its_connection()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<Guid> dropped = [];
        IReadOnlyList<JsonElement> stillOpen = [];
        var lowered = new Dictionary<string, string>(Configured, StringComparer.Ordinal) { [SyncWire.PresenceSilenceSetting] = "00:00:01" };

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, lowered, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var watcher = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var silent = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await silent.SendAsync(SyncWire.Present(world.TaskId));
            _ = await watcher.ReceivePresenceAsync(world.TaskId, others => others.Contains(world.EditorMembershipId));

            // The silent tab sends nothing more; the server's own deadline drops its Presence.
            dropped = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => !others.Contains(world.EditorMembershipId)))[^1]);

            await silent.SendAsync(SyncWire.Ping());
            stillOpen = await silent.ReceiveUntilAsync("pong");
        });

        Assert.Empty(dropped);
        Assert.Equal("pong", SyncWire.StringIn(stillOpen[^1], "type"));
    }

    /// <summary>
    /// Presence never reveals activity in another Space (I-16). An Account that is a Member of Spaces A and B has a Task of A
    /// open: a socket in B opened after it gets an empty snapshot, and hears nothing naming the Account. The plant proves the
    /// observer would have heard it: the same Account opening a Task of B is seen at once, under its B Membership, and no
    /// frame anywhere carries its A Membership or its AccountId.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC3 - no present frame yet, so the planted signal is never seen")]
    [Trait("Requirement", "FR-32")]
    [Trait("Requirement", "UX-DR38")]
    [Trait("Requirement", "FR-34")]
    [Trait("Priority", "P1")]
    public async Task Presence_in_one_Space_never_reaches_a_socket_in_another_Space_of_the_same_Account()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var spaceB = Guid.NewGuid();
        var taskB = Guid.Empty;
        var membershipB = Guid.Empty;
        IReadOnlyList<JsonElement> snapshot = [];
        IReadOnlyList<JsonElement> heard = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var ownerBAddress = RandomAddress();
            var ownerB = await SignedInAsync(client, ownerBAddress);

            await SeedAssignableSpaceAsync(database, spaceB, "Other " + Suffix(), await AccountIdOfAsync(database, ownerBAddress));
            await wire.AddMembershipAsync(spaceB, world.EditorId, "member");
            membershipB = (await wire.MembershipOfAsync(spaceB, world.EditorId)).Id;
            (_, taskB) = await TaskThroughTheProductAsync(ownerB, spaceB, "In B " + Suffix());
            await MadePresentAsync(ownerB, spaceB);
            await MadePresentAsync(world.Editor, spaceB);

            await using var inA = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await inA.SendAsync(SyncWire.Present(world.TaskId));
            await inA.SendAsync(SyncWire.Ping());
            _ = await inA.ReceiveUntilAsync("pong");

            await using var observer = await SyncWire.ConnectAsync(client, ownerB, spaceB, ClientOrigin);

            await observer.SendAsync(SyncWire.Ping());
            snapshot = await observer.ReceiveUntilAsync("pong");

            await using var inB = await SyncWire.ConnectAsync(client, world.Editor, spaceB, ClientOrigin);

            await inB.SendAsync(SyncWire.Present(taskB));
            heard = await observer.ReceivePresenceAsync(taskB, others => others.Contains(membershipB));
        });

        Assert.DoesNotContain(snapshot, frame => SyncWire.StringIn(frame, "type") == "presence");
        Assert.All(heard.Where(frame => SyncWire.StringIn(frame, "type") == "presence"), frame => Assert.True(SyncWire.IsPresenceFor(frame, taskB), frame.GetRawText()));
        Assert.All([.. snapshot, .. heard], frame =>
        {
            var raw = frame.GetRawText();

            Assert.DoesNotContain(world.EditorMembershipId.ToString("D"), raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(world.EditorId.ToString("D"), raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(world.TaskId.ToString("D"), raw, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>
    /// A session in which two Members open the same Task logs the Space, and never either Account's email address or any
    /// MembershipId; anchored on the <c>presence</c> frame actually exchanged, so the absence is about a real session.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC1 - no present frame yet, so no presence frame anchors the log check")]
    [Trait("Requirement", "NFR-6")]
    [Trait("Requirement", "FR-32")]
    [Trait("Priority", "P1")]
    public async Task A_session_that_sends_present_logs_no_email_or_MembershipId()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var editorAddress = RandomAddress();
        var ownerMembership = Guid.Empty;
        IReadOnlyList<Guid> exchanged = [];

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member", editorAddress);
            ownerMembership = (await wire.MembershipOfAsync(world.SpaceId, world.OwnerId)).Id;

            await using var owner = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var member = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await owner.SendAsync(SyncWire.Present(world.TaskId));
            await member.SendAsync(SyncWire.Present(world.TaskId));
            exchanged = SyncWire.OthersIn((await owner.ReceivePresenceAsync(world.TaskId, others => others.Count > 0))[^1]);
        });

        Assert.Equal([world.EditorMembershipId], exchanged);
        Assert.Contains(world.SpaceId.ToString("D"), log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(editorAddress, log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(world.EditorMembershipId.ToString("D"), log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ownerMembership.ToString("D"), log, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A tab that only sends frames keeps its Account counted for the Session bound: with less than half the window left on
    /// its <c>SpacePresence</c> row, a <c>present</c> (or a <c>changes</c>) refreshes the row to a full window, inside the unit
    /// of work it already opens.
    /// </summary>
    /// <param name="frame">The frame that refreshes.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC9 - no refresh-only member of the Session-bound port yet")]
    [InlineData("present")]
    [InlineData("changes")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P2")]
    public async Task A_socket_only_tab_refreshes_its_Session_presence_row(string frame)
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        DateTimeOffset? refreshed = null;
        var sentAt = DateTimeOffset.MinValue;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = frame == "changes" ? await JoinedEditorAsync(socket, world.TaskId) : null;

            // After the upgrade (which refreshes through the pipeline), so only the frame can bring the row back.
            await SetSessionPresenceExpiryAsync(database, world.SpaceId, world.EditorId, TimeSpan.FromMinutes(1));
            sentAt = DateTimeOffset.UtcNow;

            if (editor is null)
            {
                await socket.SendAsync(SyncWire.Present(world.TaskId));
                _ = await socket.ReceivePresenceAsync(world.TaskId, _ => true);
            }
            else
            {
                var change = editor.Insert(0, "keeps me counted");

                await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
                _ = await socket.ReceiveUntilAsync("answer");
            }

            refreshed = await SessionPresenceExpiryAsync(database, world.SpaceId, world.EditorId);
        });

        Assert.NotNull(refreshed);
        Assert.True(refreshed.Value > sentAt.AddMinutes(10), $"The row expires at {refreshed:O}; a refresh gives a full 15-minute window from {sentAt:O}.");
    }

    /// <summary>
    /// The refresh never admits: with the Account's <c>SpacePresence</c> row gone, a <c>present</c> is still served (the Owner
    /// hears it) and inserts no row, because a missing row means the bound has not admitted this Account.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC9 - no present frame or refresh-only member yet")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Priority", "P2")]
    public async Task The_refresh_on_present_never_inserts_a_missing_Session_presence_row()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<Guid> heard = [];
        DateTimeOffset? row = DateTimeOffset.MinValue;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var watcher = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await DeleteSessionPresenceAsync(database, world.SpaceId, world.EditorId);
            await socket.SendAsync(SyncWire.Present(world.TaskId));
            heard = SyncWire.OthersIn((await watcher.ReceivePresenceAsync(world.TaskId, others => others.Count > 0))[^1]);
            row = await SessionPresenceExpiryAsync(database, world.SpaceId, world.EditorId);
        });

        Assert.Equal([world.EditorMembershipId], heard);
        Assert.Null(row);
    }

    /// <summary>
    /// The newcomer race at the Session bound (<c>deferred-work.md:315</c>): 49 Accounts present, two newcomers' first requests
    /// held behind the Space's <c>SpacePresence</c> application lock until both wait on it (<c>LCK_M_%</c>), then released:
    /// exactly one <c>200</c> and one <c>409 bound-reached</c>, and 50 live rows. Today no lock is taken, so neither waits.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC9 - the newcomer path takes no application lock yet")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AR-30")]
    [Trait("Requirement", "AD-25")]
    [Trait("Priority", "P2")]
    public async Task Two_newcomers_at_49_overlapped_on_the_lock_admit_one_and_refuse_the_other_at_the_bound()
    {
        var database = Available();
        var wire = Wire();
        var crowded = Guid.NewGuid();
        WireResponse[] raced = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var (addressA, addressB) = (RandomAddress(), RandomAddress());
            var a = await SignedInAsync(client, addressA);
            var b = await SignedInAsync(client, addressB);
            var accountA = await AccountIdOfAsync(database, addressA);
            var accountB = await AccountIdOfAsync(database, addressB);
            var others = await SeedCrowdedSpaceAsync(database, crowded, accountA, PresenceBound - 1);

            await wire.AddMembershipAsync(crowded, accountB, "member");
            await RecordPresenceAsync(database, crowded, others, DateTimeOffset.UtcNow.AddMinutes(10));

            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(crowded, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, SpacePresenceLockOf(crowded), cancellationToken);

            var enteringA = a.GetAsync(SpaceRoutes.StatusesOf(crowded));
            var enteringB = b.GetAsync(SpaceRoutes.StatusesOf(crowded));

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, Task.WhenAll(enteringA, enteringB), cancellationToken);
            await held.CommitAsync(cancellationToken);

            raced = await Task.WhenAll(enteringA, enteringB);
        });

        Assert.Single(raced, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal(ProblemTypes.BoundReached, ProblemType(Assert.Single(raced, answer => answer.StatusCode == HttpStatusCode.Conflict)));
        Assert.Equal(PresenceBound, await LivePresenceCountAsync(database, crowded));
    }

    /// <summary>
    /// The newcomer lock serialises newcomers only: an Account already present is served while the Space's
    /// <c>SpacePresence</c> lock is held by someone else. Green today (no lock exists); a standing gate that the lock must keep
    /// off the refresh path.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AD-25")]
    [Trait("Priority", "P2")]
    public async Task An_Account_already_present_is_served_while_the_newcomer_lock_is_held()
    {
        var database = Available();
        var crowded = Guid.NewGuid();
        WireResponse? served = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var address = RandomAddress();
            var session = await SignedInAsync(client, address);
            var accountId = await AccountIdOfAsync(database, address);
            var others = await SeedCrowdedSpaceAsync(database, crowded, accountId, PresenceBound - 1);

            await RecordPresenceAsync(database, crowded, [.. others, accountId], DateTimeOffset.UtcNow.AddMinutes(10));

            var cancellationToken = TestContext.Current.CancellationToken;

            await using var holder = await database.OpenForSpaceAsync(crowded, cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, SpacePresenceLockOf(crowded), cancellationToken);

            // A deadline, not a synchronisation: a request that waited on the held lock would never answer while it is held.
            served = await session.GetAsync(SpaceRoutes.StatusesOf(crowded)).WaitAsync(SyncWire.ReceiveDeadline, cancellationToken);
            await held.RollbackAsync(cancellationToken);
        });

        Assert.True(served?.StatusCode == HttpStatusCode.OK, Described(served));
    }

    private static async Task SetSessionPresenceExpiryAsync(RegistrationDatabase database, Guid spaceId, Guid accountId, TimeSpan fromNow)
    {
        await using var connection = await database.OpenForSpaceAsync(spaceId, TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE dbo.[SpacePresence] SET ExpiresAt = @expires WHERE AccountId = @account";
        command.Parameters.Add(new SqlParameter("@expires", DateTimeOffset.UtcNow + fromNow));
        command.Parameters.Add(new SqlParameter("@account", accountId));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    private static async Task DeleteSessionPresenceAsync(RegistrationDatabase database, Guid spaceId, Guid accountId)
    {
        await using var connection = await database.OpenForSpaceAsync(spaceId, TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "DELETE dbo.[SpacePresence] WHERE AccountId = @account";
        command.Parameters.Add(new SqlParameter("@account", accountId));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<DateTimeOffset?> SessionPresenceExpiryAsync(RegistrationDatabase database, Guid spaceId, Guid accountId)
    {
        await using var connection = await database.OpenForSpaceAsync(spaceId, TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT ExpiresAt FROM dbo.[SpacePresence] WHERE AccountId = @account";
        command.Parameters.Add(new SqlParameter("@account", accountId));

        // The column is datetimeoffset, so a present row reads back as one.
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as DateTimeOffset?;
    }
}
