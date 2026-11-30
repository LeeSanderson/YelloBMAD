using System.Diagnostics;
using Xunit;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Sync;

/// <summary>
/// The server's half of the remote budget: a change sent on one editor's socket to its arrival at another's, over loopback,
/// through the real Host. The browser's half is measured on the client suite's shared hub with 25 ms injected each way; the
/// recorded figure is the two p95s added, at or under 300 ms.
/// </summary>
/// <remarks>
/// <b>Nightly and Explicit</b>, as every tiered case is: a plain run never starts it. Samples are sequential, one change in
/// flight, after a warm-up; the p95 is the nearest rank of at least 100 (<see cref="Percentile.NearestRank"/>). The output
/// states the condition: a local engine, loopback, warm; never production evidence.
/// </remarks>
public sealed partial class DescriptionConvergenceTimingTests
{
    private const int RemoteSamples = 100;
    private const int RemoteWarmUp = 5;
    private const double RemoteBudgetMilliseconds = 300;

    /// <summary>
    /// Over 100 samples after a warm-up, the time from sending <c>changes</c> on one socket to receiving its <c>arrived</c>
    /// on another holds a p95 within the whole remote budget; the figure is recorded for adding to the browser half.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Explicit = true)]
    [Trait("Tier", "Nightly")]
    [Trait("Requirement", "NFR-3")]
    public async Task A_change_reaches_another_editors_socket_within_the_remote_budget_at_p95()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason ?? string.Empty);

        var database = fixture.Database!;

        await using var host = await RunningHost.StartAsync(fixture.ConnectionString!, TaskWire.Configured);

        var owner = await TaskWire.RegisterAsync(host.Client, database);
        var taskId = await TaskDescriptionSliceWire.TaskAsync(owner);

        await using var sending = await SyncWire.ConnectAsync(host.Client, owner.Session, owner.SpaceId, SyncWire.ClientOrigin);
        await using var receiving = await SyncWire.ConnectAsync(host.Client, owner.Session, owner.SpaceId, SyncWire.ClientOrigin);
        var sender = await JoinedEditorAsync(sending, taskId);

        _ = await JoinedEditorAsync(receiving, taskId);

        var samples = new List<double>(RemoteSamples);

        for (var index = 0; index < RemoteWarmUp + RemoteSamples; index++)
        {
            var change = sender.Insert(sender.Text.Length, "x");
            var started = Stopwatch.GetTimestamp();

            await sending.SendAsync(SyncWire.Changes(taskId, [change.Encoded.ToArray()], sender.Version.Encoded.ToArray()));

            var arrived = (await receiving.ReceiveUntilAsync("arrived"))[^1];
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            Assert.True(IsOfType(arrived, "arrived"));
            _ = await sending.ReceiveUntilAsync("answer");

            if (index >= RemoteWarmUp)
            {
                samples.Add(elapsed);
            }
        }

        var p95 = Percentile.NearestRank(samples, 95);

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"changes sent -> arrived received: n={samples.Count}, p50={Percentile.NearestRank(samples, 50):F1} ms, p95={p95:F1} ms, max={samples.Max():F1} ms. Local engine, loopback, warm; add the browser half's p95."));

        Assert.True(p95 <= RemoteBudgetMilliseconds, $"The server's half alone took {p95:F1} ms at p95; the whole remote budget is {RemoteBudgetMilliseconds} ms.");
    }
}
