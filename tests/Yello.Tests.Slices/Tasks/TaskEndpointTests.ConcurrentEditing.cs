using System.Net;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Tasks;
using Yello.Merge;
using Yello.Tests.Shared;
using static Yello.Tests.Slices.Tasks.TaskDescriptionSliceWire;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Tasks;

/// <summary>
/// The description's REST surface when several people edit: the server admits strictly, so a change built on one it refused
/// is refused too; each origin belongs to the Account that first wrote under it; a Viewer is served the text alone, and the
/// state an editor bootstraps from is on its own route behind the edit capability.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stand-ins.</b> The state route is <see cref="StateOf"/>, the plain read's path with <c>/state</c> appended, until
/// <c>TaskRoutes.DescriptionState</c> exists; then forward to it.
/// </para>
/// <para>
/// <b>Seed constraints:</b> every Account, Space, Project and Task is made through the product; Members are added once per
/// Space by <see cref="TaskWire.AddMemberAsync"/> for Accounts the product registered
/// (<c>AK_Membership_SpaceId_AccountId</c>); every description row is written by the product, so its
/// <c>(SpaceId, TaskId)</c> key to <c>Task</c> and its <c>AuthorAccountId</c> key to <c>Account</c> hold. The origin binding
/// table is read, never written, by these cases.
/// </para>
/// </remarks>
public sealed partial class TaskEndpointTests
{
    private static readonly string[] TextOnlyMembers = ["text"];

    private static readonly string[] StateMembers = ["state", "version"];

