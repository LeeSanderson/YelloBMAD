using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace Yello.Tests.Shared;

/// <summary>
/// The raw SQL the wire suites need, for what no endpoint does yet: reading the refusal record and the
/// Token rows, adding a second owned Space, and the revocation events (Membership removal, Space and
/// Account deletion, a Role change).
/// </summary>
/// <remarks>
/// <para>
/// <b>Raw SQL only where no endpoint exists</b> (story 1.9 Task 3). Seeding is through the product -
/// <see cref="ProductActor"/> registers, signs in and issues a Token over HTTP. The events here arrive
/// as endpoints - Space deletion and Membership removal have theirs, Account deletion's does not yet; the schema and the
/// very next request's answer are what these statements let a case prove. They mirror
/// <c>ActiveSpaceEndpointTests.Tokens.cs</c>'s helpers, under the same session keys.
/// </para>
/// <para>
/// <b>One helper for both suites</b>, not one per suite: the statements are the same, and two copies of
/// a session-key dance is one more place for them to drift apart.
/// </para>
/// <para>
/// <c>Account</c>, <c>Space</c>, <c>AccessRefusal</c> and <c>ApiToken</c> carry no row-level security
/// policy; <c>Membership</c> does, so a statement on it runs under the Space's key (or, for an Account's
/// Memberships across Spaces, the <c>AccountId</c> key story 1.7 added).
/// </para>
/// </remarks>
/// <param name="connectionString">The class's own database.</param>
public sealed class WireDatabase(string connectionString)
{
    /// <summary>
    /// The class's own database's connection string.
    /// </summary>
    public string ConnectionString => connectionString;

    /// <summary>
    /// The Account registered with <paramref name="emailAddress"/>, exactly as it was submitted.
    /// </summary>
    /// <param name="emailAddress">The address.</param>
    /// <returns>Its id.</returns>
    public async Task<Guid> AccountIdOfAsync(string emailAddress)
    {
        var id = await ScalarAsync(
            "SELECT Id FROM dbo.[Account] WHERE EmailAddress = @address",
            ("@address", emailAddress)).ConfigureAwait(false);

        return id is Guid guid ? guid : throw new InvalidOperationException($"No Account is registered as {emailAddress}.");
    }

    /// <summary>
    /// The kind of every refusal recorded for (<paramref name="accountId"/>, <paramref name="targetSpaceId"/>),
    /// oldest first.
    /// </summary>
    /// <param name="accountId">The acting Account.</param>
    /// <param name="targetSpaceId">The Space in the route.</param>
    /// <returns>The kinds, as stored (<c>CrossSpace</c>, <c>InsufficientRole</c>).</returns>
    public async Task<IReadOnlyList<string>> RefusalKindsAsync(Guid accountId, Guid targetSpaceId)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText =
            "SELECT Kind FROM dbo.[AccessRefusal] WHERE AccountId = @account AND TargetSpaceId = @space ORDER BY OccurredAt, Id";
        command.Parameters.Add(new SqlParameter("@account", accountId));
        command.Parameters.Add(new SqlParameter("@space", targetSpaceId));

