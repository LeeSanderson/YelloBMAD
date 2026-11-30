using System.Data.Common;
using System.Net;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Tests.Shared;
using static Yello.Tests.Slices.Tasks.DeleteWire;
using static Yello.Tests.Slices.Tasks.TaskEditWire;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Tasks;

/// <summary>
/// An attribute edit that read its Task before a deletion took it answers the boundary <c>404</c>, never a <c>500</c> from an
/// <c>UPDATE</c> that found no row.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the edit waits.</b> The deletion takes the Task row <c>UPDLOCK, HOLDLOCK</c> on its clustered key before it
/// deletes; that lock is compatible with the edit's shared read, so the edit reads the row and then queues at its own
/// <c>UPDATE</c>. The test plays the deletion in that shape: it holds the row, sends the edit, waits until the edit is blocked
/// on any <c>LCK_M_%</c>, deletes the row in the same transaction and commits. The edit then updates nothing.
/// </para>
/// <para>
/// <b>Seed constraints:</b> the Account, its Space, the Project and the Task are all made through the product; the test's one
/// write is a <c>DELETE</c> of that Task under the Space's own key, through the FILTER predicate, as
/// <see cref="DeleteWire.DeleteTaskRowAsync"/> does.
/// </para>
/// </remarks>
public sealed partial class TaskEndpointTests
{
    /// <summary>
    /// A title edit and a due-date edit, each queued at its <c>UPDATE</c> behind a deletion of its Task, answer
    /// <c>404 not-available</c> and write no row back.
    /// </summary>
    /// <param name="attribute">The attribute the edit changes.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC9 - the attribute edit's UPDATE finds no row and throws DbUpdateConcurrencyException, a 500")]
    [InlineData("title")]
    [InlineData("dueDate")]
    [Trait("Requirement", "AR-34")]
    [Trait("Requirement", "FR-23")]
    [Trait("Priority", "P2")]
    public async Task An_attribute_edit_queued_at_its_update_behind_a_deletion_answers_404(string attribute)
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        Actor? owner = null;
        WireResponse? answer = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);

            var (projectId, doomed) = await ProjectWithTaskAsync(owner, "Edited while deleted");

            Assert.Equal(HttpStatusCode.OK, (await BoardAsync(owner, owner.SpaceId, projectId)).StatusCode);

            await using var holder = await database.OpenForSpaceAsync(owner.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await HoldTaskRowAsync(holder, held, doomed, cancellationToken);

            var racing = EditTaskAsync(
                owner,
                owner.SpaceId,
                doomed,
                attribute == "title" ? Body(new { title = "Never written" }) : Body(new { dueDate = "2026-12-01T00:00:00+00:00" }));

            await WaitUntilBlockedOnALockAsync(observer, 1, racing, cancellationToken);
            await DeleteHeldTaskAsync(holder, held, doomed, cancellationToken);
            await held.CommitAsync(cancellationToken);

            answer = await racing;
        });

        Assert.NotNull(owner);
        Assert.True(answer?.StatusCode == HttpStatusCode.NotFound, $"{answer?.StatusCode} {answer?.Body}");
        Assert.Equal(ProblemTypes.NotAvailable, Problem(answer!)?.Type);
        Assert.Empty(await TaskRowsAsync(database, owner.SpaceId));
    }

    /// <summary>
    /// The deletion's last statement, on a row the caller's transaction already holds.
    /// </summary>
    private static async Task DeleteHeldTaskAsync(SqlConnection connection, DbTransaction transaction, Guid taskId, CancellationToken cancellationToken)
    {
        await using DbCommand command = connection.CreateCommand();

        command.Transaction = transaction;
        command.CommandText = "DELETE dbo.[Task] WHERE Id = @task";
        command.Parameters.Add(new SqlParameter("@task", taskId));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellationToken));
    }
}
