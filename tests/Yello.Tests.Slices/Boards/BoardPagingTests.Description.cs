using Xunit;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Tasks;
using static Yello.Tests.Slices.Boards.BoardPageWire;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Boards;

/// <summary>
/// A Board page reads every Task column but the description, which no Board answer carries.
/// </summary>
public sealed partial class BoardPagingTests
{
    /// <summary>
    /// The Board's first paint and a column page run no statement naming the description column, while reading one Task's
    /// description in the same database does: the anchor that the plan-cache count sees such a statement at all.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-19")]
    [Trait("Requirement", "NFR-5")]
    public async Task A_Board_page_never_reads_the_description_column()
    {
        var database = Available();
        long boardReads = 0;
        long descriptionReads = 0;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var owner = await RegisterAsync(client, database);
            var projectId = await CreateProjectAsync(owner, "Described");
            var statuses = await StatusesAsync(database, owner.SpaceId);
            var taskId = IdOf(await CreateTaskAsync(owner, owner.SpaceId, projectId, "Carries a description"));

            await SeedTasksAsync(database, owner.SpaceId, projectId, statuses[1].Id, PageSize + 1);

            boardReads = await TaskDescriptionSliceWire.DescriptionReadsOfAsync(database, async () =>
            {
                _ = ColumnsOf(await BoardAsync(owner, owner.SpaceId, projectId));
                _ = PageOf(await PageAsync(owner, owner.SpaceId, projectId, statuses[1].Id, ColumnsOf(await BoardAsync(owner, owner.SpaceId, projectId))[1].NextAfter));
            });

            descriptionReads = await TaskDescriptionSliceWire.DescriptionReadsOfAsync(database, async () =>
                Assert.Equal(System.Net.HttpStatusCode.OK, (await owner.Session.GetAsync(TaskDescriptionWire.Of(owner.SpaceId, taskId))).StatusCode));
        });

        Assert.Equal(0, boardReads);
        Assert.True(descriptionReads > 0, "Reading a description ran no statement the count sees, so the Board's zero proves nothing.");
    }
}
