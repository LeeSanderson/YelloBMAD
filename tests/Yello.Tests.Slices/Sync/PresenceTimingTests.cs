using System.Diagnostics;
using Xunit;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Accounts.RegisterAccount;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Sync;

/// <summary>
/// How fast Presence moves over the real Host, at the default settings: a <c>present</c> on one socket reaches another
/// socket of the Space within two seconds, also when re-sent after a reconnect; and a participant leaves the others within
/// ten seconds of closing the panel, closing the socket, or silently going away.
/// </summary>
/// <remarks>
/// <para>
/// <b>Alone, and at the defaults.</b> <see cref="SyncTimingCollection"/> disables parallelisation. No setting is lowered: the
/// bound is asserted against the Host as it ships. The lowered-deadline behaviour case is
/// <c>ActiveSpaceEndpointTests.A_silent_present_tab_drops_out_of_the_others_and_keeps_its_connection</c>.
/// </para>
/// <para>
/// <b>The clock is the test's own <see cref="Stopwatch"/></b>, read when the cause happens and when the watching socket
/// receives the frame. The silent drop waits for the server's own deadline; nothing here sleeps.
/// </para>
/// <para>
/// <b>Seed constraints:</b> both Accounts and the Owner's Space are made through the product; the Member's Membership is
/// written once under the Space's key (<c>AK_Membership_SpaceId_AccountId</c>, never a second Owner); the Project and the Task
/// are made through the product, so <c>(SpaceId, ProjectId)</c> and <c>(SpaceId, StatusId)</c> hold.
/// </para>
/// </remarks>
/// <param name="fixture">This class's migrated database on the suite's one engine.</param>
[Trait("Suite", "Slices")]
[Trait("Priority", "P1")]
[Trait("Requirement", "FR-32")]
[Trait("Requirement", "NFR-3")]
[Collection(nameof(SyncTimingCollection))]
public sealed class PresenceTimingTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private static readonly TimeSpan AppearBudget = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan DisappearBudget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// From <c>present</c> sent on the Member's socket to a <c>presence</c> naming its Membership received on the Owner's:
    /// at most two seconds, the first time and after the Member's socket is replaced, as a reconnect replaces it.
    /// </summary>
    /// <param name="when">The first <c>present</c>, or the one re-sent on a new socket.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("first")]
    [InlineData("after-reconnect")]
    public async Task Presence_appears_at_another_socket_within_two_seconds(string when)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason ?? string.Empty);

        await using var host = await RunningHost.StartAsync(fixture.ConnectionString!, TaskWire.Configured);

        var (owner, member, membershipId, taskId) = await TwoMembersOnOneTaskAsync(host);

        await using var watcher = await SyncWire.ConnectAsync(host.Client, owner.Session, owner.SpaceId, SyncWire.ClientOrigin);

        if (when == "after-reconnect")
        {
            await using (var dropped = await SyncWire.ConnectAsync(host.Client, member.Session, owner.SpaceId, SyncWire.ClientOrigin))
            {
                await dropped.SendAsync(SyncWire.Present(taskId));
                _ = await watcher.ReceivePresenceAsync(taskId, others => others.Contains(membershipId));
            }

            _ = await watcher.ReceivePresenceAsync(taskId, others => !others.Contains(membershipId));
        }

        await using var present = await SyncWire.ConnectAsync(host.Client, member.Session, owner.SpaceId, SyncWire.ClientOrigin);

        var sent = Stopwatch.GetTimestamp();

        await present.SendAsync(SyncWire.Present(taskId));
        _ = await watcher.ReceivePresenceAsync(taskId, others => others.Contains(membershipId));

        var elapsed = Stopwatch.GetElapsedTime(sent);

        Record($"Appear ({when}): {elapsed.TotalMilliseconds:F1} ms.");
        Assert.True(elapsed <= AppearBudget, $"Presence appeared after {elapsed.TotalMilliseconds:F0} ms; the budget is {AppearBudget.TotalMilliseconds:F0} ms.");
    }

    /// <summary>
    /// From the cause to a <c>presence</c> without the Member's Membership on the Owner's socket: at most ten seconds, for an
    /// <c>absent</c>, a closed socket, and a socket that simply stops sending and never closes.
    /// </summary>
    /// <param name="cause">How the Member goes.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("absent")]
    [InlineData("close")]
    [InlineData("silent")]
    public async Task Presence_disappears_from_another_socket_within_ten_seconds(string cause)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason ?? string.Empty);

        await using var host = await RunningHost.StartAsync(fixture.ConnectionString!, TaskWire.Configured);

        var (owner, member, membershipId, taskId) = await TwoMembersOnOneTaskAsync(host);

        await using var watcher = await SyncWire.ConnectAsync(host.Client, owner.Session, owner.SpaceId, SyncWire.ClientOrigin);
        var leaving = await SyncWire.ConnectAsync(host.Client, member.Session, owner.SpaceId, SyncWire.ClientOrigin);

        try
        {
            await leaving.SendAsync(SyncWire.Present(taskId));

            // The silent case's cause is its last message: the present, sent just now.
            var caused = Stopwatch.GetTimestamp();

            _ = await watcher.ReceivePresenceAsync(taskId, others => others.Contains(membershipId));

            // Later than the server armed the silence deadline, so the figure from here shows the margin the clock at send
            // leaves for database latency.
            var served = Stopwatch.GetTimestamp();

            if (cause == "absent")
            {
                caused = Stopwatch.GetTimestamp();
                await leaving.SendAsync(SyncWire.Absent(taskId));
            }
            else if (cause == "close")
            {
                caused = Stopwatch.GetTimestamp();
                await leaving.DisposeAsync();
            }
            else
            {
                // Silent: the Member sends nothing more and never closes.
            }

            _ = await watcher.ReceivePresenceAsync(taskId, others => !others.Contains(membershipId));

            var elapsed = Stopwatch.GetElapsedTime(caused);

            Record($"Disappear ({cause}): {elapsed.TotalMilliseconds:F1} ms; {Stopwatch.GetElapsedTime(served).TotalMilliseconds:F1} ms after the watcher heard the present.");
            Assert.True(elapsed <= DisappearBudget, $"Presence disappeared {elapsed.TotalMilliseconds:F0} ms after the {cause}; the budget is {DisappearBudget.TotalMilliseconds:F0} ms.");
        }
        finally
        {
            await leaving.DisposeAsync();
        }
    }

    private static void Record(string line) =>
        TestContext.Current.TestOutputHelper?.WriteLine(line + " Local engine, one in-process Host, default settings.");

    /// <summary>
    /// The Owner's Space with one Task, and a second Account added as a Member: answers both, the Member's MembershipId and
    /// the Task.
    /// </summary>
    private async Task<(Actor Owner, Actor Member, Guid MembershipId, Guid TaskId)> TwoMembersOnOneTaskAsync(RunningHost host)
    {
        var database = fixture.Database!;
        var owner = await TaskWire.RegisterAsync(host.Client, database);
        var member = await TaskWire.RegisterAsync(host.Client, database);

        await TaskWire.AddMemberAsync(database, owner.SpaceId, member.AccountId, "Member");

        var membershipId = (await new WireDatabase(fixture.ConnectionString!).MembershipOfAsync(owner.SpaceId, member.AccountId)).Id;
        var taskId = await TaskDescriptionSliceWire.TaskAsync(owner);

        return (owner, member, membershipId, taskId);
    }
}
