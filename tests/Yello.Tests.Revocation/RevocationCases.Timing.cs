using System.Diagnostics;
using Xunit;
using Yello.Contracts.Sync;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// The live-session clause: on a pushed row, the watched connection closes within one second of the act, having sent
/// nothing. The rows are read from the list, so a new product-driven row is measured without anyone extending this.
/// </summary>
/// <remarks>
/// The raw-SQL rows publish nothing, so nothing is pushed to them and the clause cannot hold there; they keep their
/// next-frame close and are not measured.
/// </remarks>
internal static partial class RevocationCases
{
    /// <summary>
    /// The live-session limit: fixed, never a setting, never moved per row.
    /// </summary>
    public static TimeSpan LiveSessionLimit { get; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Every row whose Sync step is pushed, with the code its connections close with.
    /// </summary>
    public static IReadOnlyList<(string Id, int Code)> PushedRows =>
        [.. All.SelectMany(@case => @case.Expectations[IsolationSurface.Sync].Next is SyncEnded { ByPush: true } ended
            ? [(@case.Id, ended.Code)]
            : Array.Empty<(string, int)>())];

    /// <summary>
    /// The pushed rows as theory data, named "case id / live session".
    /// </summary>
    public static IEnumerable<TheoryDataRow<string, int>> PushedTheoryRows =>
        PushedRows.Select(row => new TheoryDataRow<string, int>(row.Id, row.Code) { TestDisplayName = $"{row.Id} / live session" });

    /// <summary>
    /// <paramref name="joiner"/> joins <paramref name="owner"/>'s Space at <paramref name="role"/> through the product.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="owner">The Space's Owner.</param>
    /// <param name="joiner">Who joins.</param>
    /// <param name="role">The Role's stable code.</param>
    /// <param name="tokenName">The name of the Token the joiner issues itself there.</param>
    /// <returns>The joiner seen from the Owner's Space.</returns>
    internal static Task<ProductActor> JoinedAsync(RevocationWorld world, ProductActor owner, ProductActor joiner, string role, string tokenName) =>
        JoinOwnersSpaceAsync(world, owner, joiner, role, tokenName);

    /// <summary>
    /// The run's anchor on the channel, then its watch: the Session opens the channel and is welcomed, and the watch holds two
    /// connections across the event.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenTheChannelAsync(RevocationContext context)
    {
        await using (var opened = await context.Actor.ConnectSyncAsync(context.World.Host.Client, context.Actor.SpaceId))
        {
            _ = await opened.ReceiveUntilAsync(SyncFrameTypes.Welcome);
        }

        await SyncWatch.StartAsync(context);
    }
}

/// <summary>
/// The one live-session measurement, shared by the pushed rows and the oracle that proves it can fail.
/// </summary>
internal static class LiveSessionClause
{
    /// <summary>
    /// Reads <paramref name="watched"/> to its close and reports whether the close arrived within the limit of
    /// <paramref name="actStarted"/>. When it did not, the read is left running and handed back, so a case can still assert
    /// what closes it later.
    /// </summary>
    /// <param name="watched">The connection that sends nothing.</param>
    /// <param name="actStarted">The <see cref="Stopwatch"/> timestamp taken just before the act's request.</param>
    /// <returns>The verdict.</returns>
    public static async Task<LiveSessionVerdict> MeasureAsync(SyncSocket watched, long actStarted)
    {
        var drain = watched.DrainToCloseAsync();
        var left = RevocationCases.LiveSessionLimit - Stopwatch.GetElapsedTime(actStarted);

        if (left > TimeSpan.Zero && await Task.WhenAny(drain, Task.Delay(left, TestContext.Current.CancellationToken)) != drain)
        {
            return new LiveSessionVerdict(false, null, drain);
        }

        if (!drain.IsCompleted)
        {
            return new LiveSessionVerdict(false, null, drain);
        }

        await drain;

        var elapsed = Stopwatch.GetElapsedTime(actStarted);

        return new LiveSessionVerdict(elapsed <= RevocationCases.LiveSessionLimit, elapsed, drain);
    }

    /// <summary>
    /// Writes a measured figure to the case's output, for the Debug Log.
    /// </summary>
    /// <param name="line">The line.</param>
    public static void Record(string line) => TestContext.Current.TestOutputHelper?.WriteLine(line);
}

/// <summary>
/// What the live-session measurement saw.
/// </summary>
/// <param name="ClosedWithinLimit">Whether the close arrived within the limit.</param>
/// <param name="Elapsed">From the act to the close, when the close arrived in the window.</param>
/// <param name="Drain">The read to the close, still running when the close had not arrived.</param>
internal sealed record LiveSessionVerdict(bool ClosedWithinLimit, TimeSpan? Elapsed, Task<IReadOnlyList<System.Text.Json.JsonElement>> Drain)
{
    /// <summary>
    /// The figure, as the Debug Log records it.
    /// </summary>
    /// <returns>The figure.</returns>
    public string Describe() =>
        Elapsed is { } elapsed
            ? $"{elapsed.TotalMilliseconds:F0} ms (limit {RevocationCases.LiveSessionLimit.TotalMilliseconds:F0} ms)"
            : $"no close within {RevocationCases.LiveSessionLimit.TotalMilliseconds:F0} ms";
}
