using Xunit;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Tasks;
using static Yello.Tests.Slices.Lists.ListWire;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Lists;

/// <summary>
/// A List page reads every Task column but the description, which no List answer carries.
/// </summary>
public sealed partial class ListPagingTests
{
    /// <summary>
    /// A page under every sort, each walked past its first page, runs no statement naming the description column, while
    /// reading one Task's description in the same database does: the anchor that the plan-cache count sees such a statement
    /// at all.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-19")]
    [Trait("Requirement", "NFR-5")]
    public async Task A_List_page_under_any_sort_never_reads_the_description_column()
    {
        var database = Available();
        long listReads = 0;
        long descriptionReads = 0;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var owner = await RegisterAsync(client, database);
            var projectId = await CreateProjectAsync(owner, "Described list");
            var statusIds = (await StatusesAsync(database, owner.SpaceId)).Select(status => status.Id).ToList();

            await SeedListAsync(database, owner.SpaceId, projectId, statusIds, 60);

            var ids = await IdsOfAsync(database, owner.SpaceId, projectId);

            await SetDueDateAsync(database, owner.SpaceId, ids.Take(30), TiedDay);

            string[] sorts = [.. Sorts, SortAssignee];

            listReads = await TaskDescriptionSliceWire.DescriptionReadsOfAsync(database, async () =>
            {
                foreach (var sort in sorts)
                {
                    _ = await WalkAsync(owner, owner.SpaceId, projectId, ListQuery.By(sort));
                }
            });

            descriptionReads = await TaskDescriptionSliceWire.DescriptionReadsOfAsync(database, async () =>
                Assert.Equal(System.Net.HttpStatusCode.OK, (await owner.Session.GetAsync(TaskDescriptionWire.Of(owner.SpaceId, ids[0]))).StatusCode));
        });

        Assert.Equal(0, listReads);
        Assert.True(descriptionReads > 0, "Reading a description ran no statement the count sees, so the List's zero proves nothing.");
    }
}
