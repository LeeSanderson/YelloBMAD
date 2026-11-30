using System.Diagnostics;
using System.Text.Json;
using Xunit;
using Yello.Merge;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Sync;

/// <summary>
/// How fast concurrent editing settles over the real Host: ten editors, the bound, typing at once converge to the
/// projection within two seconds of the last edit; and, Nightly, how long a change takes from one editor's socket to
/// another's.
/// </summary>
/// <remarks>
/// <para>
/// <b>Alone.</b> <see cref="SyncTimingCollection"/> disables parallelisation, so nothing else in the process competes with a
/// timed frame. One database of its own on the suite's one engine; no new fixture type.
/// </para>
/// <para>
/// <b>Ten sockets, one Account.</b> The editors-per-Task bound counts editing leases, not Accounts, so the Owner's ten
/// connections each hold their own lease and their own server-allocated identity, as ten tabs would.
/// </para>
/// <para>
/// <b>Seed constraints:</b> the Account, its Space, the Project and the Task are made through the product; every description
/// row is written by the product through the channel.
/// </para>
/// </remarks>
/// <param name="fixture">This class's migrated database on the shared engine.</param>
[Trait("Suite", "Slices")]
[Trait("Priority", "P1")]
[Trait("Requirement", "FR-31")]
[Trait("Requirement", "NFR-4")]
[Trait("Requirement", "AR-20")]
[Trait("Requirement", "AD-11")]
[Collection(nameof(SyncTimingCollection))]
public sealed partial class DescriptionConvergenceTimingTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const int Editors = 10;

    private static readonly TimeSpan ConvergenceBudget = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Ten editors each send one change built before any saw another's. Every editor receives its answer and the nine other
    /// editors' arrivals; the last arrival is applied within two seconds of the last answer, and every replica then equals the
    /// projection and holds every editor's glyph. Green before strict admission; a standing gate it must keep.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Ten_editors_typing_at_once_converge_to_the_projection_within_two_seconds()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason ?? string.Empty);

        var database = fixture.Database!;

        await using var host = await RunningHost.StartAsync(fixture.ConnectionString!, TaskWire.Configured);

        var owner = await TaskWire.RegisterAsync(host.Client, database);
        var taskId = await TaskDescriptionSliceWire.TaskAsync(owner);
        var sockets = new List<SyncSocket>();

        try
        {
            for (var index = 0; index < Editors; index++)
            {
                sockets.Add(await SyncWire.ConnectAsync(host.Client, owner.Session, owner.SpaceId, SyncWire.ClientOrigin));
            }

            var replicas = new List<ITextReplica>();

            foreach (var socket in sockets)
            {
                replicas.Add(await JoinedEditorAsync(socket, taskId));
            }

            var glyphs = Enumerable.Range(0, Editors).Select(index => char.ConvertFromUtf32(0x24B6 + index)).ToList();
            var batches = replicas.Select((replica, index) =>
                SyncWire.Changes(taskId, [replica.Insert(0, glyphs[index]).Encoded.ToArray()], replica.Version.Encoded.ToArray())).ToList();

            await Task.WhenAll(sockets.Select((socket, index) => socket.SendAsync(batches[index])));

            var settled = await Task.WhenAll(sockets.Select((socket, index) => SettleAsync(socket, replicas[index])));
            var elapsed = Stopwatch.GetElapsedTime(settled.Max(times => times.Answered), settled.Max(times => times.LastArrival));
            var projection = await TaskDescriptionSliceWire.DescriptionAsync(database, owner.SpaceId, taskId);

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{Editors} editors: last arrival applied {elapsed.TotalMilliseconds:F1} ms after the last answer. Local engine, one in-process Host."));

            Assert.All(replicas, replica => Assert.Equal(projection, replica.Text));
            Assert.All(glyphs, glyph => Assert.Contains(glyph, projection, StringComparison.Ordinal));
            Assert.True(elapsed <= ConvergenceBudget, $"Ten editors converged {elapsed.TotalMilliseconds:F0} ms after the last edit; the budget is {ConvergenceBudget.TotalMilliseconds:F0} ms.");
        }
        finally
        {
            foreach (var socket in sockets)
            {
                await socket.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Reads one editor's socket until it holds its own answer and an arrival from each other editor, applying every change
    /// carried, and answers when the answer came and when the last arrival was applied.
    /// </summary>
    private static async Task<(long Answered, long LastArrival)> SettleAsync(SyncSocket socket, ITextReplica replica)
    {
        var answered = 0L;
        var lastArrival = 0L;
        var arrivals = 0;

        while (answered == 0 || arrivals < Editors - 1)
        {
            var frame = await socket.ReceiveAsync() ?? throw new InvalidOperationException($"The channel closed ({socket.CloseCode} {socket.CloseReason}) before the editor settled.");
            var type = SyncWire.StringIn(frame, "type");

            if (type == "answer")
            {
                Apply(replica, SyncWire.BytesListIn(frame, "missing"));
                answered = Stopwatch.GetTimestamp();
            }
            else if (type == "arrived")
            {
                Apply(replica, SyncWire.BytesListIn(frame, "changes"));
                lastArrival = Stopwatch.GetTimestamp();
                arrivals++;
            }
            else
            {
                // A ping or any later frame type says nothing about convergence.
            }
        }

        return (answered, lastArrival);
    }

    private static void Apply(ITextReplica replica, IReadOnlyList<byte[]> changes)
    {
        foreach (var bytes in changes)
        {
            var decoded = TaskDescriptionSliceWire.Strategy.DecodeChange(bytes);

            Assert.Equal(ChangeAdmission.Admitted, decoded.Admission);
            Assert.Equal(ChangeAdmission.Admitted, replica.Apply(decoded.Value!));
        }
    }

    /// <summary>
    /// Joins the Task for editing and loads an editor under the identity and from the state the server answered.
    /// </summary>
    private static async Task<ITextReplica> JoinedEditorAsync(SyncSocket socket, Guid taskId)
    {
        await socket.SendAsync(SyncWire.Join(taskId));

        var joined = (await socket.ReceiveUntilAsync("joined"))[^1];
        var identity = Guid.Parse(SyncWire.StringIn(joined, "replicaId") ?? string.Empty);
        var loaded = TaskDescriptionSliceWire.Strategy.LoadReplica(new ReplicaId(identity), SyncWire.BytesIn(joined, "state") ?? []);

        Assert.Equal(ChangeAdmission.Admitted, loaded.Admission);

        return loaded.Value!;
    }

    private static bool IsOfType(JsonElement frame, string type) => SyncWire.StringIn(frame, "type") == type;
}

/// <summary>
/// The collection for the channel's timed cases: they measure time, so they run with nothing else in the process. Each class
/// takes its own database on the suite's one engine.
/// </summary>
[CollectionDefinition(nameof(SyncTimingCollection), DisableParallelization = true)]
public sealed class SyncTimingCollection;
