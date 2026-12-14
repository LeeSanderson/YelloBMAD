using System.Net;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Projects;
using Yello.Contracts.Tasks;
using Yello.Merge;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

public abstract partial class ActiveSpaceEndpointTests
{
    internal static readonly string TaskDeletedFrame = Yello.Contracts.Sync.SyncFrameTypes.TaskDeleted;

    /// <summary>
    /// Two joined editors type the same starting text in, as a shared point that is not part of the concurrency under test.
    /// </summary>
    internal static async Task SeedSharedTextAsync(SyncSocket a, ITextReplica first, SyncSocket b, ITextReplica second, Guid taskId, string text)
    {
        var seed = first.Insert(0, text);

        await a.SendAsync(SyncWire.Changes(taskId, [seed.Encoded.ToArray()], first.Version.Encoded.ToArray()));
        _ = await a.ReceiveUntilAsync("answer");
        ApplyEverything(second, [(await b.ReceiveUntilAsync("arrived"))[^1]]);
        Assert.Equal(text, second.Text);
    }

    /// <summary>
    /// The frames up to and including both this socket's <c>answer</c> and the other editor's <c>arrived</c>, in whichever
    /// order the server sent them.
    /// </summary>
    internal static async Task<IReadOnlyList<JsonElement>> AnswerAndArrivalAsync(SyncSocket socket)
    {
        var frames = (await socket.ReceiveUntilAsync("answer")).ToList();

        if (!frames.Exists(frame => SyncWire.StringIn(frame, "type") == "arrived"))
        {
            frames.AddRange(await socket.ReceiveUntilAsync("arrived"));
        }

        return frames;
    }

    /// <summary>
    /// Applies every change an <c>arrived</c> carried and every change an <c>answer</c> said the editor lacked.
    /// </summary>
    internal static void ApplyEverything(ITextReplica replica, IEnumerable<JsonElement> frames)
    {
        foreach (var frame in frames)
        {
            var carried = SyncWire.StringIn(frame, "type") switch
            {
                "arrived" => SyncWire.BytesListIn(frame, "changes"),
                "answer" => SyncWire.BytesListIn(frame, "missing"),
                _ => [],
            };

            foreach (var bytes in carried)
            {
                Assert.Equal(ChangeAdmission.Admitted, replica.Apply(Port(TaskDescriptionSliceWire.Strategy.DecodeChange(bytes))));
            }
        }
    }

    internal static async Task AssertEveryCopyAgreesAsync(RegistrationDatabase database, SyncWorld world, (string First, string Second) texts, IEnumerable<string> present)
    {
        var projection = await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId);
        var rebuilt = TaskDescriptionSliceWire.RebuiltText(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));

        Assert.Equal(texts.First, texts.Second);
        Assert.Equal(texts.First, projection);
        Assert.Equal(texts.First, rebuilt);
        Assert.All(present, glyph => Assert.Contains(glyph, texts.First, StringComparison.Ordinal));
    }

    /// <summary>
    /// A third Member of the Space, registered and signed in through the product and present in the Space.
    /// </summary>
    internal static async Task<WireSession> ThirdMemberAsync(HttpClient client, RegistrationDatabase database, WireDatabase wire, Guid spaceId)
    {
        var address = RandomAddress();
        var session = await SignedInAsync(client, address);

        await wire.AddMembershipAsync(spaceId, await AccountIdOfAsync(database, address), "member");
        await MadePresentAsync(session, spaceId);
        await session.FetchAntiforgeryTokenAsync();

        return session;
    }
}

