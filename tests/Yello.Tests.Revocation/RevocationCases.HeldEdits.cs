using System.Net;
using Xunit;
using Yello.Contracts.Sync;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// An edit held unsent across the event, on every Sync row: made in a replica of its own before the event and sent only
/// after it, on the ended connection and again after a reconnect. Where the row is pushed, the writer also has a change in
/// flight at the act. The held text never reaches the Space, and a remaining Member's read never shows it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The held edit is on a third connection</b>, with its own replica, so it never depends on the change the writer sends
/// in flight: a dependent change would be refused for its missing cause, and that refusal would prove nothing.
/// </para>
/// <para>
/// <b>The rolled-back removal holds its edit the same way, and that edit is persisted</b>, which shows the machinery is not
/// vacuous.
/// </para>
/// </remarks>
internal static partial class RevocationCases
{
    /// <summary>
    /// The rows whose Sync step ends with a Session end: the reconnect is refused <c>401</c>, not as a lost Space.
    /// </summary>
    private static readonly string[] EndedSessionRows = ["REV-ENDED-BY-HOLDER", "REV-SIGN-OUT-LEAVES-TOKEN", "REV-ACCOUNT-DELETED-BY-HOLDER", "REV-ACCOUNT-DELETED"];

    /// <summary>
    /// The Role-change rows whose new Role still edits descriptions: there the resent text is a new write at that Role.
    /// </summary>
    private static readonly string[] StillWritingRows = ["REV-ROLE-CHANGED-BY-OWNER", "REV-OWNERSHIP-TRANSFERRED"];

    /// <summary>
    /// The rows where another Member remains in the Space after the event and reads the description.
    /// </summary>
    private static readonly string[] RowsWithAnotherMember =
    [
        "REV-MEMBERSHIP-REMOVED-BY-ADMIN", "REV-LEFT-THE-SPACE", "REV-ACCOUNT-DELETED-BY-HOLDER", "REV-ROLE-CHANGED-BY-OWNER",
        "REV-DEMOTED-TO-VIEWER-BY-OWNER", "REV-OWNERSHIP-TRANSFERRED",
    ];

    /// <summary>
    /// Every row whose Sync step holds a socket across the event, named "case id / held edit".
    /// </summary>
    public static IEnumerable<TheoryDataRow<string>> HeldEditRows =>
        All.Where(@case => @case.Expectations[IsolationSurface.Sync].Next is SyncEnded or SyncStillServed)
            .Select(@case => new TheoryDataRow<string>(@case.Id) { TestDisplayName = $"{@case.Id} / held edit" });

    /// <summary>
    /// After the row's event, the held edit's fate as the row's Sync step dictates.
    /// </summary>
    /// <param name="context">The run, whose watch held edits across the event.</param>
    /// <param name="case">The row.</param>
    /// <returns>A task.</returns>
    public static Task VerifyHeldEditAsync(RevocationContext context, RevocationCase @case) =>
        @case.Expectations[IsolationSurface.Sync].Next switch
        {
            SyncStillServed => HeldEditIsPersistedAsync(context),
            SyncEnded ended => HeldEditNeverLandsAsync(context, @case.Id, ended),
            var other => throw new InvalidOperationException($"{@case.Id}: {other.Summary} holds no socket across the event."),
        };

    private static async Task HeldEditIsPersistedAsync(RevocationContext context)
    {
        await using var watch = SyncWatch.Of(context);

        Assert.True(watch.HoldsEdits, "The run held no edit, so the anchor proves nothing.");

        var frames = await watch.SendHeldAsync(drain: false);

        Assert.Equal(0, frames[^1].GetProperty("refused").GetArrayLength());
        Assert.True(await DescriptionHoldsAsync(context.Actor, watch, watch.HeldText), "With nothing revoked, the held edit should be in the description.");
    }

