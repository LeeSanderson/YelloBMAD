using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Accounts;
using Yello.Contracts.Tasks;
using Yello.Merge;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

public abstract partial class ActiveSpaceEndpointTests
{
    internal const string ForeignOrigin = "https://elsewhere.example";

    /// <summary>
    /// A seeded Space with an Owner and one other Member at <paramref name="role"/>, both signed in through the product and
    /// present in the Space, and one Task created through the product.
    /// </summary>
    internal static async Task<SyncWorld> SyncWorldAsync(HttpClient client, RegistrationDatabase database, WireDatabase wire, string role, string? editorAddress = null)
    {
        var (ownerAddress, address) = (RandomAddress(), editorAddress ?? RandomAddress());
        var spaceId = Guid.NewGuid();
        var spaceName = "Synced " + Suffix();
        var taskTitle = "Edited together " + Suffix();
        var owner = await SignedInAsync(client, ownerAddress);
        var ownerId = await AccountIdOfAsync(database, ownerAddress);

        await SeedAssignableSpaceAsync(database, spaceId, spaceName, ownerId);

        var editor = await SignedInAsync(client, address);
        var editorId = await AccountIdOfAsync(database, address);

        await wire.AddMembershipAsync(spaceId, editorId, role);

        var membershipId = (await wire.MembershipOfAsync(spaceId, editorId)).Id;
        var (_, taskId) = await TaskThroughTheProductAsync(owner, spaceId, taskTitle);

        await MadePresentAsync(owner, spaceId);
        await MadePresentAsync(editor, spaceId);
        await editor.FetchAntiforgeryTokenAsync();

        return new SyncWorld(spaceId, spaceName, taskId, taskTitle, owner, ownerId, editor, editorId, membershipId);
    }

    /// <summary>
    /// Joins the Task for editing and loads an editor under the identity and from the state the server answered.
    /// </summary>
    internal static async Task<ITextReplica> JoinedEditorAsync(SyncSocket socket, Guid taskId)
    {
        await socket.SendAsync(SyncWire.Join(taskId));

        var joined = (await socket.ReceiveUntilAsync("joined"))[^1];
        var identity = Guid.Parse(SyncWire.StringIn(joined, "replicaId") ?? string.Empty);

        return Port(TaskDescriptionSliceWire.Strategy.LoadReplica(new ReplicaId(identity), SyncWire.BytesIn(joined, "state") ?? []));
    }

    internal static T Port<T>(Decoded<T> decoded)
        where T : class
    {
        Assert.Equal(ChangeAdmission.Admitted, decoded.Admission);

        return Assert.IsType<T>(decoded.Value, exactMatch: false);
    }

    /// <summary>
    /// The Owner and one other Member of a seeded Space, and a Task in it.
    /// </summary>
    internal readonly record struct SyncWorld(
        Guid SpaceId,
        string SpaceName,
        Guid TaskId,
        string TaskTitle,
        WireSession Owner,
        Guid OwnerId,
        WireSession Editor,
        Guid EditorId,
        Guid EditorMembershipId);
}