        var kinds = new List<string>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            kinds.Add(reader.GetString(0));
        }

        return kinds;
    }

    /// <summary>
    /// The kind and capability of every refusal recorded for (<paramref name="accountId"/>, <paramref name="targetSpaceId"/>),
    /// oldest first, so two surfaces' refusals can be compared on both.
    /// </summary>
    /// <param name="accountId">The acting Account.</param>
    /// <param name="targetSpaceId">The Space in the route.</param>
    /// <returns>Each refusal's kind and capability, as stored.</returns>
    public async Task<IReadOnlyList<(string Kind, string Capability)>> RefusalsAsync(Guid accountId, Guid targetSpaceId)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText =
            "SELECT Kind, Capability FROM dbo.[AccessRefusal] WHERE AccountId = @account AND TargetSpaceId = @space ORDER BY OccurredAt, Id";
        command.Parameters.Add(new SqlParameter("@account", accountId));
        command.Parameters.Add(new SqlParameter("@space", targetSpaceId));

        var refusals = new List<(string Kind, string Capability)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            refusals.Add((reader.GetString(0), reader.GetString(1)));
        }

        return refusals;
    }

    /// <summary>
    /// The number of refusals recorded for <paramref name="accountId"/>, against any Space.
    /// </summary>
    /// <param name="accountId">The acting Account.</param>
    /// <returns>The count.</returns>
    public async Task<int> RefusalCountAsync(Guid accountId) =>
        Convert.ToInt32(
            await ScalarAsync("SELECT COUNT(*) FROM dbo.[AccessRefusal] WHERE AccountId = @account", ("@account", accountId)).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The number of Tokens <paramref name="accountId"/> holds bound to <paramref name="boundSpaceId"/>.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <param name="boundSpaceId">The Space.</param>
    /// <returns>The count.</returns>
    public async Task<int> TokenCountAsync(Guid accountId, Guid boundSpaceId) =>
        Convert.ToInt32(
            await ScalarAsync(
                "SELECT COUNT(*) FROM dbo.[ApiToken] WHERE AccountId = @account AND BoundSpaceId = @space",
                ("@account", accountId),
                ("@space", boundSpaceId)).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Every Project in <paramref name="spaceId"/>, as (id, name), read under that Space's own key - the
    /// database's view, independent of the Host's query filter. Added by the story 2.1 ATDD run; the
    /// columns are the ones story 2.1 Task 3 names (<c>dbo.Project.Id</c>, <c>SpaceId</c>, <c>Name</c>).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Projects.</returns>
    public async Task<IReadOnlyList<(Guid Id, string Name)>> ProjectsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, Name FROM dbo.[Project] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var projects = new List<(Guid Id, string Name)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            projects.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return projects;
    }

    /// <summary>
    /// The ids of every Status in <paramref name="spaceId"/>, read under that Space's own key - the database's view,
    /// independent of the Host's query filter. Added by story 3.4's review, so a Statuses read is compared with its own
    /// Space's rows and not only with the other Space's.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Status ids.</returns>
    public async Task<IReadOnlyList<Guid>> StatusIdsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id FROM dbo.[StatusDefinition] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var statuses = new List<Guid>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            statuses.Add(reader.GetGuid(0));
        }

        return statuses;
    }

    /// <summary>
    /// The name of every Status definition in <paramref name="spaceId"/>, Space defaults and Project-owned alike, read under
    /// that Space's own key - the database's view, independent of the Host's query filter.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The names.</returns>
    public async Task<IReadOnlyList<string>> StatusNamesInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Name FROM dbo.[StatusDefinition] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var names = new List<string>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    /// <summary>
    /// How many Status delta operations every Project of <paramref name="spaceId"/> holds together, read under that Space's
    /// own key.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The count.</returns>
    public async Task<int> DeltaOperationCountInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM dbo.[StatusDeltaOperation] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        return Convert.ToInt32(await command.ExecuteScalarAsync().ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// How many description change rows one Task's log holds, read under its Space's own key. A deleted Space's Task holds
    /// none: its log cascaded with it.
    /// </summary>
    /// <param name="spaceId">The Task's Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The count.</returns>
    public async Task<int> DescriptionChangeCountAsync(Guid spaceId, Guid taskId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM dbo.[TaskDescriptionChange] WHERE SpaceId = @space AND TaskId = @task AND Kind = N'Change'";
        command.Parameters.Add(new SqlParameter("@space", spaceId));
        command.Parameters.Add(new SqlParameter("@task", taskId));

        return Convert.ToInt32(await command.ExecuteScalarAsync().ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every Task in <paramref name="spaceId"/>, as (id, Project, title), read under that Space's own key -
    /// the database's view, independent of the Host's query filter. Added by the story 2.2 ATDD run; the
    /// columns are the ones story 2.2 Task 2 names (<c>dbo.[Task].Id</c>, <c>SpaceId</c>, <c>ProjectId</c>,
    /// <c>Title</c>). The table does not exist until 2.2's migration, so only pending rows call this.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Tasks.</returns>
    public async Task<IReadOnlyList<(Guid Id, Guid ProjectId, string Title)>> TasksInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, ProjectId, Title FROM dbo.[Task] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var tasks = new List<(Guid Id, Guid ProjectId, string Title)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            tasks.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2)));
        }

        return tasks;
    }

    /// <summary>
    /// Every Task in <paramref name="spaceId"/>, as (id, Status, position key), read under that Space's own key - so a
    /// refused move can be proved to have changed neither the Task's column nor its key. Added by the story 2.6 ATDD run;
    /// the columns are 2.2's (<c>dbo.[Task].StatusId</c>, <c>PositionKey</c>).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Tasks' placements, ordered by id.</returns>
    public async Task<IReadOnlyList<(Guid Id, Guid StatusId, string PositionKey)>> TaskPlacementsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, StatusId, PositionKey FROM dbo.[Task] WHERE SpaceId = @space ORDER BY Id";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var tasks = new List<(Guid Id, Guid StatusId, string PositionKey)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            tasks.Add((reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2)));
        }

        return tasks;
    }

    /// <summary>
    /// <paramref name="count"/> Tasks in one Project and one Status, written by one set-based statement under the Space's own
    /// key - a Board at the NFR-8 scale without 5,000 requests. Added by the story 2.9 ATDD run for the real-Host browser
    /// case; the Slices suite's <c>TaskWire.SeedTasksAsync</c> is the same statement.
    /// </summary>
    /// <remarks>
    /// <b>Seed constraints checked</b> against the live schema (<c>20261025115412_TaskTable</c>, <c>20261025143020_TaskDueDate</c>,
    /// <c>20261025175001_LabelTables</c>): every non-nullable column of <c>dbo.[Task]</c> is supplied (<c>Id</c> is
    /// <c>ValueGeneratedNever</c>; <c>DueDate</c> is nullable); the composite FK <c>(SpaceId, ProjectId)</c> holds because
    /// the caller passes a Project the product created in that Space; the composite FK <c>(SpaceId, StatusId)</c> because
    /// the caller passes one of that Space's own Statuses; <c>BLOCK AFTER INSERT</c> because the statement runs under the
    /// Space's session key; the unique <c>IX_Task_SpaceId_ProjectId_StatusId_PositionKey</c> because each key is a distinct
    /// zero-padded number (<c>0</c> then five digits, so 99,999 at most and digit-only keys order numerically under BIN2).
    /// Titles are <c>Seeded 1</c> to <c>Seeded {count}</c>, in key order.
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="projectId">A Project the product created in it.</param>
    /// <param name="statusId">One of that Space's Statuses.</param>
    /// <param name="count">How many, at most 99,999.</param>
    /// <returns>A task.</returns>
    public async Task SeedTasksAsync(Guid spaceId, Guid projectId, Guid statusId, int count)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var inserted = await ExecuteAsync(
            connection,
            transaction: null,
            """
            WITH Numbers AS (
                SELECT TOP (@count) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS N
                FROM sys.all_objects a CROSS JOIN sys.all_objects b)
            INSERT dbo.[Task] (Id, SpaceId, ProjectId, StatusId, Title, PositionKey, CreatedAt)
            SELECT NEWID(), @space, @project, @status, CONCAT(N'Seeded ', N), CONCAT('0', RIGHT(CONCAT('00000', N), 5)), SYSDATETIMEOFFSET()
            FROM Numbers
            """,
            ("@count", count),
            ("@space", spaceId),
            ("@project", projectId),
            ("@status", statusId)).ConfigureAwait(false);

        if (inserted != count)
        {
            throw new InvalidOperationException($"Seeded {inserted} Tasks where {count} were asked for.");
        }
    }

    /// <summary>
    /// Every Label in <paramref name="spaceId"/>, as (id, name), read under that Space's own key - the database's view,
    /// independent of the Host's query filter. Added by the story 2.4 ATDD run; the columns are the ones story 2.4 Task 3
    /// names (<c>dbo.[Label].Id</c>, <c>SpaceId</c>, <c>Name</c>). The table does not exist until 2.4's migration, so only
    /// pending rows call this.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Labels.</returns>
    public async Task<IReadOnlyList<(Guid Id, string Name)>> LabelsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, Name FROM dbo.[Label] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var labels = new List<(Guid Id, string Name)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            labels.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return labels;
    }

    /// <summary>
    /// Every Label application in <paramref name="spaceId"/>, as (Task, Label), read under that Space's own key. Added by
    /// the story 2.4 ATDD run; <c>dbo.[TaskLabel]</c> as story 2.4 Task 3 shapes it. Only pending rows call this.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its applications.</returns>
    public async Task<IReadOnlyList<(Guid TaskId, Guid LabelId)>> ApplicationsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT TaskId, LabelId FROM dbo.[TaskLabel] WHERE SpaceId = @space";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var applications = new List<(Guid TaskId, Guid LabelId)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            applications.Add((reader.GetGuid(0), reader.GetGuid(1)));
        }

        return applications;
    }

    /// <summary>
    /// A second Space owned by <paramref name="accountId"/>: the <c>Space</c> row, then its Owner
    /// <c>Membership</c>, under that Space's key.
    /// </summary>
    /// <remarks>
    /// <b>Not a created Space in one respect, deliberately</b> (story 3.1, open question 10 (b)): it carries no
    /// default Statuses, which <c>POST /api/v1/spaces</c> provisions through <c>NewSpace</c>. This project
    /// references only <c>Yello.Contracts</c>, so it cannot read <c>DefaultStatusSet</c>, and its callers - the
    /// browser suite's real-Host fixture and the isolation world's second Space - read no Status in it. A case
    /// that needs a Space exactly as creation makes one creates it over the wire.
    /// </remarks>
    /// <param name="accountId">The owner.</param>
    /// <param name="name">The Space's name.</param>
    /// <returns>The new Space's id.</returns>
    public async Task<Guid> AddOwnedSpaceAsync(Guid accountId, string name)
    {
        var spaceId = Guid.NewGuid();

        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);

        await ExecuteAsync(
            connection,
            transaction,
            "INSERT dbo.[Space] (Id, Name, CreatedAt) VALUES (@space, @name, SYSDATETIMEOFFSET())",
            ("@space", spaceId),
            ("@name", name)).ConfigureAwait(false);

        await ExecuteAsync(
            connection,
            transaction,
            "INSERT dbo.[Membership] (Id, SpaceId, AccountId, Role, CreatedAt) VALUES (@id, @space, @account, N'Owner', SYSDATETIMEOFFSET())",
            ("@id", Guid.NewGuid()),
            ("@space", spaceId),
            ("@account", accountId)).ConfigureAwait(false);

        await transaction.CommitAsync().ConfigureAwait(false);

        return spaceId;
    }

    /// <summary>
    /// Removes a Membership under its Space's own key, committed or rolled back. The rolled-back form
    /// is the negative anchor: the refusals after a committed removal are the removal, not the attempt.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="accountId">The member.</param>
    /// <param name="commit">Whether to commit.</param>
    /// <returns>A task.</returns>
    public async Task RemoveMembershipAsync(Guid spaceId, Guid accountId, bool commit)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);

        var removed = await ExecuteAsync(
            connection,
            transaction,
            "DELETE FROM dbo.[Membership] WHERE SpaceId = @space AND AccountId = @account",
            ("@space", spaceId),
            ("@account", accountId)).ConfigureAwait(false);

        if (removed != 1)
        {
            throw new InvalidOperationException($"Expected to remove one Membership; removed {removed}.");
        }

        if (commit)
        {
            await transaction.CommitAsync().ConfigureAwait(false);
        }
        else
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Deletes a Space under its own key, so the FILTER predicate shows every Space-scoped row the
    /// cascades must reach (<c>Membership</c>, <c>StatusDefinition</c>, <c>SpacePresence</c>, and
    /// <c>ApiToken</c> through <c>Membership</c>).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>A task.</returns>
    public async Task DeleteSpaceAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var deleted = await ExecuteAsync(connection, null, "DELETE FROM dbo.[Space] WHERE Id = @space", ("@space", spaceId)).ConfigureAwait(false);

        if (deleted != 1)
        {
            throw new InvalidOperationException($"Expected to delete one Space; deleted {deleted}.");
        }
    }

    /// <summary>
    /// Deletes an Account the only way the schema allows - every Membership first (<c>Restrict</c>),
    /// then the Account - in one transaction, under the <c>AccountId</c> key.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <returns>A task.</returns>
    public async Task DeleteAccountAsync(Guid accountId)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await SetKeyAsync(connection, "AccountId", accountId).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync().ConfigureAwait(false);

        await ExecuteAsync(connection, transaction, "DELETE FROM dbo.[Membership] WHERE AccountId = @account", ("@account", accountId)).ConfigureAwait(false);

        var deleted = await ExecuteAsync(connection, transaction, "DELETE FROM dbo.[Account] WHERE Id = @account", ("@account", accountId)).ConfigureAwait(false);

        if (deleted != 1)
        {
            throw new InvalidOperationException($"Expected to delete one Account; deleted {deleted}.");
        }

        await transaction.CommitAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Adds a non-Owner Membership for an Account the product registered to a Space the product created, under that
    /// Space's own key - no endpoint adds a member until Invitations (Epic 4), which <c>TESTING-CONVENTIONS.md</c>
    /// allows. Story 3.4 AC8, written by its ATDD run. Satisfies <c>FK_Membership_Space_SpaceId</c> and
    /// <c>FK_Membership_Account_AccountId</c> (both rows exist), <c>AK_Membership_SpaceId_AccountId</c> (once per
    /// Space - the call throws on a second), <c>UX_Membership_SpaceId_Owner</c> (an Owner is refused here), and the
    /// <c>BLOCK AFTER INSERT</c> predicate (the connection carries the Space's key).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="accountId">The new member.</param>
    /// <param name="roleStableCode">The Role's stable code: <c>admin</c>, <c>member</c> or <c>viewer</c>.</param>
    /// <returns>A task.</returns>
    public Task AddMembershipAsync(Guid spaceId, Guid accountId, string roleStableCode)
    {
        ArgumentException.ThrowIfNullOrEmpty(roleStableCode);

        if (string.Equals(roleStableCode, "owner", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A Space has one Owner; this adds Admins, Members and Viewers only.", nameof(roleStableCode));
        }

        // Stored by name, as ChangeRoleAsync stores it.
        return AddMembershipCoreAsync(spaceId, accountId, char.ToUpperInvariant(roleStableCode[0]) + roleStableCode[1..]);
    }

    private async Task AddMembershipCoreAsync(Guid spaceId, Guid accountId, string stored)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var added = await ExecuteAsync(
            connection,
            null,
            "INSERT dbo.[Membership] (Id, SpaceId, AccountId, Role, CreatedAt) VALUES (@id, @space, @account, @role, SYSDATETIMEOFFSET())",
            ("@id", Guid.NewGuid()),
            ("@space", spaceId),
            ("@account", accountId),
            ("@role", stored)).ConfigureAwait(false);

        if (added != 1)
        {
            throw new InvalidOperationException($"Expected to add one Membership; added {added}.");
        }
    }

    /// <summary>
    /// Changes one Membership's Role under its Space's key.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="accountId">The member.</param>
    /// <param name="roleStableCode">The new Role's stable code, for example <c>viewer</c>.</param>
    /// <returns>A task.</returns>
    public async Task ChangeRoleAsync(Guid spaceId, Guid accountId, string roleStableCode)
    {
        ArgumentException.ThrowIfNullOrEmpty(roleStableCode);

        // Roles are stored by their names (MembershipConfiguration's HasConversion<string>); the stable
        // code is the name in lower case.
        var stored = char.ToUpperInvariant(roleStableCode[0]) + roleStableCode[1..];

        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var changed = await ExecuteAsync(
            connection,
            null,
            "UPDATE dbo.[Membership] SET Role = @role WHERE SpaceId = @space AND AccountId = @account",
            ("@role", stored),
            ("@space", spaceId),
            ("@account", accountId)).ConfigureAwait(false);

        if (changed != 1)
        {
            throw new InvalidOperationException($"Expected to change one Membership; changed {changed}.");
        }
    }

    /// <summary>
    /// The Account's <c>SessionsValidAfter</c> stamp, or <c>null</c>.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <returns>The stamp.</returns>
    public async Task<DateTimeOffset?> SessionsValidAfterAsync(Guid accountId) =>
        await ScalarAsync("SELECT SessionsValidAfter FROM dbo.[Account] WHERE Id = @account", ("@account", accountId)).ConfigureAwait(false)
            is DateTimeOffset stamped
            ? stamped
            : null;

    /// <summary>
    /// The physical sessions open on this database whose program name is <paramref name="programName"/>.
    /// </summary>
    /// <param name="programName">The client's <c>Application Name</c>.</param>
    /// <returns>The count.</returns>
    public async Task<int> SessionCountAsync(string programName) =>
        Convert.ToInt32(
            await ScalarAsync(
                "SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = DB_ID() AND program_name = @program",
                ("@program", programName)).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A pending Invitation written directly, for the one state no endpoint reaches: an Invitation whose
    /// <c>ExpiresAt</c> is already past (story 4.1 AC8 and AC13; R12, the seeding-the-past method). Written by the story
    /// 4.1 ATDD run; the columns are the ones story 4.1 Task 2 names. The table does not exist until 4.1's migration, so
    /// only skipped scaffolds call this.
    /// </summary>
    /// <remarks>
    /// Satisfies the schema story 4.1 Task 4 declares: <c>FK_Invitation_Space_SpaceId</c> (the caller passes a Space that
    /// exists), the <c>IssuedByAccountId</c> foreign key to <c>Account</c> (the caller passes a registered Account), the
    /// unique <c>TokenHash</c> index (32 random bytes per row), the <c>BLOCK AFTER INSERT</c> predicate (the connection
    /// carries the Space's key), and <c>Id</c> supplied (no key is generated by the database). <c>ExpiresAt</c> is named
    /// explicitly, overriding the column default.
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="issuedByAccountId">The issuing Account.</param>
    /// <param name="issuerName">The issuer's display name, as captured at issue.</param>
    /// <param name="emailAddress">The address, verbatim.</param>
    /// <param name="normalizedEmailAddress">The address through <c>EmailAddressNormalisation.Normalise</c>.</param>
    /// <param name="roleName">The Role as stored: <c>Admin</c>, <c>Member</c> or <c>Viewer</c>.</param>
    /// <param name="expiresAt">The expiry to store.</param>
    /// <returns>The Invitation's id.</returns>
    public async Task<Guid> AddInvitationAsync(
        Guid spaceId,
        Guid issuedByAccountId,
        string issuerName,
        string emailAddress,
        string normalizedEmailAddress,
        string roleName,
        DateTimeOffset expiresAt)
    {
        var id = Guid.NewGuid();

        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var added = await ExecuteAsync(
            connection,
            null,
            """
            INSERT dbo.[Invitation] (Id, SpaceId, EmailAddress, NormalizedEmailAddress, Role, State, ExpiresAt, TokenHash, IssuedByAccountId, IssuerName, CreatedAt)
            VALUES (@id, @space, @address, @normalized, @role, N'Pending', @expires, @hash, @issuer, @issuerName, SYSDATETIMEOFFSET())
            """,
            ("@id", id),
            ("@space", spaceId),
            ("@address", emailAddress),
            ("@normalized", normalizedEmailAddress),
            ("@role", roleName),
            ("@expires", expiresAt),
            ("@hash", System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            ("@issuer", issuedByAccountId),
            ("@issuerName", issuerName)).ConfigureAwait(false);

        if (added != 1)
        {
            throw new InvalidOperationException($"Expected to add one Invitation; added {added}.");
        }

        return id;
    }

    /// <summary>
    /// Sets one Invitation's stored state directly, under its Space's own key - for the terminal rows no endpoint reaches
    /// yet (story 4.2 AC4, AC5, AC6: <c>Accepted</c> until story 4.3 builds acceptance, and a <c>Revoked</c> seed). Seed the
    /// row with <see cref="AddInvitationAsync"/> first. Written by the story 4.2 ATDD run.
    /// </summary>
    /// <remarks>
    /// <c>State</c> is <c>nvarchar(16)</c> with no check constraint (migration <c>20261101140742_Invitations</c>) and is
    /// stored as the <c>InvitationState</c> member's name, so only <c>Pending</c>, <c>Accepted</c> or <c>Revoked</c> is
    /// accepted here ("expired" is derived, never stored: AD-27). The update keeps <c>SpaceId</c>, so the
    /// <c>BLOCK AFTER UPDATE</c> predicate admits it.
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="invitationId">The Invitation.</param>
    /// <param name="state">The stored state: <c>Pending</c>, <c>Accepted</c> or <c>Revoked</c>.</param>
    /// <returns>A task.</returns>
    public Task SetInvitationStateAsync(Guid spaceId, Guid invitationId, string state) =>
        state is "Pending" or "Accepted" or "Revoked"
            ? SetInvitationStateCoreAsync(spaceId, invitationId, state)
            : throw new ArgumentException("An Invitation is stored Pending, Accepted or Revoked; expired is derived (AD-27).", nameof(state));

    private async Task SetInvitationStateCoreAsync(Guid spaceId, Guid invitationId, string state)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var changed = await ExecuteAsync(
            connection,
            null,
            "UPDATE dbo.[Invitation] SET State = @state WHERE Id = @id",
            ("@state", state),
            ("@id", invitationId)).ConfigureAwait(false);

        if (changed != 1)
        {
            throw new InvalidOperationException($"Expected to change one Invitation; changed {changed}.");
        }
    }

    /// <summary>
    /// Moves one Invitation's <c>ExpiresAt</c>, under its Space's own key - story 4.3's expired arm (AC6; R12, the
    /// seeding-the-past method), applied to an Invitation issued through the product so its token is real and its token
    /// index row (Lee's Q1 (a)) exists. Written by the story 4.3 ATDD run.
    /// </summary>
    /// <remarks>
    /// <c>ExpiresAt</c> is <c>datetimeoffset</c>, not null, with a default and no check constraint (migration
    /// <c>20261101140742_Invitations</c>). The update keeps <c>SpaceId</c>, so the <c>BLOCK AFTER UPDATE</c> predicate
    /// admits it; <c>State</c> is untouched - an expired Invitation is stored <c>Pending</c> (AD-27).
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="invitationId">The Invitation.</param>
    /// <param name="expiresAt">The expiry to store.</param>
    /// <returns>A task.</returns>
    public async Task SetInvitationExpiresAtAsync(Guid spaceId, Guid invitationId, DateTimeOffset expiresAt)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var changed = await ExecuteAsync(
            connection,
            null,
            "UPDATE dbo.[Invitation] SET ExpiresAt = @expires WHERE Id = @id",
            ("@expires", expiresAt),
            ("@id", invitationId)).ConfigureAwait(false);

        if (changed != 1)
        {
            throw new InvalidOperationException($"Expected to change one Invitation; changed {changed}.");
        }
    }

    /// <summary>
    /// Moves an Ownership Offer's <c>ExpiresAt</c>, under its Space's own key, so a case reaches expiry by seeding the past on
    /// a row the product made. The offer's actionable predicate reads <c>SYSDATETIMEOFFSET()</c> inside the statement, so no
    /// fake clock can make a row expire.
    /// </summary>
    /// <remarks>
    /// The update keeps <c>SpaceId</c>, so the <c>BLOCK AFTER UPDATE</c> predicate admits it; <c>State</c> is untouched - an
    /// expired offer is stored <c>Pending</c>. A test helper, outside the production assemblies the offer's state-writer gate
    /// scans, and it writes no state.
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="offerId">The offer.</param>
    /// <param name="expiresAt">The expiry to store.</param>
    /// <returns>A task.</returns>
    public async Task SetOwnershipOfferExpiresAtAsync(Guid spaceId, Guid offerId, DateTimeOffset expiresAt)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var changed = await ExecuteAsync(
            connection,
            null,
            "UPDATE dbo.[OwnershipOffer] SET ExpiresAt = @expires WHERE Id = @id",
            ("@expires", expiresAt),
            ("@id", offerId)).ConfigureAwait(false);

        if (changed != 1)
        {
            throw new InvalidOperationException($"Expected to change one Ownership Offer; changed {changed}.");
        }
    }

    /// <summary>
    /// Every Membership an Account holds, in any Space, read under the <c>AccountId</c> key (story 1.7's predicate shows
    /// exactly that Account's Memberships across Spaces) with an explicit <c>WHERE AccountId</c>. Story 4.3 (ATDD run):
    /// AC3 and AC8's "exactly these Memberships, nothing else".
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <returns>Each Membership's Space and stored Role.</returns>
    public async Task<IReadOnlyList<(Guid SpaceId, string Role)>> MembershipsOfAccountAsync(Guid accountId)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);

        await SetKeyAsync(connection, "AccountId", accountId).ConfigureAwait(false);

        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT SpaceId, Role FROM dbo.[Membership] WHERE AccountId = @account";
        command.Parameters.Add(new SqlParameter("@account", accountId));

        var rows = new List<(Guid, string)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return rows;
    }

    /// <summary>
    /// Every Membership in <paramref name="spaceId"/>, read under that Space's own key (the <c>Membership</c> FILTER
    /// predicate), in join order - the database's view, independent of the Host's query filter. Story 4.4 (ATDD run): the
    /// Membership ids the Role change names, and the stored Role a refused change must leave as it was.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Memberships, ordered by <c>(CreatedAt, Id)</c>.</returns>
    public async Task<IReadOnlyList<MembershipRow>> MembershipRowsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, AccountId, Role, CreatedAt FROM dbo.[Membership] WHERE SpaceId = @space ORDER BY CreatedAt, Id";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var rows = new List<MembershipRow>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add(new MembershipRow(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), await reader.GetFieldValueAsync<DateTimeOffset>(3).ConfigureAwait(false)));
        }

        return rows;
    }

    /// <summary>
    /// The one Membership <paramref name="accountId"/> holds in <paramref name="spaceId"/>. Story 4.4 (ATDD run).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="accountId">The member.</param>
    /// <returns>The row.</returns>
    public async Task<MembershipRow> MembershipOfAsync(Guid spaceId, Guid accountId)
    {
        var rows = (await MembershipRowsInAsync(spaceId).ConfigureAwait(false)).Where(row => row.AccountId == accountId).ToList();

        return rows.Count == 1
            ? rows[0]
            : throw new InvalidOperationException($"Expected one Membership for {accountId} in {spaceId}; found {rows.Count}.");
    }

    /// <summary>
    /// The S-2 invariant (<c>test-design-qa.md:319</c>; AR-12, AD-5), story 4.4 (ATDD run): for each of
    /// <paramref name="spaceIds"/> that still exists, the number of Owner Memberships it holds, read under that Space's own
    /// key, reported only when it is not exactly one. <c>Space</c> carries no policy, so its existence is read without a
    /// key. Scoped to the case's Spaces rather than the whole database: the class's database is shared by every partial of
    /// <c>ActiveSpaceEndpointTests</c>, and earlier stories' cases deliberately leave Spaces with no Owner
    /// (<c>ChangeRoleAsync</c> on a Personal Space's Owner; the 1.9 and 3.4 rows). Recorded as a deviation in the 4.4 ATDD
    /// checklist.
    /// </summary>
    /// <param name="spaceIds">The Spaces the case touched.</param>
    /// <returns>"space: n Owners" for each Space that breaks the invariant; empty when it holds.</returns>
    public Task<IReadOnlyList<string>> SpacesNotHoldingExactlyOneOwnerAsync(IEnumerable<Guid> spaceIds)
    {
        ArgumentNullException.ThrowIfNull(spaceIds);

        return SpacesNotHoldingExactlyOneOwnerCoreAsync(spaceIds);
    }

    /// <summary>
    /// The Status half of the one-Owner-one-Status invariant as one statement: the Tasks of the Space read under its
    /// key whose Status is outside their own Project's effective set. That set is the Space's defaults the Project's delta
    /// does not remove, plus the definitions that Project owns, so a Task is outside it when its Status is another Project's
    /// definition, no definition of the Space at all, or a default its own Project removed. Without the last clause a
    /// removal that strands its Tasks would still count zero.
    /// </summary>
    public static string TasksOutsideTheirProjectsSetSql =>
        """
        SELECT COUNT(*) FROM dbo.[Task] t
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.[StatusDefinition] s
            WHERE s.SpaceId = t.SpaceId AND s.Id = t.StatusId AND (s.OwnerProjectId IS NULL OR s.OwnerProjectId = t.ProjectId))
        OR EXISTS (
            SELECT 1 FROM dbo.[StatusDeltaOperation] o
            WHERE o.SpaceId = t.SpaceId AND o.ProjectId = t.ProjectId AND o.StatusId = t.StatusId AND o.Kind = 'Remove')
        """;

    /// <summary>
    /// The Status half of that invariant for one Space: how many of its Tasks hold a Status outside their own Project's effective set,
    /// read under that Space's own key (<see cref="TasksOutsideTheirProjectsSetSql"/>).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The count; zero when the invariant holds.</returns>
    public async Task<int> TasksOutsideTheirProjectsSetAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

