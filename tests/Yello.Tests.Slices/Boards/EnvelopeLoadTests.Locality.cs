using System.Globalization;
using Xunit;
using Yello.Tests.Shared;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Boards;

/// <summary>
/// The clustered index locality of rows the product itself creates: the sequential identifier generator is meant to append
/// at the end of the <c>Task</c> clustered index, and only product-created rows can show whether it does. A measurement,
/// recorded, never a gate.
/// </summary>
public sealed partial class EnvelopeLoadTests
{
    private const int LocalityScale = 5_000;

    /// <summary>
    /// Creates 5,000 Tasks through the product, one request at a time, on this class's fresh database, then reports the
    /// <c>Task</c> clustered index's average page fullness and fragmentation at the leaf. No seeding by SQL: a seeded id would
    /// measure the seed, not the generator.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true)]
    [Trait("Requirement", "AD-15")]
    [Trait("Requirement", "AR-34")]
    [Trait("Priority", "P2")]
    public async Task Product_created_Task_rows_fill_the_clustered_index_pages_densely()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason ?? string.Empty);

        var database = fixture.Database!;

        await using var host = await RunningHost.StartAsync(fixture.ConnectionString!, Configured);

        var owner = await RegisterAsync(host.Client, database);
        var projectId = await CreateProjectAsync(owner, "Locality");

        for (var index = 0; index < LocalityScale; index++)
        {
            var created = await CreateTaskAsync(owner, owner.SpaceId, projectId, $"Task {index:D4}");

            Assert.True(created.StatusCode == System.Net.HttpStatusCode.Created, $"{created.StatusCode} {created.Body}");
        }

        await using var connection = await database.OpenWithoutSpaceContextAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            SELECT avg_page_space_used_in_percent, avg_fragmentation_in_percent, page_count
            FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID(N'dbo.[Task]'), 1, NULL, 'DETAILED')
            WHERE index_level = 0
            """;

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);

        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken), "The Task clustered index has no leaf level.");

        var fullness = reader.GetDouble(0);
        var fragmentation = reader.GetDouble(1);
        var pages = reader.GetInt64(2);

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Task clustered index after {LocalityScale} product-created rows: {fullness:F1}% page space used, {fragmentation:F1}% fragmentation, {pages} leaf pages."));

        // Anchor only: the figure is recorded, not judged.
        Assert.True(pages > 0, "No leaf pages were measured.");
    }
}