    /// <summary>
    /// A batch whose first change builds on a character the server does not hold, and whose second builds on the first, is
    /// answered <c>200</c> with both refused, and nothing is appended.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - the server holds a change it cannot place instead of refusing it and its dependents")]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-12")]
    public async Task A_change_built_on_a_change_the_server_refused_is_refused_too_and_nothing_is_appended()
    {
        var database = Available();
        Actor? owner = null;
        var taskId = Guid.Empty;
        WireResponse? answer = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            taskId = await TaskAsync(owner);

            var editor = NewEditor();
            var never = NewEditor();

            Assert.Equal(ChangeAdmission.Admitted, editor.Apply(never.Insert(0, "o")));

            var first = editor.Insert(1, "y");
            var second = editor.Insert(2, "z");

            answer = await SendChangesAsync(owner, owner.SpaceId, taskId, BatchOf(editor, first, second));
        });

        Assert.NotNull(owner);
        AssertAnswered(answer, refused: 2);
        Assert.Empty(await RowsAsync(database, owner.SpaceId, taskId));
        Assert.Equal(string.Empty, await DescriptionAsync(database, owner.SpaceId, taskId));
    }

    /// <summary>
    /// An origin belongs to the Account that first wrote under it. Another Member posting a change under it is refused at
    /// that position and writes nothing; the origin's own author's next change is admitted.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - no origin is bound to an Account, so the forged change is admitted and the real one collides")]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-11")]
    [Trait("Requirement", "AD-13")]
    public async Task A_change_posted_under_another_Accounts_origin_is_refused_and_the_origins_author_continues()
    {
        var database = Available();
        Actor? owner = null;
        var taskId = Guid.Empty;
        WireResponse? forged = null;
        WireResponse? next = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);

            var member = await RegisterAsync(client, database);

            await AddMemberAsync(database, owner.SpaceId, member.AccountId, "Member");
            taskId = await TaskAsync(owner);

            var editor = NewEditor();

            AssertAnswered(await SendChangesAsync(owner, owner.SpaceId, taskId, BatchOf(editor, editor.Insert(0, "owner's"))), refused: 0);

            // The forger is an exact copy of the owner's editor, so its change is well formed and placeable and only the
            // binding can refuse it. Admitted, it would take the identity the owner's next change needs.
            var forger = Port(Strategy.LoadReplica(editor.Id, editor.EncodeState().Span));
            var inMembersSpace = new Actor(member.Session, member.AccountId, owner.SpaceId);

            forged = await SendChangesAsync(inMembersSpace, owner.SpaceId, taskId, BatchOf(forger, forger.Insert(0, "forged ")));
            next = await SendChangesAsync(owner, owner.SpaceId, taskId, BatchOf(editor, editor.Insert(7, " own")));
        });

        Assert.NotNull(owner);
        AssertAnswered(forged, refused: 1);
        AssertAnswered(next, refused: 0);

        var rows = await RowsAsync(database, owner.SpaceId, taskId);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(owner.AccountId, row.AuthorAccountId));
        Assert.Equal("owner's own", await DescriptionAsync(database, owner.SpaceId, taskId));
    }

    /// <summary>
    /// A Viewer's plain read answers <c>200</c> with the text alone, no state and no version; the state route refuses the
    /// Viewer <c>403 insufficient-role</c>, recorded, before any handler; a Member reads the state route <c>200</c> with
    /// <c>{ state, version }</c> an editor loads.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC8 - the plain read still carries state and version, and the state route does not exist")]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "AR-20")]
    [Trait("Requirement", "AD-20")]
    public async Task A_Viewer_reads_the_text_alone_and_only_an_editing_Role_reads_the_state()
    {
        var database = Available();
        Actor? owner = null;
        Actor? viewer = null;
        WireResponse? plain = null;
        WireResponse? refused = null;
        WireResponse? state = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            viewer = await RegisterAsync(client, database);

            var member = await RegisterAsync(client, database);

            await AddMemberAsync(database, owner.SpaceId, viewer.AccountId, "Viewer");
            await AddMemberAsync(database, owner.SpaceId, member.AccountId, "Member");

            var taskId = await TaskAsync(owner);
            var editor = NewEditor();
            var typed = editor.Insert(0, "kept and deleted");

            AssertAnswered(await SendChangesAsync(owner, owner.SpaceId, taskId, BatchOf(editor, typed, editor.Delete(4, 12))), refused: 0);

            plain = await ReadAsync(viewer, owner.SpaceId, taskId);
            refused = await viewer.Session.GetAsync(StateOf(owner.SpaceId, taskId));
            state = await member.Session.GetAsync(StateOf(owner.SpaceId, taskId));
        });

        Assert.NotNull(owner);
        Assert.NotNull(viewer);
        Assert.True(plain?.StatusCode == HttpStatusCode.OK, $"{plain?.StatusCode} {plain?.Body}");
        Assert.Equal(TextOnlyMembers, TaskDescriptionWire.MembersOf(plain!.Body));
        Assert.Equal("kept", TaskDescriptionWire.TextIn(plain.Body));

        Assert.True(refused?.StatusCode == HttpStatusCode.Forbidden, $"{refused?.StatusCode} {refused?.Body}");
        Assert.Equal(ProblemTypes.InsufficientRole, Problem(refused!)?.Type);
        Assert.Equal(TaskDescriptionWire.EditCapabilityCode, Problem(refused!)?.Capability);
        Assert.Equal([InsufficientRoleKind], await RefusalKindsAsync(database, viewer.AccountId, owner.SpaceId));

        Assert.True(state?.StatusCode == HttpStatusCode.OK, $"{state?.StatusCode} {state?.Body}");
        Assert.Equal(StateMembers, TaskDescriptionWire.MembersOf(state!.Body));

        var loaded = Strategy.LoadReplica(new ReplicaId(Guid.NewGuid()), TaskDescriptionWire.StateIn(state.Body));

        Assert.Equal(ChangeAdmission.Admitted, loaded.Admission);
        Assert.Equal("kept", loaded.Value!.Text);
    }

    /// <summary>
    /// The origin binding is a Space-scoped table carrying its Space directly: <c>SpaceId</c>, <c>TaskId</c>, <c>Origin</c>
    /// and <c>AccountId</c>, none nullable, keyed <c>(SpaceId, TaskId, Origin)</c>, under the Space policy with a FILTER
    /// predicate and BLOCK predicates after insert and after update.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC5 - the TaskDescriptionOrigin table and its migration do not exist yet")]
    [Trait("Requirement", "AD-2")]
    [Trait("Requirement", "AR-5")]
    [Trait("Requirement", "AR-8")]
    [Trait("Requirement", "AD-11")]
    public async Task The_origin_binding_is_a_Space_scoped_table_keyed_by_Task_and_origin_under_the_Space_policy()
    {
        var database = Available();

        var columns = await CatalogueAsync(
            database,
            """
            SELECT CONCAT(c.name, N':', t.name, N':', c.is_nullable)
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(N'dbo.[TaskDescriptionOrigin]')
            ORDER BY c.name
            """);

        Assert.Subset(
            columns.ToHashSet(StringComparer.Ordinal),
            new HashSet<string>(["AccountId:uniqueidentifier:0", "Origin:uniqueidentifier:0", "SpaceId:uniqueidentifier:0", "TaskId:uniqueidentifier:0"], StringComparer.Ordinal));

        Assert.Equal(
            ["SpaceId,TaskId,Origin"],
            await CatalogueAsync(
                database,
                """
                SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal)
                FROM sys.indexes i
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'dbo.[TaskDescriptionOrigin]') AND i.is_primary_key = 1
                GROUP BY i.index_id
                """));

        Assert.Equal(
            ["BLOCK:AFTER INSERT", "BLOCK:AFTER UPDATE", "FILTER:"],
            await CatalogueAsync(
                database,
                """
                SELECT CONCAT(sp.predicate_type_desc, N':', sp.operation_desc)
                FROM sys.security_predicates sp
                JOIN sys.security_policies p ON p.object_id = sp.object_id
                WHERE p.name = N'SpaceIsolationPolicy' AND sp.target_object_id = OBJECT_ID(N'dbo.[TaskDescriptionOrigin]')
                ORDER BY 1
                """));
    }

    /// <summary>
    /// The state route's path, until the contract declares <c>TaskRoutes.DescriptionStateOf</c>.
    /// </summary>
    private static string StateOf(Guid spaceId, Guid taskId) => TaskRoutes.DescriptionOf(spaceId, taskId) + "/state";

    private static T Port<T>(Decoded<T> decoded)
        where T : class
    {
        Assert.Equal(ChangeAdmission.Admitted, decoded.Admission);

        return Assert.IsType<T>(decoded.Value, exactMatch: false);
    }
}