/// <summary>
/// The sync channel over a real socket: the upgrade is resolved, refused and recorded like any Space-scoped request; the
/// connection grants nothing by itself and carries a lease that is checked in memory on every frame; the editor joins a Task,
/// sends its batches into the description slice and hears the other editors' admitted changes after they commit; the 11th
/// editor is refused with the bound's reason and keeps read access; and a Membership change closes the socket with a stable
/// reason, pushed, never polled.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here.</b> These cases need the Memberships machinery this class already has (seeded Spaces with a Status, Members
/// added under the Space's key, the removal, Role change, leave and Space deletion over the wire, the Memberships lock held
/// in a test transaction), so they reuse its one database rather than start another.
/// </para>
/// <para>
/// <b>The wire.</b> The route, subprotocol, frame shapes, close codes and problem types are <see cref="SyncWire"/>'s, which
/// reads them from the contract.
/// </para>
/// <para>
/// <b>Seed constraints.</b> <see cref="ActiveSpaceEndpointTests.SeedAssignableSpaceAsync"/> writes the Space, its Owner's Membership (one Owner per
/// Space, <c>UX_Membership_SpaceId_Owner</c>) and one <c>StatusDefinition</c>, so a Task created through the product
/// satisfies the composite <c>(SpaceId, StatusId)</c> and <c>(SpaceId, ProjectId)</c> keys; other Members are added once per
/// Space (<c>AK_Membership_SpaceId_AccountId</c>) for Accounts the product registered. Every description row is written by
/// the product through the channel or the REST route, so its <c>(SpaceId, TaskId)</c> key to <c>Task</c> and its
/// <c>AuthorAccountId</c> key to <c>Account</c> hold.
/// </para>
/// <para>
/// <b>Nothing waits for time.</b> "Nothing was answered" is read by draining to the close; the idle case lowers the limit
/// through <see cref="SyncWire.IdleLimitSetting"/> rather than waiting 75 s.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceSyncTests
{
    /// <summary>
    /// The upgrade is answered <c>101</c> with the channel's subprotocol, and the first frame is
    /// <c>welcome { protocol, role }</c> naming the Role the pipeline resolved: the browser cannot read the <c>101</c>'s
    /// headers, so the Role travels in the frame.
    /// </summary>
    /// <param name="role">The connecting Member's Role, by stable code.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("member")]
    [InlineData("viewer")]
    [Trait("Requirement", "AR-15")]
    [Trait("Requirement", "AD-8")]
    public async Task The_upgrade_is_accepted_and_the_first_frame_welcomes_with_the_leases_Role(string role)
    {
        var database = Available();
        var wire = Wire();
        JsonElement? welcome = null;
        var status = default(HttpStatusCode);
        string? protocol = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, role);

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            (status, protocol) = (socket.UpgradeStatus, socket.SubProtocol);
            welcome = await socket.ReceiveAsync();
        });

        Assert.Equal(HttpStatusCode.SwitchingProtocols, status);
        Assert.Equal(SyncWire.Protocol, protocol);
        Assert.NotNull(welcome);
        Assert.Equal("welcome", SyncWire.StringIn(welcome.Value, "type"));
        Assert.Equal(SyncWire.Protocol, SyncWire.StringIn(welcome.Value, "protocol"));
        Assert.Equal(role, SyncWire.StringIn(welcome.Value, "role"));
    }

    /// <summary>
    /// A browser that speaks HTTP/2 to the Host opens the channel with an extended <c>CONNECT</c>, not an HTTP/1.1 upgrade,
    /// and reaches the same channel: <c>200</c> with the subprotocol, then <c>welcome</c> with the lease's Role.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-15")]
    [Trait("Requirement", "NFR-2")]
    public async Task The_upgrade_over_HTTP_2_reaches_the_channel_as_the_HTTP_1_1_upgrade_does()
    {
        var database = Available();
        var wire = Wire();
        JsonElement? welcome = null;
        var status = default(HttpStatusCode);
        string? protocol = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectOverHttp2Async(client, world.Editor, world.SpaceId, ClientOrigin);

            (status, protocol) = (socket.UpgradeStatus, socket.SubProtocol);
            welcome = await socket.ReceiveAsync();
        });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(SyncWire.Protocol, protocol);
        Assert.NotNull(welcome);
        Assert.Equal("welcome", SyncWire.StringIn(welcome.Value, "type"));
        Assert.Equal("member", SyncWire.StringIn(welcome.Value, "role"));
    }

    /// <summary>
    /// The HTTP/2 upgrade is exempt from anti-forgery, so the channel's own refusals are all that stand in front of it: a
    /// foreign or absent <c>Origin</c> is <c>403</c>, a Space the Account is not a Member of is the boundary <c>404</c>, and no
    /// Session is <c>401</c>, exactly as on the HTTP/1.1 upgrade.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "AD-7")]
    public async Task The_upgrade_over_HTTP_2_is_refused_as_the_HTTP_1_1_upgrade_is()
    {
        var database = Available();
        var wire = Wire();
        var foreignSpace = Guid.NewGuid();
        HttpStatusCode? foreignOrigin = null;
        HttpStatusCode? noOrigin = null;
        HttpStatusCode? notAMember = null;
        HttpStatusCode? noSession = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");
            var strangerAddress = RandomAddress();

            _ = await SignedInAsync(client, strangerAddress);
            await SeedAssignableSpaceAsync(database, foreignSpace, "Foreign " + Suffix(), await AccountIdOfAsync(database, strangerAddress));

            foreignOrigin = await SyncWire.UpgradeStatusOverHttp2Async(client, world.Editor, world.SpaceId, ForeignOrigin);
            noOrigin = await SyncWire.UpgradeStatusOverHttp2Async(client, world.Editor, world.SpaceId, origin: null);
            notAMember = await SyncWire.UpgradeStatusOverHttp2Async(client, world.Editor, foreignSpace, ClientOrigin);
            noSession = await SyncWire.UpgradeStatusOverHttp2Async(client, new WireSession(client), world.SpaceId, ClientOrigin);
        });

        Assert.Equal(HttpStatusCode.Forbidden, foreignOrigin);
        Assert.Equal(HttpStatusCode.Forbidden, noOrigin);
        Assert.Equal(HttpStatusCode.NotFound, notAMember);
        Assert.Equal(HttpStatusCode.Unauthorized, noSession);
    }

    /// <summary>
    /// While a socket is open, no session of the Host's holds a transaction in this database: the upgrade's unit of work
    /// committed before the socket was accepted. A Role change of the connected Member, which takes the Memberships lock
    /// Exclusive, answers without waiting.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-1")]
    public async Task An_open_socket_holds_no_transaction()
    {
        var database = Available();
        var wire = Wire();
        var openTransactions = -1;
        WireResponse? changed = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            Assert.NotNull(await socket.ReceiveAsync());

            await using (var observer = await database.OpenWithoutSpaceContextAsync(TestContext.Current.CancellationToken))
            await using (var command = observer.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = DB_ID() AND open_transaction_count > 0 AND session_id <> @@SPID";
                openTransactions = Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }

            changed = await ChangeRoleOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId, "viewer");
        });

        Assert.Equal(0, openTransactions);
        Assert.True(changed?.StatusCode == HttpStatusCode.OK, $"The Role change while the socket was open: {Described(changed)}");
    }

    /// <summary>
    /// A plain <c>GET</c> on the route, with no upgrade, is <c>400 sync-upgrade-required</c>; an upgrade offering no
    /// supported subprotocol is <c>400 sync-protocol-unsupported</c>. Anchored on a served upgrade of the same Member.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-15")]
    [Trait("Requirement", "AD-19")]
    public async Task A_plain_GET_and_an_unsupported_subprotocol_are_each_refused_400()
    {
        var database = Available();
        var wire = Wire();
        WireResponse? plain = null;
        WireResponse? unsupported = null;
        var served = default(HttpStatusCode);

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using (var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin))
            {
                served = socket.UpgradeStatus;
            }

            plain = await world.Editor.GetAsync(SyncWire.RouteOf(world.SpaceId));
            unsupported = await SyncWire.RefusedAsync(world.Editor, world.SpaceId, ClientOrigin, "yello.sync.v0");
        });

        Assert.Equal(HttpStatusCode.SwitchingProtocols, served);
        Assert.True(plain?.StatusCode == HttpStatusCode.BadRequest, Described(plain));
        Assert.Equal(SyncWire.UpgradeRequiredType, ProblemType(plain));
        Assert.True(unsupported?.StatusCode == HttpStatusCode.BadRequest, Described(unsupported));
        Assert.Equal(SyncWire.ProtocolUnsupportedType, ProblemType(unsupported));
    }

    /// <summary>
    /// The upgrade for a Space the Account is not a Member of answers exactly as one that exists nowhere: the boundary
    /// <c>404 not-available</c>, recorded <c>CrossSpace</c>, no socket.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "AD-20")]
    public async Task The_upgrade_for_a_foreign_Space_is_the_boundary_404_recorded_CrossSpace()
    {
        var database = Available();
        var wire = Wire();
        var foreignSpace = Guid.NewGuid();
        var editorId = Guid.Empty;
        WireResponse? foreign = null;
        WireResponse? nowhere = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            editorId = world.EditorId;
            var strangerAddress = RandomAddress();

            _ = await SignedInAsync(client, strangerAddress);
            await SeedAssignableSpaceAsync(database, foreignSpace, "Foreign " + Suffix(), await AccountIdOfAsync(database, strangerAddress));

            foreign = await SyncWire.RefusedAsync(world.Editor, foreignSpace, ClientOrigin, SyncWire.Protocol);
            nowhere = await SyncWire.RefusedAsync(world.Editor, Guid.NewGuid(), ClientOrigin, SyncWire.Protocol);
        });

        Assert.True(foreign?.StatusCode == HttpStatusCode.NotFound, Described(foreign));
        Assert.Equal(ProblemTypes.NotAvailable, ProblemType(foreign));
        Assert.Equal(nowhere?.Body, foreign.Body);
        Assert.Contains(await RefusalsOfAsync(database, editorId), row => row.TargetSpaceId == foreignSpace && row.Kind == "CrossSpace");
    }

    /// <summary>
    /// No Session is the no-credential <c>401</c>; a bearer Token on the upgrade is the <c>401</c> a Session-only route
    /// gives. Neither opens a socket.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-4")]
    [Trait("Requirement", "AD-7")]
    public async Task No_Session_and_a_bearer_Token_are_each_refused_401()
    {
        var database = Available();
        var wire = Wire();
        WireResponse? anonymous = null;
        WireResponse? token = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");
            var issued = await IssueAsync(world.Editor, world.SpaceId, "sync script");

            using var document = JsonDocument.Parse(issued.Body);
            var bearer = document.RootElement.GetProperty("token").GetString() ?? string.Empty;
            var headers = SyncWire.UpgradeHeaders(ClientOrigin, SyncWire.Protocol);

            anonymous = await new WireSession(client).SendWithHeadersAsync(HttpMethod.Get, SyncWire.RouteOf(world.SpaceId), null, headers, withAntiforgeryToken: false);
            token = await world.Editor.SendWithTokenAndHeadersAsync(HttpMethod.Get, SyncWire.RouteOf(world.SpaceId), bearer, null, headers);
        });

        Assert.True(anonymous?.StatusCode == HttpStatusCode.Unauthorized, Described(anonymous));
        Assert.True(token?.StatusCode == HttpStatusCode.Unauthorized, Described(token));
    }

    /// <summary>
    /// An <c>Origin</c> that is absent or not exactly the client's is <c>403 sync-origin-refused</c>, judged before the Space
    /// is resolved: the answer is the same for the Member's own Space and a Space that exists nowhere, and no refusal is
    /// recorded, because no Space was judged.
    /// </summary>
    /// <param name="origin">The <c>Origin</c> sent, or <c>null</c> for none.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(ForeignOrigin)]
    [InlineData("https://client.yello.test.elsewhere.example")]
    [InlineData(null)]
    [Trait("Requirement", "AD-3")]
    public async Task An_absent_or_foreign_Origin_is_403_sync_origin_refused_before_the_Space_is_resolved(string? origin)
    {
        var database = Available();
        var wire = Wire();
        var editorId = Guid.Empty;
        var refusalsBefore = 0;
        WireResponse? own = null;
        WireResponse? nowhere = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            editorId = world.EditorId;
            refusalsBefore = (await RefusalsOfAsync(database, editorId)).Count;
            own = await SyncWire.RefusedAsync(world.Editor, world.SpaceId, origin, SyncWire.Protocol);
            nowhere = await SyncWire.RefusedAsync(world.Editor, Guid.NewGuid(), origin, SyncWire.Protocol);
        });

        Assert.True(own?.StatusCode == HttpStatusCode.Forbidden, Described(own));
        Assert.Equal(SyncWire.OriginRefusedType, ProblemType(own));
        Assert.Equal(own.Body, nowhere?.Body);
        Assert.Equal(refusalsBefore, (await RefusalsOfAsync(database, editorId)).Count);
    }

    /// <summary>
    /// A Viewer may hold a lease, but its <c>join</c> and its <c>changes</c> are each answered
    /// <c>refused { type: insufficient-role }</c>, recorded <c>InsufficientRole</c>, nothing written, and the connection stays
    /// open (a <c>ping</c> is answered after them).
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-20")]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AR-20")]
    public async Task A_Viewers_join_and_changes_are_refused_recorded_and_the_connection_stays()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> frames = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "viewer");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = TaskDescriptionSliceWire.NewEditor();
            var change = editor.Insert(0, "viewer text");

            await socket.SendAsync(SyncWire.Join(world.TaskId));
            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            await socket.SendAsync(SyncWire.Ping());
            frames = await socket.ReceiveUntilAsync("pong");
        });

        var refusals = frames.Where(frame => SyncWire.StringIn(frame, "type") == "refused").ToList();

        Assert.Equal(2, refusals.Count);
        Assert.All(refusals, frame => Assert.Equal(ProblemTypes.InsufficientRole, SyncWire.StringIn(frame, "problem") ?? SyncWire.StringIn(frame, "reason")));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
        Assert.Equal(2, (await RefusalsOfAsync(database, world.EditorId)).Count(row => row.TargetSpaceId == world.SpaceId && row.Kind == "InsufficientRole"));
    }

    /// <summary>
    /// A frame that does not parse, or names an unknown <c>type</c>, is answered <c>refused { invalid-sync-frame }</c>; a
    /// batch over the cap (257 changes) is answered <c>refused { description-batch-too-large }</c>. Nothing is written and the
    /// connection stays: a <c>ping</c> after each is answered.
    /// </summary>
    /// <param name="shape">Which bad frame is sent.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("not-json")]
    [InlineData("unknown-type")]
    [InlineData("over-the-cap")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_bad_frame_is_refused_writes_nothing_and_keeps_the_connection(string shape)
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        IReadOnlyList<JsonElement> frames = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await socket.SendAsync(SyncWire.Join(world.TaskId));
            _ = await socket.ReceiveUntilAsync("joined");

            var editor = TaskDescriptionSliceWire.NewEditor();
            var bad = shape switch
            {
                "not-json" => "{ this is not json",
                "unknown-type" => """{"type":"subscribe-everything"}""",
                _ => SyncWire.Changes(world.TaskId, Enumerable.Range(0, TaskDescriptionWire.MaximumChangesPerBatch + 1).Select(index => editor.Insert(index, "x").Encoded.ToArray()), editor.Version.Encoded.ToArray()),
            };

            await socket.SendAsync(bad);
            await socket.SendAsync(SyncWire.Ping());
            frames = await socket.ReceiveUntilAsync("pong");
        });

        var refused = Assert.Single(frames, frame => SyncWire.StringIn(frame, "type") == "refused");
        var expected = shape == "over-the-cap" ? ProblemTypes.DescriptionBatchTooLarge : SyncWire.InvalidFrameType;

        Assert.Equal(expected, SyncWire.StringIn(refused, "problem") ?? SyncWire.StringIn(refused, "reason"));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// A binary message closes the connection <c>4400 protocol-error</c>; so does a text message over 1 MiB, before its
    /// content could be judged.
    /// </summary>
    /// <param name="shape">Which message is sent.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("binary")]
    [InlineData("over-a-mebibyte")]
    [Trait("Requirement", "AD-8")]
    [Trait("Priority", "P1")]
    public async Task A_binary_or_oversized_message_closes_with_protocol_error(string shape)
    {
        var database = Available();
        var wire = Wire();
        int? code = null;
        string? reason = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await socket.ReceiveAsync();

            if (shape == "binary")
            {
                await socket.SendAsync([1, 2, 3], WebSocketMessageType.Binary);
            }
            else
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(new string(' ', (1024 * 1024) + 1)), WebSocketMessageType.Text);
            }

            _ = await socket.DrainToCloseAsync();
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.Equal(SyncWire.ProtocolError.Code, code);
        Assert.Equal(SyncWire.ProtocolError.Reason, reason);
    }

    /// <summary>
    /// <c>join</c> answers <c>joined { taskId, replicaId, state, version }</c>: the server allocates the editor's identity
    /// (never the empty one, never the Task's own, different per join), and the frame carries no text, so an editor loaded
    /// from its state holds the description's text and nothing else can disagree with it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-17")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-13")]
    public async Task Join_answers_a_server_allocated_identity_and_a_state_with_no_text()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var joins = new List<JsonElement>();

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var seed = TaskDescriptionSliceWire.NewEditor();

            TaskDescriptionSliceWire.AssertAnswered(
                await world.Editor.SendWithHeadersAsync(HttpMethod.Post, TaskDescriptionWire.ChangesOf(world.SpaceId, world.TaskId), TaskDescriptionSliceWire.BatchOf(seed, seed.Insert(0, "seeded text")), NoKey),
                refused: 0);

            for (var index = 0; index < 2; index++)
            {
                await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

                await socket.SendAsync(SyncWire.Join(world.TaskId));
                joins.Add((await socket.ReceiveUntilAsync("joined"))[^1]);
            }
        });

        var identities = joins.Select(joined => Guid.Parse(SyncWire.StringIn(joined, "replicaId") ?? string.Empty)).ToList();

        Assert.All(identities, identity => Assert.NotEqual(Guid.Empty, identity));
        Assert.All(identities, identity => Assert.NotEqual(world.TaskId, identity));
        Assert.Equal(2, identities.Distinct().Count());
        Assert.All(joins, joined => Assert.False(joined.TryGetProperty("text", out _), $"The joined frame carries text: {joined}"));

        var loaded = TaskDescriptionSliceWire.Strategy.LoadReplica(new ReplicaId(identities[0]), SyncWire.BytesIn(joins[0], "state") ?? []);

        Assert.Equal(ChangeAdmission.Admitted, loaded.Admission);
        Assert.Equal("seeded text", loaded.Value!.Text);
    }

    /// <summary>
    /// A <c>changes</c> frame on a joined Task goes through the description slice: one row per change, authored by the
    /// connected Account, the projection updated, and an <c>answer { taskId, refused, version, missing }</c> of the REST
    /// answer's shape. Without a join the same frame is <c>refused { not-joined }</c> and writes nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-17")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "FR-31")]
    public async Task Changes_on_a_joined_Task_go_through_the_slice_and_without_a_join_are_refused()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        JsonElement? notJoined = null;
        JsonElement? answer = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var stray = TaskDescriptionSliceWire.NewEditor();

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [stray.Insert(0, "stray").Encoded.ToArray()], stray.Version.Encoded.ToArray()));
            notJoined = (await socket.ReceiveUntilAsync("refused"))[^1];

            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, "over the channel");

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            answer = (await socket.ReceiveUntilAsync("answer"))[^1];
        });

        Assert.Equal(ProblemTypes.SyncNotJoined, SyncWire.StringIn(notJoined!.Value, "problem"));
        Assert.NotNull(answer);
        Assert.Equal(["missing", "refused", "taskId", "type", "version"], answer.Value.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(0, answer.Value.GetProperty("refused").GetArrayLength());

        var row = Assert.Single(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));

        Assert.Equal(world.EditorId, row.AuthorAccountId);
        Assert.Equal("over the channel", await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// A <c>join</c> and a <c>changes</c> naming a Task of another Space, on a valid lease, are each answered
    /// <c>refused { not-available }</c>, byte-identical to the answer for a Task id that exists nowhere, and nothing is
    /// written in either Space.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-2")]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "FR-34")]
    public async Task A_join_or_changes_naming_another_Spaces_Task_is_refused_as_a_Task_that_exists_nowhere()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var other = default(SyncWorld);
        var answers = new List<string>();

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            other = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = TaskDescriptionSliceWire.NewEditor();
            var change = editor.Insert(0, "foreign");

            foreach (var taskId in new[] { other.TaskId, Guid.NewGuid() })
            {
                await socket.SendAsync(SyncWire.Join(taskId));
                answers.Add((await socket.ReceiveUntilAsync("refused"))[^1].GetRawText().Replace(taskId.ToString("D"), "{taskId}", StringComparison.OrdinalIgnoreCase));
                await socket.SendAsync(SyncWire.Changes(taskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
                answers.Add((await socket.ReceiveUntilAsync("refused"))[^1].GetRawText().Replace(taskId.ToString("D"), "{taskId}", StringComparison.OrdinalIgnoreCase));
            }
        });

        Assert.Contains("not-available", answers[0], StringComparison.Ordinal);
        Assert.Equal(answers[0], answers[2]);
        Assert.Equal(answers[1], answers[3]);
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, other.SpaceId, other.TaskId));
        Assert.Empty(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// After one editor's <c>changes</c> commits, every other connection joined to that Task receives
    /// <c>arrived { taskId, changes }</c> carrying exactly the appended changes, and applying them gives the projection; the
    /// sender receives its <c>answer</c>, not an <c>arrived</c>; a connection joined to another Task receives nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-17")]
    [Trait("Requirement", "AD-14")]
    public async Task Admitted_changes_arrive_at_the_other_editors_of_the_Task_after_they_commit()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var listenerText = string.Empty;
        IReadOnlyList<JsonElement> senderFrames = [];
        IReadOnlyList<JsonElement> elsewhereFrames = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var (_, otherTask) = await TaskThroughTheProductAsync(world.Owner, world.SpaceId, "Elsewhere " + Suffix());

            await using var sender = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var listener = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            await using var elsewhere = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(sender, world.TaskId);
            var heard = await JoinedEditorAsync(listener, world.TaskId);

            _ = await JoinedEditorAsync(elsewhere, otherTask);

            var change = editor.Insert(0, "heard by the other");

            await sender.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            senderFrames = await sender.ReceiveUntilAsync("answer");

            var arrived = (await listener.ReceiveUntilAsync("arrived"))[^1];

            foreach (var bytes in SyncWire.BytesListIn(arrived, "changes"))
            {
                Assert.Equal(ChangeAdmission.Admitted, heard.Apply(Port(TaskDescriptionSliceWire.Strategy.DecodeChange(bytes))));
            }

            listenerText = heard.Text;

            // The fence: a ping answered after the commit shows the third connection was sent nothing before it.
            await elsewhere.SendAsync(SyncWire.Ping());
            elsewhereFrames = await elsewhere.ReceiveUntilAsync("pong");
        });

        Assert.DoesNotContain(senderFrames, frame => SyncWire.StringIn(frame, "type") == "arrived");
        Assert.Equal("heard by the other", listenerText);
        Assert.Equal(await TaskDescriptionSliceWire.DescriptionAsync(database, world.SpaceId, world.TaskId), listenerText);
        Assert.DoesNotContain(elsewhereFrames, frame => SyncWire.StringIn(frame, "type") == "arrived");
    }

    /// <summary>
    /// Ten editing leases on one Task are admitted; the 11th <c>join</c> is answered
    /// <c>edit-refused { taskId, type: bound-reached, bound: concurrent-editors-per-task, limit: 10 }</c> from the bound
    /// registry, with no <c>AccessRefusal</c> recorded. Read access is unaffected: the refused connection stays open and the
    /// description still reads <c>200</c>. When one editor leaves, the next join is admitted.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-30")]
    [Trait("Requirement", "NFR-8")]
    [Trait("Requirement", "AD-25")]
    [Trait("Requirement", "UX-DR35")]
    public async Task The_eleventh_editor_is_refused_at_the_bound_and_keeps_read_access()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var refusalsBefore = 0;
        JsonElement? refused = null;
        IReadOnlyList<JsonElement> afterRefusal = [];
        WireResponse? read = null;
        JsonElement? readmitted = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");
            refusalsBefore = (await RefusalsOfAsync(database, world.EditorId)).Count;

            var sockets = new List<SyncSocket>();

            try
            {
                for (var index = 0; index < 10; index++)
                {
                    var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

                    sockets.Add(socket);
                    _ = await JoinedEditorAsync(socket, world.TaskId);
                }

                await using var eleventh = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

                await eleventh.SendAsync(SyncWire.Join(world.TaskId));
                refused = (await eleventh.ReceiveUntilAsync("edit-refused"))[^1];
                await eleventh.SendAsync(SyncWire.Ping());
                afterRefusal = await eleventh.ReceiveUntilAsync("pong");
                read = await TaskDescriptionSliceWire.ReadAsync(new Actor(world.Editor, world.EditorId, world.SpaceId), world.SpaceId, world.TaskId);

                await sockets[0].SendAsync(SyncWire.Leave(world.TaskId));
                await sockets[0].SendAsync(SyncWire.Ping());
                _ = await sockets[0].ReceiveUntilAsync("pong");
                await eleventh.SendAsync(SyncWire.Join(world.TaskId));
                readmitted = (await eleventh.ReceiveUntilAsync("joined"))[^1];
            }
            finally
            {
                foreach (var socket in sockets)
                {
                    await socket.DisposeAsync();
                }
            }
        });

        Assert.NotNull(refused);
        Assert.Equal(world.TaskId.ToString("D"), SyncWire.StringIn(refused.Value, "taskId"));
        Assert.Equal(ProblemTypes.BoundReached, SyncWire.StringIn(refused.Value, "problem"));
        Assert.Equal("concurrent-editors-per-task", SyncWire.StringIn(refused.Value, "bound"));
        Assert.Equal(10, refused.Value.GetProperty("limit").GetInt32());
        Assert.NotEmpty(afterRefusal);
        Assert.True(read?.StatusCode == HttpStatusCode.OK, Described(read));
        Assert.NotNull(readmitted);
        Assert.Equal(refusalsBefore, (await RefusalsOfAsync(database, world.EditorId)).Count);
    }

    /// <summary>
    /// A Task moved to another Project while a connection holds its editing lease keeps the lease: the next
    /// <c>changes</c> frame is admitted and written.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-27")]
    [Trait("Requirement", "AR-17")]
    [Trait("Priority", "P1")]
    public async Task A_Task_moved_to_another_Project_keeps_its_editing_lease()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        WireResponse? moved = null;
        JsonElement? answer = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            var destination = await NamedProjectAsync(world.Owner, world.SpaceId, "Destination " + Suffix());

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);

            moved = await world.Owner.SendWithHeadersAsync(HttpMethod.Post, TaskRoutes.ProjectMoveOf(world.SpaceId, world.TaskId), ProjectMoveWire.Body(destination), NoKey);

            var change = editor.Insert(0, "after the move");

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            answer = (await socket.ReceiveUntilAsync("answer"))[^1];
        });

        Assert.True(moved?.StatusCode == HttpStatusCode.OK, Described(moved));
        Assert.Equal(0, answer!.Value.GetProperty("refused").GetArrayLength());
        Assert.Single(await TaskDescriptionSliceWire.RowsAsync(database, world.SpaceId, world.TaskId));
    }

    /// <summary>
    /// A Membership change closes the connected Member's socket with the reason the change earns, pushed by the
    /// <c>MembershipChanged</c> subscriber: removal and leaving <c>4403 access-ended</c>; a Role change that keeps the
    /// Membership <c>4409 role-changed</c>; a Space deletion <c>4403 access-ended</c>. The log carries one
    /// <c>SyncLeaseInvalidated</c> line per closed connection after the publish.
    /// </summary>
    /// <param name="change">The Membership change.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("removal")]
    [InlineData("leave")]
    [InlineData("role-change")]
    [InlineData("space-deletion")]
    [Trait("Requirement", "AR-16")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "NFR-2")]
    public async Task A_Membership_change_closes_the_open_socket_with_its_reason(string change)
    {
        var database = Available();
        var wire = Wire();
        int? code = null;
        string? reason = null;
        var expected = change == "role-change" ? SyncWire.RoleChanged : SyncWire.AccessEnded;

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            _ = await socket.ReceiveAsync();

            var answered = change switch
            {
                "removal" => await RemoveOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId),
                "leave" => await LeaveOverWireAsync(world.Editor, world.SpaceId),
                "role-change" => await ChangeRoleOverWireAsync(world.Owner, world.SpaceId, world.EditorMembershipId, "viewer"),
                _ => await DeleteSpaceOverWireAsync(world.Owner, world.SpaceId, key: null),
            };

            Assert.True(answered.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(answered));

            _ = await socket.DrainToCloseAsync();
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.Equal(expected.Code, code);
        Assert.Equal(expected.Reason, reason);

        var lines = log.Split('\n');
        var published = Array.FindIndex(lines, line => line.Contains(MembershipWire.PublishedEvent, StringComparison.Ordinal));

        Assert.True(published >= 0, "No MembershipChangedPublished line.");
        Assert.Contains(lines.Skip(published), line => line.Contains("SyncLeaseInvalidated", StringComparison.Ordinal));
    }

    /// <summary>
    /// Sign-out and Account deletion end every connection of the Account with <c>4401 session-ended</c>, in every Space it
    /// had open; a socket of another Account in the same Space stays open.
    /// </summary>
    /// <param name="end">How the Session ends.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("sign-out")]
    [InlineData("account-deletion")]
    [Trait("Requirement", "AR-16")]
    [Trait("Requirement", "NFR-2")]
    [Trait("Requirement", "FR-6")]
    public async Task Sign_out_and_Account_deletion_end_every_connection_of_the_Account(string end)
    {
        var database = Available();
        var wire = Wire();
        int? code = null;
        string? reason = null;
        IReadOnlyList<JsonElement> bystander = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var ended = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            await using var other = await SyncWire.ConnectAsync(client, world.Owner, world.SpaceId, ClientOrigin);

            _ = await ended.ReceiveAsync();
            _ = await other.ReceiveAsync();

            await world.Editor.FetchAntiforgeryTokenAsync();

            if (end == "account-deletion")
            {
                // The Account owns its Personal Space, which refuses the deletion until it is gone; it is not this Space.
                var refused = await AccountDeletionWire.DeleteAsync(world.Editor);

                foreach (var owned in AccountDeletionWire.OwnedSpacesIn(refused.Body))
                {
                    Assert.Equal(HttpStatusCode.NoContent, (await DeleteSpaceOverWireAsync(world.Editor, owned.Id, key: null)).StatusCode);
                }
            }

            var answered = end == "sign-out"
                ? await world.Editor.DeleteAsync(SessionRoutes.Authenticate)
                : await AccountDeletionWire.DeleteAsync(world.Editor);

            Assert.True(answered.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, Described(answered));

            _ = await ended.DrainToCloseAsync();
            (code, reason) = (ended.CloseCode, ended.CloseReason);

            await other.SendAsync(SyncWire.Ping());
            bystander = await other.ReceiveUntilAsync("pong");
        });

        Assert.Equal(SyncWire.SessionEnded.Code, code);
        Assert.Equal(SyncWire.SessionEnded.Reason, reason);
        Assert.NotEmpty(bystander);
    }

    /// <summary>
    /// A <c>ping</c> is answered <c>pong</c> from memory; a connection that sends nothing for the (lowered) idle limit is
    /// closed <c>4408 idle</c> by cancelling its pending receive.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-15")]
    [Trait("Requirement", "AD-10")]
    [Trait("Priority", "P1")]
    public async Task A_ping_is_answered_and_a_silent_connection_is_closed_idle()
    {
        var database = Available();
        var wire = Wire();
        IReadOnlyList<JsonElement> answered = [];
        int? code = null;
        string? reason = null;
        var lowered = new Dictionary<string, string>(Configured, StringComparer.Ordinal) { [SyncWire.IdleLimitSetting] = "00:00:02" };

        await HostProcess.RunAsync(fixture.ConnectionString!, lowered, async client =>
        {
            var world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);

            await socket.SendAsync(SyncWire.Ping());
            answered = await socket.ReceiveUntilAsync("pong");

            // Silence: the server's own receive cancellation closes the socket; the drain only reads what it sends.
            _ = await socket.DrainToCloseAsync();
            (code, reason) = (socket.CloseCode, socket.CloseReason);
        });

        Assert.Equal("pong", SyncWire.StringIn(answered[^1], "type"));
        Assert.Equal(SyncWire.Idle.Code, code);
        Assert.Equal(SyncWire.Idle.Reason, reason);
    }

    /// <summary>
    /// Leases do not survive a restart and no admitted change is lost: a change is answered (so committed), the Host process
    /// is killed between that answer and the client's next frame, the socket ends with it, a new Host starts on the same
    /// database, and a reconnected editor's <c>joined</c> state holds the change.
    /// </summary>
    /// <remarks>
    /// The harness stops a Host by killing its process, which sends no close; the <c>restarting</c> close a graceful stop
    /// sends is the registry's own case (<c>SyncLeaseRegistryTests</c>).
    /// </remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-8")]
    [Trait("Requirement", "AD-14")]
    [Trait("Priority", "P1")]
    public async Task A_restart_loses_no_admitted_change_and_leases_do_not_survive_it()
    {
        var database = Available();
        var wire = Wire();
        int? code = null;
        var ended = false;
        var rejoinedText = string.Empty;
        var editorAddress = RandomAddress();
        var world = default(SyncWorld);

        await using (var first = await RunningHost.StartAsync(fixture.ConnectionString!, Configured))
        {
            world = await SyncWorldAsync(first.Client, database, wire, "member", editorAddress);

            var socket = await SyncWire.ConnectAsync(first.Client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, "survives the restart");

            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            _ = await socket.ReceiveUntilAsync("answer");

            await first.DisposeAsync();

            try
            {
                _ = await socket.DrainToCloseAsync();
            }
            catch (WebSocketException)
            {
                // The transport went with the process: no close frame, which is what a kill gives.
            }

            (code, ended) = (socket.CloseCode, true);
            await socket.DisposeAsync();
        }

        await using (var second = await RunningHost.StartAsync(fixture.ConnectionString!, Configured))
        {
            var again = await SignedInWithoutRegisteringAsync(second.Client, editorAddress);

            await using var socket = await SyncWire.ConnectAsync(second.Client, again, world.SpaceId, ClientOrigin);

            rejoinedText = (await JoinedEditorAsync(socket, world.TaskId)).Text;
        }

        Assert.True(ended);
        Assert.True(code is null || code == SyncWire.Restarting.Code, $"The old socket closed {code}, not by the process's end.");
        Assert.Equal("survives the restart", rejoinedText);
    }

    /// <summary>
    /// A session that connects, joins and sends logs the Space and the frame types, and never the description text, the
    /// encoded payload, the Task's title or the Space's name. The sockets are closed before the log is read, because the
    /// upgrade's request-finished line is written only at close.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "NFR-6")]
    public async Task The_channel_logs_no_payload_text_title_or_Space_name()
    {
        var database = Available();
        var wire = Wire();
        var world = default(SyncWorld);
        var secretText = "secret-description-" + Suffix();
        var payload = string.Empty;

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            world = await SyncWorldAsync(client, database, wire, "member");

            await using var socket = await SyncWire.ConnectAsync(client, world.Editor, world.SpaceId, ClientOrigin);
            var editor = await JoinedEditorAsync(socket, world.TaskId);
            var change = editor.Insert(0, secretText);

            payload = Convert.ToBase64String(change.Encoded.Span);
            await socket.SendAsync(SyncWire.Changes(world.TaskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));
            _ = await socket.ReceiveUntilAsync("answer");
        });

        Assert.Contains(world.SpaceId.ToString("D"), log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secretText, log, StringComparison.Ordinal);
        Assert.DoesNotContain(payload, log, StringComparison.Ordinal);
        Assert.DoesNotContain(world.TaskTitle, log, StringComparison.Ordinal);
        Assert.DoesNotContain(world.SpaceName, log, StringComparison.Ordinal);
    }
}