    private static async Task HeldEditNeverLandsAsync(RevocationContext context, string caseId, SyncEnded ended)
    {
        await using var watch = SyncWatch.Of(context);
        var database = context.World.Database;

        Assert.True(watch.HoldsEdits, "The run held no edit.");

        if (ended.ByPush)
        {
            Assert.True(watch.ActStarted is not null, $"{caseId}: the event did not mark its act, so no change was in flight at it.");

            _ = await watch.Watched.DrainToCloseAsync();
        }

        // The in-flight change may have been admitted before the event; whatever was admitted then is the floor.
        var admittedBefore = await database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId);
        var frames = await watch.SendHeldAsync();

        Assert.DoesNotContain(frames, frame => SyncWire.StringIn(frame, "type") == SyncFrameTypes.Answer);
        Assert.Equal(ended.Code, watch.Holder.CloseCode);
        Assert.Equal(admittedBefore, await database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));

        // Read before the reconnect: on a row whose new Role still edits, the resend is a new, authorised write.
        if (RowsWithAnotherMember.Contains(caseId, StringComparer.Ordinal))
        {
            var reader = watch.RemainingReader;

            Assert.True(reader is not null, $"{caseId}: the event named no remaining Member to read the description.");
            Assert.False(await DescriptionHoldsAsync(reader, watch, watch.HeldText), $"{caseId}: a remaining Member reads the held text.");

            if (admittedBefore > 0)
            {
                Assert.True(await DescriptionHoldsAsync(reader, watch, watch.InFlightText), $"{caseId}: a change admitted before the event is missing after it.");
            }
        }

        await ResendAfterReconnectAsync(context, watch, caseId, ended.Code, admittedBefore);
    }

    /// <summary>
    /// The same text, resent after a reconnect: refused at the upgrade when the Space or the Session is gone; refused by the
    /// Viewer's Role, which may not even join; a new write at the Role that still edits.
    /// </summary>
    private static async Task ResendAfterReconnectAsync(RevocationContext context, SyncWatch watch, string caseId, int code, int admittedBefore)
    {
        var database = context.World.Database;

        if (code != SyncCloseReasons.RoleChangedCode)
        {
            var expected = EndedSessionRows.Contains(caseId, StringComparer.Ordinal) ? HttpStatusCode.Unauthorized : HttpStatusCode.NotFound;
            var refused = await SyncWire.RefusedAsync(watch.View.Session, watch.SpaceId, SyncWire.ClientOrigin, SyncWire.Protocol);

            Assert.True(refused.StatusCode == expected, $"{caseId}: the reconnect's upgrade answered {refused.StatusCode}, expected {expected}.");
            Assert.Equal(admittedBefore, await database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));

            return;
        }

        await using var socket = await watch.View.ConnectSyncAsync(context.World.Host.Client, watch.SpaceId);

        if (StillWritingRows.Contains(caseId, StringComparer.Ordinal))
        {
            var replica = await SyncWatch.JoinAsync(socket, watch.TaskId);
            var change = replica.Insert(0, watch.HeldText);

            await socket.SendAsync(SyncWire.Changes(watch.TaskId, [change.Encoded.ToArray()], replica.Version.Encoded.ToArray()));

            var answer = (await socket.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1];

            Assert.Equal(0, answer.GetProperty("refused").GetArrayLength());
            Assert.Equal(admittedBefore + 1, await database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));

            return;
        }

        await socket.SendAsync(watch.HeldFrame());

        var refusal = (await socket.ReceiveUntilAsync(SyncFrameTypes.Refused))[^1];

        Assert.Equal(Yello.Contracts.ProblemTypes.InsufficientRole, SyncWire.StringIn(refusal, "problem"));
        Assert.Equal(admittedBefore, await database.DescriptionChangeCountAsync(watch.SpaceId, watch.TaskId));
    }

    private static async Task<bool> DescriptionHoldsAsync(ProductActor reader, SyncWatch watch, string text)
    {
        var read = await reader.SendAsync(IsolationSurface.Session, HttpMethod.Get, TaskDescriptionWire.Of(watch.SpaceId, watch.TaskId));

        Assert.True(read.StatusCode == HttpStatusCode.OK, $"The description read answered {read.StatusCode}.");

        return (TaskDescriptionWire.TextIn(read.Body) ?? string.Empty).Contains(text, StringComparison.Ordinal);
    }
}
