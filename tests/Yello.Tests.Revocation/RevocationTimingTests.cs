using System.Diagnostics;
using System.Net;
using Xunit;
using Yello.Contracts.Memberships;
using Yello.Contracts.Sync;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// The live-session clause, measured: on every pushed row, the watched connection - which sends nothing after the
/// event - receives its close within one second of the act, and the measurement is shown able to fail.
/// </summary>
/// <remarks>
/// <para>
/// <b>The clock</b> is the case's own <see cref="Stopwatch"/>, started immediately before the event's mutating request
/// (<see cref="SyncWatch.ActStartingAsync"/>) and read when the close has been received. It measures more than commit to
/// close, never less, so a pass is a true pass, and no clock is shared between processes.
/// </para>
/// <para>
/// <b>The two-Host oracle is a test of the measurement, never a supported topology.</b> One replica is the architecture;
/// a second Host on the same database receives no push from the first, so the check must report failure there, while the
/// next frame on the second Host is still discarded.
/// </para>
/// <para>
/// <b>Alone, in a collection with parallelisation disabled</b>, on a world of its own: another class's setup traffic on
/// the same Host would be variance in a timed figure.
/// </para>
/// </remarks>
/// <param name="fixture">The class's world.</param>
[Trait("Suite", "Revocation")]
[Trait("Priority", "P0")]
[Trait("Requirement", "NFR-2")]
[Trait("Requirement", "SM-2")]
[Trait("Requirement", "FR-34")]
[Collection(nameof(RevocationTimingCollection))]
public sealed class RevocationTimingTests(RevocationWorldFixture fixture) : IClassFixture<RevocationWorldFixture>
{
    /// <summary>
    /// Every pushed row, with the code its connections close with.
    /// </summary>
    public static IEnumerable<TheoryDataRow<string, int>> PushedRows => RevocationCases.PushedTheoryRows;

    /// <summary>
    /// After the row's event, the watched connection closes with the row's code within one second of the act, and sent
    /// nothing between the act and the close. The figure is recorded.
    /// </summary>
    /// <param name="caseId">The row.</param>
    /// <param name="code">The close code.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(PushedRows))]
    [Trait("BurnIn", "100x")]
    [Trait("Requirement", "V-4")]
    [Trait("Requirement", "V-8")]
    [Trait("Requirement", "V-11")]
    public async Task Each_pushed_row_closes_the_watched_connection_within_one_second_of_the_act(string caseId, int code)
    {
        var context = new RevocationContext(fixture.World, await fixture.World.NewActorAsync());

        await RevocationCases.OpenTheChannelAsync(context);
        await RevocationCases.Named(caseId).Expectations[IsolationSurface.Sync].Event(context);

        await using var watch = SyncWatch.Of(context);

        Assert.True(watch.ActStarted is not null, $"{caseId}: the event did not mark its act.");

        var verdict = await LiveSessionClause.MeasureAsync(watch.Watched, watch.ActStarted.Value);

        LiveSessionClause.Record($"{caseId}: {verdict.Describe()}");
        Assert.True(verdict.ClosedWithinLimit, $"{caseId}: the watched connection's close - {verdict.Describe()}");
        Assert.Equal(code, watch.Watched.CloseCode);
        Assert.Equal(watch.WatchedSentAtAct, watch.Watched.SentCount);
    }

    /// <summary>
    /// The permanent oracle: a second Host on the same database holds the watched connection, and the removal commits
    /// through the first. Nothing pushes across the hop, so the measurement must report no close within the limit; the next
    /// frame on the second Host is still discarded and its connection closed <c>4403</c>, with nothing persisted.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-14")]
    public async Task A_second_Host_fails_the_live_session_clause_and_still_discards_the_next_frame()
    {
        var world = fixture.World;
        var owner = await world.NewActorAsync();
        var member = await RevocationCases.JoinedAsync(world, owner, await world.NewActorAsync(), "member", "rev-two-hosts");
        var taskId = await SyncWatch.TaskInAsync(member);

        await using var second = await RunningHost.StartAsync(world.Database.ConnectionString, SyncWire.WithClientOrigin(world.Mail.Settings));
        await using var watched = await member.ConnectSyncAsync(second.Client, member.SpaceId);

        _ = await watched.ReceiveUntilAsync(SyncFrameTypes.Welcome);

        await using var writer = await member.ConnectSyncAsync(second.Client, member.SpaceId);
        var replica = await SyncWatch.JoinAsync(writer, taskId);
        var membership = await world.Database.MembershipOfAsync(owner.SpaceId, member.AccountId);
        var started = Stopwatch.GetTimestamp();
        var removed = await owner.SendAsync(IsolationSurface.Session, HttpMethod.Delete, MembershipRoutes.MembershipOf(owner.SpaceId, membership.Id));
        var committed = Stopwatch.GetTimestamp();

        Assert.True(removed.StatusCode == HttpStatusCode.NoContent, $"The removal through the first Host: {removed.StatusCode} {removed.Body}");

        var verdict = await LiveSessionClause.MeasureAsync(watched, started);

        LiveSessionClause.Record($"oracle (second Host): {verdict.Describe()}");
        Assert.False(verdict.ClosedWithinLimit, $"The measurement passed across a second Host, so it cannot see a cross-replica hop - {verdict.Describe()}");

        // A slow removal alone would also leave no close inside the limit. Still no close a full limit after the removal
        // answered shows that nothing crossed the hop at all.
        var quiet = RevocationCases.LiveSessionLimit - Stopwatch.GetElapsedTime(committed);

        if (quiet > TimeSpan.Zero)
        {
            await Task.WhenAny(verdict.Drain, Task.Delay(quiet, TestContext.Current.CancellationToken));
        }

        Assert.False(verdict.Drain.IsCompleted, "The second Host's connection closed after the removal, so something crossed the hop.");

        var change = replica.Insert(0, "sent to the second Host after the removal");

        await writer.SendAsync(SyncWire.Changes(taskId, [change.Encoded.ToArray()], replica.Version.Encoded.ToArray()));

        var frames = await writer.DrainToCloseAsync();

        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == SyncFrameTypes.Answer);
        Assert.Equal(SyncCloseReasons.AccessEndedCode, writer.CloseCode);
        Assert.Equal(0, await world.Database.DescriptionChangeCountAsync(owner.SpaceId, taskId));
    }
}

/// <summary>
/// The revocation timing cases run alone.
/// </summary>
[CollectionDefinition(nameof(RevocationTimingCollection), DisableParallelization = true)]
public sealed class RevocationTimingCollection;