/// <summary>
/// Two or more people editing one description over real sockets: concurrent batches to different regions and to the same
/// region leave every replica, the rebuilt log and the projection identical; only newly appended changes are relayed; an
/// origin belongs to the Account it was allocated to; deleting the Task, or its Project, tells every editor with a
/// <c>task-deleted</c> frame and keeps their connections; a bulk move of the Task's Status keeps the editing lease.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here.</b> The cases need this class's sync world (a seeded Space, a second Member, a Task made through the product)
/// and its socket helpers, so they reuse its one database rather than start another.
/// </para>
/// <para>
/// <b>Never a position the requirement does not fix.</b> Each editor types a unique glyph; the cases assert every copy is
/// identical and holds each glyph, never where it landed.
/// </para>
/// <para>
/// <b>Seed constraints:</b> as <c>ActiveSpaceEndpointTests.Sync.cs</c>. The third Member is an Account the product
/// registered, added once to the Space (<c>AK_Membership_SpaceId_AccountId</c>). Every Task, Project and description row is
/// written by the product; the race case's one SQL statement is the product's Task row lock, taken and released, never a
/// write.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceSyncTests(MigratedDatabaseFixture databaseFixture)
    : ActiveSpaceEndpointTests(databaseFixture)
{
    /// <summary>
    /// Two editors send batches to different regions, each built before either saw the other's. After both answers and
    /// arrivals, both replicas, the text the log rebuilds to and the projection are identical and hold both editors' text.
    /// Green before strict admission; a standing gate it must keep.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    public async Task Concurrent_edits_to_different_regions_both_survive_and_every_copy_agrees()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var texts = (First: string.Empty, Second: string.Empty);

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var a = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var b = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var first = await JoinedEditorAsync(a, world.TaskId);
            var second = await JoinedEditorAsync(b, world.TaskId);

            await SeedSharedTextAsync(a, first, b, second, world.TaskId, "0123456789");

            var left = first.Insert(2, "Ⓐ");
            var right = second.Insert(8, "Ⓑ");

            await a.SendAsync(SyncWire.Changes(world.TaskId, [left.Encoded.ToArray()], first.Version.Encoded.ToArray()));
            await b.SendAsync(SyncWire.Changes(world.TaskId, [right.Encoded.ToArray()], second.Version.Encoded.ToArray()));

            ApplyEverything(first, await AnswerAndArrivalAsync(a));
            ApplyEverything(second, await AnswerAndArrivalAsync(b));
            texts = (first.Text, second.Text);
        });

        await AssertEveryCopyAgreesAsync(database, world, texts, ["Ⓐ", "Ⓑ", "01", "9"]);
    }

    /// <summary>
    /// Two editors each replace the same word with their own glyph, concurrently. Both replicas, the rebuilt log and the
    /// projection are identical, the word is gone, both glyphs are present, and a later read serves that projection. Green
    /// before strict admission; a standing gate it must keep.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    public async Task Concurrent_edits_over_the_same_region_converge_to_the_persisted_text()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var texts = (First: string.Empty, Second: string.Empty);
        WireResponse? read = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var a = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var b = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var first = await JoinedEditorAsync(a, world.TaskId);
            var second = await JoinedEditorAsync(b, world.TaskId);

            await SeedSharedTextAsync(a, first, b, second, world.TaskId, "the shared sentence");

            var mine = new[] { first.Delete(4, 6), first.Insert(4, "Ⓐ") };
            var theirs = new[] { second.Delete(4, 6), second.Insert(4, "Ⓑ") };

            await a.SendAsync(SyncWire.Changes(world.TaskId, mine.Select(change => change.Encoded.ToArray()), first.Version.Encoded.ToArray()));
            await b.SendAsync(SyncWire.Changes(world.TaskId, theirs.Select(change => change.Encoded.ToArray()), second.Version.Encoded.ToArray()));

            ApplyEverything(first, await AnswerAndArrivalAsync(a));
            ApplyEverything(second, await AnswerAndArrivalAsync(b));
            texts = (first.Text, second.Text);
            read = await TaskDescriptionSliceWire.ReadAsync(new Actor(world.Owner, world.OwnerId, world.SpaceId), world.SpaceId, world.TaskId);
        });

        await AssertEveryCopyAgreesAsync(database, world, texts, ["Ⓐ", "Ⓑ", "the ", " sentence"]);
        Assert.DoesNotContain("shared", texts.First, StringComparison.Ordinal);
        Assert.True(read?.StatusCode == HttpStatusCode.OK, Described(read));
        Assert.Equal(texts.First, TaskDescriptionWire.TextIn(read.Body));
    }

    /// <summary>
    /// The relay carries only what the store appended: a batch resent after it was admitted is answered with nothing refused,
    /// and the listener receives no <c>arrived</c> for it (fenced by a ping answered after the resend's answer).
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-13")]
    public async Task A_resent_batch_is_answered_and_relayed_to_nobody()
    {
        var database = Available();
        var wire = Wire();
        JsonElement? resendAnswer = null;
        IReadOnlyList<JsonElement> afterResend = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var sender = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var listener = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(sender, world.TaskId);

            _ = await JoinedEditorAsync(listener, world.TaskId);

            var batch = SyncWire.Changes(world.TaskId, [editor.Insert(0, "sent once").Encoded.ToArray()], editor.Version.Encoded.ToArray());

            await sender.SendAsync(batch);
            _ = await sender.ReceiveUntilAsync("answer");
            _ = await listener.ReceiveUntilAsync("arrived");

            await sender.SendAsync(batch);
            resendAnswer = (await sender.ReceiveUntilAsync("answer"))[^1];

            await listener.SendAsync(SyncWire.Ping());
            afterResend = await listener.ReceiveUntilAsync("pong");
        });

        Assert.NotNull(resendAnswer);
        Assert.Equal(0, resendAnswer.Value.GetProperty("refused").GetArrayLength());
        Assert.DoesNotContain(afterResend, frame => SyncWire.StringIn(frame, "type") == "arrived");
    }

    /// <summary>
    /// The identity a <c>join</c> allocates is bound to the joining Account. Another Member, joined to the same Task, sending a
    /// change under that identity is refused at its position and writes nothing; the identity's own editor's first change is
    /// then admitted.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-8")]
    public async Task A_change_sent_under_another_editors_identity_is_refused_and_that_editor_continues()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        JsonElement? forged = null;
        JsonElement? real = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var victim = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var forgerSocket = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(victim, world.TaskId);

            _ = await JoinedEditorAsync(forgerSocket, world.TaskId);

            // Made before the real editor writes anything, so nothing collides and only the binding can refuse it.
            var forger = TaskDescriptionSliceWire.Strategy.CreateReplica(editor.Id);
            var forgedChange = forger.Insert(0, "forged");

            await forgerSocket.SendAsync(SyncWire.Changes(world.TaskId, [forgedChange.Encoded.ToArray()], forger.Version.Encoded.ToArray()));
            forged = (await forgerSocket.ReceiveUntilAsync("answer"))[^1];

            var own = editor.Insert(0, "real");

            await victim.SendAsync(SyncWire.Changes(world.TaskId, [own.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            real = (await victim.ReceiveUntilAsync("answer"))[^1];
        });

        Assert.Equal(0, Assert.Single(forged!.Value.GetProperty("refused").EnumerateArray()).GetInt32());
        Assert.Equal(0, real!.Value.GetProperty("refused").GetArrayLength());

        var rows = await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId);

        Assert.Single(rows);
        Assert.Equal(world.EditorId, rows[0].AuthorAccountId);
        Assert.Equal("real", await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// Deleting the Task, or the Project it is in, over REST by a third Member sends <c>task-deleted { taskId }</c> to both
    /// editors joined to it, after the deletion commits; each connection stays open and its next <c>changes</c> for that
    /// Task is refused <c>not-joined</c>; the log carries one <c>SyncTaskEnded</c> line per editor.
    /// </summary>
    /// <param name="deleted">What is deleted: the Task, or its Project.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("task")]
    [InlineData("project")]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task Deleting_the_Task_or_its_Project_tells_every_editor_and_keeps_their_connections(string deleted)
    {
        var database = Available();
        var wire = Wire();
        var taskId = Guid.Empty;
        WireResponse? deletion = null;
        var told = new List<JsonElement>();
        var afterwards = new List<JsonElement>();

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");
            var (projectId, ownTask) = await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Going " + Suffix());
            var deleter = await ThirdMemberAsync(client, database, wire, world.SpaceId);

            taskId = ownTask;

            await using var a = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var b = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var editors = new[] { (Socket: a, Replica: await JoinedEditorAsync(a, taskId)), (Socket: b, Replica: await JoinedEditorAsync(b, taskId)) };

            deletion = deleted == "task"
                ? await deleter.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, taskId), content: null, NoKey)
                : await deleter.SendWithHeadersAsync(HttpMethod.Delete, ProjectRoutes.ProjectOf(world.SpaceId, projectId), content: null, NoKey);

            foreach (var (socket, replica) in editors)
            {
                told.Add((await socket.ReceiveUntilAsync(TaskDeletedFrame))[^1]);

                var late = replica.Insert(0, "too late");

                await socket.SendAsync(SyncWire.Changes(taskId, [late.Encoded.ToArray()], replica.Version.Encoded.ToArray()));
                afterwards.Add((await socket.ReceiveUntilAsync("refused"))[^1]);
            }
        });

        Assert.True(deletion?.StatusCode == HttpStatusCode.NoContent, Described(deletion));
        Assert.Equal(2, told.Count);
        Assert.All(told, frame => Assert.Equal(taskId.ToString("D"), SyncWire.StringIn(frame, "taskId")));
        Assert.All(afterwards, frame => Assert.Equal(ProblemTypes.SyncNotJoined, SyncWire.StringIn(frame, "problem")));
        Assert.Equal(2, log.Split('\n').Count(line => line.Contains("SyncTaskEnded", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A deletion queued behind an in-flight <c>changes</c> commits after it: the test holds the Task row, the change queues on
    /// it, the deletion queues behind the change, and the hold is released. The change is answered with nothing refused, and
    /// only then does <c>task-deleted</c> arrive.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-14")]
    [Trait("Priority", "P1")]
    public async Task A_deletion_queued_behind_an_in_flight_change_lets_the_change_answer_first()
    {
        var database = Available();
        var wire = Wire();
        var cancellationToken = TestContext.Current.CancellationToken;
        IReadOnlyList<JsonElement> answered = [];
        IReadOnlyList<JsonElement> then = [];
        WireResponse? deletion = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var (holder, held) = await TaskDescriptionSliceWire.HoldTaskAsync(database, world.SpaceId, world.TaskId);

            await using (holder)
            await using (held)
            {
                await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
                var change = editor.Insert(0, "before the end");

                await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));

                var answering = socket.ReceiveUntilAsync("answer");

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, answering, cancellationToken);

                var deleting = world.Owner.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), content: null, NoKey);

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, deleting, cancellationToken);
                await held.CommitAsync(cancellationToken);

                answered = await answering;
                then = await socket.ReceiveUntilAsync(TaskDeletedFrame);
                deletion = await deleting;
            }
        });

        Assert.Equal(0, answered[^1].GetProperty("refused").GetArrayLength());
        Assert.DoesNotContain(answered, frame => SyncWire.StringIn(frame, "type") == TaskDeletedFrame);
        Assert.Equal(TaskDeletedFrame, SyncWire.StringIn(then[^1], "type"));
        Assert.True(deletion?.StatusCode == HttpStatusCode.NoContent, Described(deletion));
    }

    /// <summary>
    /// A <c>changes</c> frame queued behind the deletion of a Task its connection held an editing lease on meets a Task that
    /// is gone, and is answered <c>task-deleted { taskId }</c>, never <c>refused not-available</c>: the connection already
    /// knew the Task, so nothing is disclosed. Nothing is written.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-23")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_change_that_meets_its_held_Task_gone_is_answered_task_deleted_not_refused()
    {
        var database = Available();
        var wire = Wire();
        var cancellationToken = TestContext.Current.CancellationToken;
        IReadOnlyList<JsonElement> frames = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var (holder, held) = await TaskDescriptionSliceWire.HoldTaskAsync(database, world.SpaceId, world.TaskId);

            await using (holder)
            await using (held)
            {
                await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
                var deleting = world.Owner.SendWithHeadersAsync(HttpMethod.Delete, TaskRoutes.TaskOf(world.SpaceId, world.TaskId), content: null, NoKey);

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, deleting, cancellationToken);

                var change = editor.Insert(0, "after the end");

                await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, deleting, cancellationToken);
                await held.CommitAsync(cancellationToken);

                Assert.Equal(HttpStatusCode.NoContent, (await deleting).StatusCode);

                // Fenced: the ping is answered after the queued change was served.
                await socket.SendAsync(SyncWire.Ping());
                frames = await socket.ReceiveUntilAsync("pong");
            }
        });

        Assert.Contains(frames, frame => SyncWire.StringIn(frame, "type") == TaskDeletedFrame);
        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == "refused");
        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == "answer");
    }

    /// <summary>
    /// Every Task of the editor's Task's Status bulk-moved to another Project while the editor holds the lease: the lease is
    /// kept and the next <c>changes</c> is admitted and written. Green today; a standing gate the deletion end must keep.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "FR-41")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_bulk_move_of_the_Tasks_Status_keeps_the_editing_lease()
    {
        var database = Available();
        var wire = Wire();
        var spaceId = Guid.Empty;
        var taskId = Guid.Empty;
        WireResponse? moved = null;
        JsonElement? answer = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");
            var (sourceId, movedTask) = await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Carried along " + Suffix());
            var destination = await NamedProjectAsync(world.Owner, world.SpaceId, "Destination " + Suffix());
            var statusId = (await TaskWire.StatusesAsync(database, world.SpaceId))[0].Id;

            (spaceId, taskId) = (world.SpaceId, movedTask);

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, taskId);

            moved = await world.Owner.SendWithHeadersAsync(HttpMethod.Post, ProjectStatusRoutes.TasksToProjectOf(world.SpaceId, sourceId, statusId), ProjectMoveWire.Body(destination), NoKey);

            var change = editor.Insert(0, "after the bulk move");

            await socket.SendAsync(SyncWire.Changes(taskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            answer = (await socket.ReceiveUntilAsync("answer"))[^1];
        });

        Assert.True(moved?.StatusCode == HttpStatusCode.OK, Described(moved));
        Assert.Equal(0, answer!.Value.GetProperty("refused").GetArrayLength());
        Assert.Equal("after the bulk move", await TaskDescriptionSliceWire.DescriptionAsync(database, spaceId, taskId));
    }

    /// <summary>
    /// A Task title edit queued at its <c>UPDATE</c> behind the deletion of its Space answers the <c>404</c>, never a
    /// <c>500</c>: the test holds the Task row as an attribute writer meets it, the edit reads and queues, and the test
    /// deletes the Space in the same transaction, the cascade taking the Task. The edit meets its row gone, which it answers
    /// as the in-Space not-found, unrecorded and byte-identical to the boundary's; the member's next request meets the Space
    /// gone and is recorded <c>CrossSpace</c>.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "AD-1")]
    [Trait("Requirement", "AR-34")]
    [Trait("Priority", "P2")]
    public async Task A_Task_edit_queued_behind_its_Spaces_deletion_answers_the_boundary_404()
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        var memberId = Guid.Empty;
        var spaceId = Guid.Empty;
        var refusalsBefore = 0;
        WireResponse? answer = null;
        WireResponse? next = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var owner = await TaskWire.RegisterAsync(client, database);
            var member = await TaskWire.RegisterAsync(client, database);

            (spaceId, memberId) = (owner.SpaceId, member.AccountId);
            await TaskWire.AddMemberAsync(database, spaceId, memberId, "Member");

            var (_, taskId) = await TaskThroughTheProductAsync(owner.Session, spaceId, "Edited as the Space goes");

            // Present in the Space, so the edit writes nothing before its UPDATE.
            await MadePresentAsync(member.Session, spaceId);
            refusalsBefore = (await RefusalsOfAsync(database, memberId)).Count;

            await using var holder = await database.OpenForSpaceAsync(spaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await DeleteWire.HoldTaskRowAsync(holder, held, taskId, cancellationToken);

            var racing = member.Session.SendWithHeadersAsync(
                HttpMethod.Patch,
                TaskRoutes.TaskOf(spaceId, taskId),
                System.Net.Http.Json.JsonContent.Create(new { title = "Never written" }, options: JsonOptions),
                NoKey);

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, racing, cancellationToken);
            await HoldTheDeletionAsync(holder, held, spaceId, cancellationToken);
            await held.CommitAsync(cancellationToken);

            answer = await racing;

            // The edit found its row gone, an in-Space not-found it answers unrecorded; the next request finds the Space gone.
            Assert.Empty((await RefusalsOfAsync(database, memberId)).Skip(refusalsBefore));
            next = await member.Session.SendWithHeadersAsync(
                HttpMethod.Patch,
                TaskRoutes.TaskOf(spaceId, taskId),
                System.Net.Http.Json.JsonContent.Create(new { title = "Never written" }, options: JsonOptions),
                NoKey);
        });

        Assert.True(answer?.StatusCode == HttpStatusCode.NotFound, Described(answer));
        Assert.Equal(ProblemTypes.NotAvailable, ProblemType(answer));
        Assert.Equal(answer.Body, next?.Body);

        var refusal = Assert.Single((await RefusalsOfAsync(database, memberId)).Skip(refusalsBefore));

        Assert.Equal(spaceId, refusal.TargetSpaceId);
        Assert.Equal("CrossSpace", refusal.Kind);
    }
}