#pragma warning disable CA2100 // Review SQL queries - a fixed statement; no input reaches it.
        command.CommandText = TasksOutsideTheirProjectsSetSql;
#pragma warning restore CA2100

        return Convert.ToInt32(await command.ExecuteScalarAsync().ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every Space id in the database. <c>Space</c> carries no policy, so it is read without a key.
    /// </summary>
    /// <returns>The ids.</returns>
    public async Task<IReadOnlyList<Guid>> AllSpaceIdsAsync()
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id FROM dbo.[Space]";

        var ids = new List<Guid>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }

    private async Task<IReadOnlyList<string>> SpacesNotHoldingExactlyOneOwnerCoreAsync(IEnumerable<Guid> spaceIds)
    {
        var broken = new List<string>();

        foreach (var spaceId in spaceIds.Distinct())
        {
            var exists = Convert.ToInt32(
                await ScalarAsync("SELECT COUNT(*) FROM dbo.[Space] WHERE Id = @space", ("@space", spaceId)).ConfigureAwait(false),
                System.Globalization.CultureInfo.InvariantCulture);

            if (exists == 0)
            {
                continue;
            }

            var owners = (await MembershipRowsInAsync(spaceId).ConfigureAwait(false)).Count(row => row.Role == "Owner");

            if (owners != 1)
            {
                broken.Add($"{spaceId:D}: {owners} Owners");
            }
        }

        return broken;
    }

    /// <summary>
    /// Sets an Account's display name directly. <c>Account</c> carries no policy. No product route renames an Account (story
    /// 4.4 "not in this story"); story 4.4 (ATDD run) uses this only to show the Membership list reads the name live (Lee's
    /// Q5 (a)). <c>DisplayName</c> is <c>nvarchar(128)</c>, not null: the caller passes a short, non-empty name.
    /// </summary>
    /// <param name="accountId">The Account.</param>
    /// <param name="displayName">The new name.</param>
    /// <returns>A task.</returns>
    public Task SetDisplayNameAsync(Guid accountId, string displayName)
    {
        ArgumentException.ThrowIfNullOrEmpty(displayName);

        return SetDisplayNameCoreAsync(accountId, displayName);
    }

    private async Task SetDisplayNameCoreAsync(Guid accountId, string displayName)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);

        var changed = await ExecuteAsync(
            connection,
            null,
            "UPDATE dbo.[Account] SET DisplayName = @name WHERE Id = @account",
            ("@name", displayName),
            ("@account", accountId)).ConfigureAwait(false);

        if (changed != 1)
        {
            throw new InvalidOperationException($"Expected to rename one Account; renamed {changed}.");
        }
    }

    /// <summary>
    /// How many Accounts are registered with exactly <paramref name="emailAddress"/>. <c>Account</c> carries no policy.
    /// Story 4.3 (ATDD run): AC8's "no second Account".
    /// </summary>
    /// <param name="emailAddress">The address, as submitted.</param>
    /// <returns>The count.</returns>
    public async Task<int> AccountCountAsync(string emailAddress) =>
        Convert.ToInt32(
            await ScalarAsync("SELECT COUNT(*) FROM dbo.[Account] WHERE EmailAddress = @address", ("@address", emailAddress)).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Every Invitation in <paramref name="spaceId"/>, read under that Space's own key - the database's view, independent
    /// of the Host's query filter. Story 4.1 (ATDD run); only skipped scaffolds call this.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its Invitations.</returns>
    public async Task<IReadOnlyList<InvitationRow>> InvitationsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT Id, SpaceId, EmailAddress, NormalizedEmailAddress, Role, State, ExpiresAt, TokenHash, IssuedByAccountId, IssuerName, CreatedAt
            FROM dbo.[Invitation] WHERE SpaceId = @space
            """;
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var rows = new List<InvitationRow>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add(new InvitationRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                await reader.GetFieldValueAsync<DateTimeOffset>(6).ConfigureAwait(false),
                await reader.GetFieldValueAsync<byte[]>(7).ConfigureAwait(false),
                await reader.IsDBNullAsync(8).ConfigureAwait(false) ? null : reader.GetGuid(8),
                reader.GetString(9),
                await reader.GetFieldValueAsync<DateTimeOffset>(10).ConfigureAwait(false)));
        }

        return rows;
    }

    /// <summary>
    /// Every row in the outbox. <c>OutboxMessage</c> carries no policy and no Space column (Lee's Q6), so this needs no
    /// session key. Story 4.1 (ATDD run); only skipped scaffolds call this.
    /// </summary>
    /// <returns>The rows.</returns>
    public async Task<IReadOnlyList<OutboxRow>> OutboxRowsAsync()
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, Kind, Recipient, Subject, Body, EnqueuedAt, ClaimedAt, Attempts FROM dbo.[OutboxMessage]";

        var rows = new List<OutboxRow>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add(new OutboxRow(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                await reader.GetFieldValueAsync<DateTimeOffset>(5).ConfigureAwait(false),
                await reader.IsDBNullAsync(6).ConfigureAwait(false) ? null : await reader.GetFieldValueAsync<DateTimeOffset>(6).ConfigureAwait(false),
                reader.GetInt32(7)));
        }

        return rows;
    }

    /// <summary>
    /// An outbox row never claimed, as a crash between commit and dispatch leaves it. Story 4.1 (ATDD run).
    /// </summary>
    /// <param name="recipient">The recipient address.</param>
    /// <param name="subject">The rendered subject.</param>
    /// <param name="body">The rendered body.</param>
    /// <returns>The row's id.</returns>
    public Task<Guid> AddOutboxRowAsync(string recipient, string subject, string body) =>
        AddOutboxRowAsync(recipient, subject, body, claimedMinutesAgo: null);

    /// <summary>
    /// An outbox row written directly, as a crash between commit and dispatch would leave it (story 4.1 AC6: the
    /// recovery sweep's subject), optionally already claimed <paramref name="claimedMinutesAgo"/> minutes ago by the
    /// database clock. Story 4.1 Q6 (Lee) shapes the table; only skipped scaffolds call this.
    /// </summary>
    /// <param name="recipient">The recipient address.</param>
    /// <param name="subject">The rendered subject.</param>
    /// <param name="body">The rendered body.</param>
    /// <param name="claimedMinutesAgo">When it was claimed, or <c>null</c> for never.</param>
    /// <returns>The row's id.</returns>
    public Task<Guid> AddOutboxRowAsync(string recipient, string subject, string body, int? claimedMinutesAgo) =>
        AddOutboxRowAsync(recipient, subject, body, claimedMinutesAgo, attempts: claimedMinutesAgo is null ? 0 : 1);

    /// <summary>
    /// As <see cref="AddOutboxRowAsync(string, string, string, int?)"/>, with the number of claims it has already had (story
    /// 4.1 code review: the attempt cap).
    /// </summary>
    /// <param name="recipient">The recipient address.</param>
    /// <param name="subject">The rendered subject.</param>
    /// <param name="body">The rendered body.</param>
    /// <param name="claimedMinutesAgo">When it was claimed, or <c>null</c> for never.</param>
    /// <param name="attempts">How many claims it has had.</param>
    /// <returns>The row's id.</returns>
    public async Task<Guid> AddOutboxRowAsync(string recipient, string subject, string body, int? claimedMinutesAgo, int attempts)
    {
        var id = Guid.NewGuid();

        await using var connection = await OpenAsync().ConfigureAwait(false);

        var added = await ExecuteAsync(
            connection,
            null,
            """
            INSERT dbo.[OutboxMessage] (Id, Kind, Recipient, Subject, Body, EnqueuedAt, ClaimedAt, Attempts)
            VALUES (@id, N'invitation-issued', @recipient, @subject, @body, SYSDATETIMEOFFSET(),
                    CASE WHEN @claimed < 0 THEN NULL ELSE DATEADD(minute, -@claimed, SYSDATETIMEOFFSET()) END,
                    @attempts)
            """,
            ("@id", id),
            ("@recipient", recipient),
            ("@subject", subject),
            ("@body", body),
            ("@claimed", claimedMinutesAgo ?? -1),
            ("@attempts", attempts)).ConfigureAwait(false);

        if (added != 1)
        {
            throw new InvalidOperationException($"Expected to add one outbox row; added {added}.");
        }

        return id;
    }

    /// <summary>
    /// The database clock, <c>SYSDATETIMEOFFSET()</c> - the clock story 4.1 AC8 stamps and compares <c>ExpiresAt</c>
    /// against.
    /// </summary>
    /// <returns>Now, by the database.</returns>
    public async Task<DateTimeOffset> DatabaseNowAsync() =>
        await ScalarAsync("SELECT SYSDATETIMEOFFSET()").ConfigureAwait(false) is DateTimeOffset now
            ? now
            : throw new InvalidOperationException("SYSDATETIMEOFFSET() answered nothing.");

    /// <summary>
    /// The rows of a catalogue query, each column as text.
    /// </summary>
    /// <param name="sql">A constant query written by a test.</param>
    /// <returns>The rows.</returns>
    public async Task<IReadOnlyList<string[]>> QueryAsync(string sql)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

#pragma warning disable CA2100 // Review SQL queries - test-written constant catalogue queries only.
        command.CommandText = sql;
#pragma warning restore CA2100

        var rows = new List<string[]>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            var row = new string[reader.FieldCount];

            for (var column = 0; column < row.Length; column++)
            {
                row[column] = await reader.IsDBNullAsync(column).ConfigureAwait(false)
                    ? string.Empty
                    : Convert.ToString(reader.GetValue(column), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// The Membership a Task is assigned to, read under the Task's own Space key, or <c>null</c> when it is unassigned.
    /// Reads <c>dbo.[Task].AssigneeMembershipId</c>, a column the assignment migration adds.
    /// </summary>
    /// <param name="spaceId">The Task's Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The Membership id, or <c>null</c>.</returns>
    /// <exception cref="InvalidOperationException">The Space holds no such Task.</exception>
    public async Task<Guid?> AssigneeOfAsync(Guid spaceId, Guid taskId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT AssigneeMembershipId FROM dbo.[Task] WHERE SpaceId = @space AND Id = @task";
        command.Parameters.Add(new SqlParameter("@space", spaceId));
        command.Parameters.Add(new SqlParameter("@task", taskId));

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        if (!await reader.ReadAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException($"No Task {taskId} in {spaceId}.");
        }

        return await reader.IsDBNullAsync(0).ConfigureAwait(false) ? null : reader.GetGuid(0);
    }

    /// <summary>
    /// Every Task in <paramref name="spaceId"/> with its Assignee, under that Space's key: (Task, Membership or <c>null</c>).
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Each Task's id and Assignee, ordered by Task id.</returns>
    public async Task<IReadOnlyList<(Guid TaskId, Guid? AssigneeMembershipId)>> AssigneesInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Id, AssigneeMembershipId FROM dbo.[Task] WHERE SpaceId = @space ORDER BY Id";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var rows = new List<(Guid, Guid?)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add((reader.GetGuid(0), await reader.IsDBNullAsync(1).ConfigureAwait(false) ? null : reader.GetGuid(1)));
        }

        return rows;
    }

    /// <summary>
    /// The notification send records of <paramref name="spaceId"/>, read under that Space's own key: (kind, when). Reads
    /// <c>dbo.[NotificationSend]</c>, a table the assignment migration adds.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Each record's kind and time, oldest first.</returns>
    public async Task<IReadOnlyList<(string Kind, DateTimeOffset RecordedAt)>> NotificationSendsInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT Kind, RecordedAt FROM dbo.[NotificationSend] WHERE SpaceId = @space ORDER BY RecordedAt, Id";
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var rows = new List<(string, DateTimeOffset)>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add((reader.GetString(0), await reader.GetFieldValueAsync<DateTimeOffset>(1).ConfigureAwait(false)));
        }

        return rows;
    }

    /// <summary>
    /// How many notification send records exist in the whole table under the session key of <paramref name="spaceId"/>,
    /// with no <c>WHERE</c>: the FILTER predicate alone decides what is counted, so another Space's records counting here
    /// would be the leak.
    /// </summary>
    /// <param name="spaceId">The Space whose key the read runs under.</param>
    /// <returns>The count visible under that key.</returns>
    public async Task<int> NotificationSendsVisibleUnderAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM dbo.[NotificationSend]";

        return Convert.ToInt32(await command.ExecuteScalarAsync().ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every Ownership Offer in <paramref name="spaceId"/>, whatever its state, read under that Space's own key: the database's
    /// view, independent of the Host's query filter. Reads <c>dbo.[OwnershipOffer]</c>, a table the offer migration adds.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>Its offers, oldest first.</returns>
    public async Task<IReadOnlyList<OwnershipOfferRow>> OwnershipOffersInAsync(Guid spaceId)
    {
        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT Id, SpaceId, RecipientMembershipId, OfferedByMembershipId, OffererName, State, ExpiresAt, CreatedAt
            FROM dbo.[OwnershipOffer] WHERE SpaceId = @space ORDER BY CreatedAt, Id
            """;
        command.Parameters.Add(new SqlParameter("@space", spaceId));

        var rows = new List<OwnershipOfferRow>();

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            rows.Add(new OwnershipOfferRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetGuid(2),
                reader.GetGuid(3),
                reader.GetString(4),
                reader.GetString(5),
                await reader.GetFieldValueAsync<DateTimeOffset>(6).ConfigureAwait(false),
                await reader.GetFieldValueAsync<DateTimeOffset>(7).ConfigureAwait(false)));
        }

        return rows;
    }

    /// <summary>
    /// An Ownership Offer written directly, under its Space's own key: for a state or an expiry no request reaches (an offer
    /// already past <c>ExpiresAt</c>, reached only by seeding the past; a terminal row a revoke must refuse) and for the schema
    /// cases that prove the filtered unique index refuses, not the code.
    /// </summary>
    /// <remarks>
    /// Satisfies the offer table as the story shapes it: <c>FK_OwnershipOffer_Space_SpaceId</c> (the Space must exist), the
    /// <c>BLOCK AFTER INSERT</c> predicate (the connection carries the Space's key), <c>Id</c> supplied (no key is generated
    /// by the database), <c>State</c> stored as the member's name, and <c>UX_OwnershipOffer_SpaceId_Pending</c> (at most one
    /// <c>Pending</c> row per Space - a second one throws <see cref="SqlException"/> 2601, which the schema case expects). No
    /// foreign key reaches <c>Membership</c> or <c>Account</c>, so the two Membership ids are whatever the case names.
    /// <c>ExpiresAt</c> is named explicitly, overriding the column default.
    /// </remarks>
    /// <param name="spaceId">The Space.</param>
    /// <param name="recipientMembershipId">The Membership the offer names.</param>
    /// <param name="offeredByMembershipId">The offering Owner's Membership.</param>
    /// <param name="offererName">The offerer's display name, as captured.</param>
    /// <param name="state">The stored state: <c>Pending</c>, <c>Accepted</c>, <c>Declined</c>, <c>Revoked</c> or <c>Lapsed</c>.</param>
    /// <param name="expiresAt">The expiry to store.</param>
    /// <returns>The offer's id.</returns>
    public async Task<Guid> AddOwnershipOfferAsync(
        Guid spaceId,
        Guid recipientMembershipId,
        Guid offeredByMembershipId,
        string offererName,
        string state,
        DateTimeOffset expiresAt)
    {
        var id = Guid.NewGuid();

        await using var connection = await OpenForSpaceAsync(spaceId).ConfigureAwait(false);

        var added = await ExecuteAsync(
            connection,
            null,
            """
            INSERT dbo.[OwnershipOffer] (Id, SpaceId, RecipientMembershipId, OfferedByMembershipId, OffererName, State, ExpiresAt, CreatedAt)
            VALUES (@id, @space, @recipient, @offeredBy, @offererName, @state, @expires, SYSDATETIMEOFFSET())
            """,
            ("@id", id),
            ("@space", spaceId),
            ("@recipient", recipientMembershipId),
            ("@offeredBy", offeredByMembershipId),
            ("@offererName", offererName),
            ("@state", state),
            ("@expires", expiresAt)).ConfigureAwait(false);

        if (added != 1)
        {
            throw new InvalidOperationException($"Expected to add one Ownership Offer; added {added}.");
        }

        return id;
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(connectionString);

        try
        {
            await connection.OpenAsync().ConfigureAwait(false);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<SqlConnection> OpenForSpaceAsync(Guid spaceId)
    {
        var connection = await OpenAsync().ConfigureAwait(false);

        try
        {
            await SetKeyAsync(connection, "SpaceId", spaceId).ConfigureAwait(false);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task SetKeyAsync(SqlConnection connection, string key, Guid value)
    {
        await using var command = connection.CreateCommand();

        command.CommandText = "EXEC sp_set_session_context @key = @key, @value = @value, @read_only = 1";
        command.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 128) { Value = key });
        command.Parameters.Add(new SqlParameter("@value", SqlDbType.Variant) { Value = value });

        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();

#pragma warning disable CA2100 // Review SQL queries - constant statements in this class; values are parameters.
        command.CommandText = sql;
#pragma warning restore CA2100

        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new SqlParameter(name, value));
        }

        var result = await command.ExecuteScalarAsync().ConfigureAwait(false);

        return result is DBNull ? null : result;
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        DbTransaction? transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using DbCommand command = connection.CreateCommand();

        command.Transaction = transaction;
#pragma warning disable CA2100 // Review SQL queries - constant statements in this class; values are parameters.
        command.CommandText = sql;
#pragma warning restore CA2100

        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new SqlParameter(name, value));
        }

        return await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// One <c>dbo.[Invitation]</c> row as story 4.1 Task 2 shapes it. Written by the story 4.1 ATDD run.
