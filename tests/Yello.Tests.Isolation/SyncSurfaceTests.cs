using System.Reflection;
using Xunit;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The sync channel is the third isolation surface: <see cref="IsolationSurface"/> names it, so every row's gap gate must
/// state what the channel gets; the harness refuses to send a Sync row as though it were a Session request; and a frame
/// catalogue in the contract says which REST route each inbound frame is equivalent to, so a row on one of those routes runs
/// a real socket and every other row asserts that no frame reaches its route.
/// </summary>
/// <remarks>
/// These read types and source, and start no database. The rows themselves (<c>IsolationCases.Sync.cs</c>) and the
/// <c>Http(...)</c>/Sync split of <c>Both(...)</c> are the develop phase's: they change every existing row at once.
/// </remarks>
[Trait("Suite", "Isolation")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AR-5")]
[Trait("Requirement", "AD-2")]
[Trait("Requirement", "SM-1")]
public sealed class SyncSurfaceTests
{
    /// <summary>
    /// <see cref="IsolationSurface"/> has three members, the third named <c>Sync</c>.
    /// </summary>
    [Fact(Skip = "red: AC10 - IsolationSurface has two members")]
    public void The_sync_channel_is_the_third_surface()
    {
        var names = Enum.GetNames<IsolationSurface>();

        Assert.Equal(3, names.Length);
        Assert.Contains("Sync", names);
    }

    /// <summary>
    /// <c>ProductActor</c>'s body-carrying <c>SendAsync</c> and <c>GetDetachedAsync</c> refuse the Sync surface instead of
    /// silently sending a Session request: each names it in a throw.
    /// </summary>
    [Fact(Skip = "red: AC10 - ProductActor treats anything but ApiToken as Session")]
    public void The_harness_never_sends_a_Sync_row_as_a_Session_request()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "tests", "Yello.Tests.Shared", "ProductActor.cs"));

        foreach (var member in new[] { "SendAsync(IsolationSurface surface, HttpMethod method, string path, HttpContent? body", "GetDetachedAsync(" })
        {
            var at = source.IndexOf(member, StringComparison.Ordinal);

            Assert.True(at >= 0, $"ProductActor no longer declares {member}.");

            var body = source[at..source.IndexOf("\n    }", at, StringComparison.Ordinal)];

            Assert.Contains("IsolationSurface.Sync", body, StringComparison.Ordinal);
            Assert.Contains("throw", body, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The contract's frame catalogue maps <c>join</c> to the description read route and <c>changes</c> to the description
    /// change route, and maps nothing else: a future frame that reaches a route must be catalogued, and its rows then run a
    /// real socket.
    /// </summary>
    [Fact(Skip = "red: AC10 - Yello.Contracts.Sync.SyncFrameCatalogue does not exist")]
    [Trait("Requirement", "FR-34")]
    public void The_frame_catalogue_maps_join_and_changes_to_their_REST_routes()
    {
        var catalogue = Assert.Single(
            typeof(TaskRoutes).Assembly.GetTypes(),
            type => type.Namespace == "Yello.Contracts.Sync" && type.Name == "SyncFrameCatalogue");
        var declared = catalogue.GetMembers(BindingFlags.Public | BindingFlags.Static)
            .Select(member => member switch
            {
                PropertyInfo property => property.GetValue(null),
                FieldInfo field => field.GetValue(null),
                _ => null,
            })
            .OfType<System.Collections.IEnumerable>()
            .SelectMany(entries => entries.Cast<object>())
            .Select(entry => entry.ToString() ?? string.Empty)
            .ToList();

        // Each entry names its frame type and its route; the exact entry shape is the contract's to choose.
        Assert.Equal(2, declared.Count);
        Assert.Contains(declared, entry => entry.Contains("join", StringComparison.Ordinal) && entry.Contains(TaskRoutes.Description, StringComparison.Ordinal));
        Assert.Contains(declared, entry => entry.Contains("changes", StringComparison.Ordinal) && entry.Contains(TaskRoutes.DescriptionChanges, StringComparison.Ordinal));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Yello.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Yello.slnx was not found above the test binaries.");
    }
}