/// </summary>
/// <param name="Id">The id.</param>
/// <param name="SpaceId">The Space, fixed at issue.</param>
/// <param name="EmailAddress">The address, verbatim.</param>
/// <param name="NormalizedEmailAddress">The address through <c>EmailAddressNormalisation.Normalise</c>.</param>
/// <param name="Role">The Role as stored (its name), fixed at issue.</param>
/// <param name="State">The state as stored: <c>Pending</c>, <c>Accepted</c> or <c>Revoked</c>; never <c>Expired</c>.</param>
/// <param name="ExpiresAt">The expiry, stamped from the database clock.</param>
/// <param name="TokenHash">SHA-256 of the token; never the token.</param>
/// <param name="IssuedByAccountId">The issuing Account; <c>null</c> once that Account is deleted.</param>
/// <param name="IssuerName">The issuer's display name, captured at issue.</param>
/// <param name="CreatedAt">When it was issued.</param>
#pragma warning disable CA1819 // Properties should not return arrays - a row read for assertions, compared by value where it matters.
public sealed record InvitationRow(
    Guid Id,
    Guid SpaceId,
    string EmailAddress,
    string NormalizedEmailAddress,
    string Role,
    string State,
    DateTimeOffset ExpiresAt,
    byte[] TokenHash,
    Guid? IssuedByAccountId,
    string IssuerName,
    DateTimeOffset CreatedAt);
#pragma warning restore CA1819

/// <summary>
/// One <c>dbo.[Membership]</c> row as the database holds it. Story 4.4 (ATDD run).
/// </summary>
/// <param name="Id">The Membership's id - the Role change names it.</param>
/// <param name="AccountId">The member.</param>
/// <param name="Role">The stored Role: its name, for example <c>Owner</c> (<c>HasConversion&lt;string&gt;</c>).</param>
/// <param name="CreatedAt">When it was created - the list's keyset leads with it.</param>
public sealed record MembershipRow(Guid Id, Guid AccountId, string Role, DateTimeOffset CreatedAt);

/// <summary>
/// One <c>dbo.[OwnershipOffer]</c> row as the database holds it.
/// </summary>
/// <param name="Id">The offer.</param>
/// <param name="SpaceId">The Space whose ownership is offered.</param>
/// <param name="RecipientMembershipId">The Membership offered ownership; a plain column, no foreign key.</param>
/// <param name="OfferedByMembershipId">The offering Owner's Membership; a plain column, no foreign key.</param>
/// <param name="OffererName">The offerer's display name, captured when the offer was made.</param>
/// <param name="State">The stored state: <c>Pending</c>, <c>Accepted</c>, <c>Declined</c>, <c>Revoked</c> or <c>Lapsed</c>.</param>
/// <param name="ExpiresAt">When it stops being actionable, stamped from the database clock.</param>
/// <param name="CreatedAt">When it was made.</param>
public sealed record OwnershipOfferRow(
    Guid Id,
    Guid SpaceId,
    Guid RecipientMembershipId,
    Guid OfferedByMembershipId,
    string OffererName,
    string State,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt);

/// <summary>
/// One <c>dbo.[OutboxMessage]</c> row as Lee's Q6 shapes it: rendered at enqueue, no Space column, deleted on send.
/// Written by the story 4.1 ATDD run.
/// </summary>
/// <param name="Id">The id.</param>
/// <param name="Kind">The message kind's stable code, for example <c>invitation-issued</c>.</param>
/// <param name="Recipient">The recipient address.</param>
/// <param name="Subject">The rendered subject.</param>
/// <param name="Body">The rendered body.</param>
/// <param name="EnqueuedAt">When it was enqueued.</param>
/// <param name="ClaimedAt">When a dispatcher last claimed it, or <c>null</c>.</param>
/// <param name="Attempts">How many times it has been claimed.</param>
public sealed record OutboxRow(
    Guid Id,
    string Kind,
    string Recipient,
    string Subject,
    string Body,
    DateTimeOffset EnqueuedAt,
    DateTimeOffset? ClaimedAt,
    int Attempts);
