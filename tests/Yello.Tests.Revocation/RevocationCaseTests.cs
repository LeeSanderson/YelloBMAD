using System.Net;
using Xunit;
using Yello.Contracts.Spaces;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// SM-2's request-path half on both surfaces: when a credential is ended or narrowed - sign-out, Token
/// revocation, Membership removal, Space deletion, Account deletion, Role change - the very next
/// request on each surface reflects it, with no tolerance. AC9, AC10; V-3, I-10, I-11, I-12; NFR-2.
/// </summary>
/// <remarks>
/// <para>
/// <b>One generated theory over <see cref="RevocationCases"/></b>, <c>cases x surfaces</c>, held by the
/// same both-surfaces gap gate as the isolation list. The story-1.9 ATDD scaffolds REV-001 to REV-008
/// were one fact per event, each looping both surfaces; on activation they became the rows.
/// </para>
/// <para>
/// <b>Every case ends with its log slice checked</b> for every secret the world has held (I-17,
/// AC10), anchored on the Host's own request-finished lines for the case.
/// </para>
/// </remarks>
/// <param name="fixture">The class's world.</param>
[Trait("Suite", "Revocation")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AR-35")]
[Trait("Requirement", "NFR-2")]
[Trait("Requirement", "FR-34")]
[Trait("Requirement", "FR-36")]
[Trait("Requirement", "AD-4")]
public sealed class RevocationCaseTests(RevocationWorldFixture fixture) : IClassFixture<RevocationWorldFixture>
{
    /// <summary>
    /// Every revocation row on every surface.
    /// </summary>
    public static IEnumerable<TheoryDataRow<string, IsolationSurface>> Rows => RevocationCases.CrossProduct;

    /// <summary>
    /// 1.9-REV-000 / AC1 - every revocation case declares what every surface gets; the gate is the
    /// isolation list's, generic over this list.
    /// </summary>
    [Fact]
    public void Every_revocation_case_declares_an_expectation_for_every_surface()
    {
        // Vacuity guard: the fourteen rows the ownership transfer joined, and three surfaces.
        Assert.True(RevocationCases.All.Count >= 15, $"Expected at least fifteen revocation rows; found {RevocationCases.All.Count}.");
        Assert.True(Enum.GetValues<IsolationSurface>().Length >= 3, "The two HTTP surfaces and the sync channel.");

        Assert.Equal([], SurfaceGaps.Find(RevocationCases.All, @case => @case.Id, @case => @case.Expectations));
    }

    /// <summary>
    /// SM-2 is judged on 100% of the tested cases, so no revocation row is skipped or pending.
    /// </summary>
    [Fact]
    [Trait("Requirement", "SM-2")]
    public void No_revocation_row_is_skipped()
    {
        Assert.NotEmpty(RevocationCases.All);
        Assert.Equal([], RevocationCases.All.Where(@case => @case.Skip is not null).Select(@case => @case.Id));
        Assert.Equal([], RevocationCases.CrossProduct.Where(row => row.Skip is not null).Select(row => row.TestDisplayName));
    }

    /// <summary>
    /// The live-session clause is measured on every product-driven row and on no raw-SQL row: the raw-SQL rows publish
    /// nothing, so a push cannot reach them.
    /// </summary>
    [Fact]
    [Trait("Requirement", "SM-2")]
    public void The_pushed_rows_are_the_product_driven_rows_and_include_the_ownership_transfer()
    {
        string[] pushed =
        [
            "REV-ENDED-BY-HOLDER", "REV-SIGN-OUT-LEAVES-TOKEN", "REV-SPACE-DELETED-BY-OWNER", "REV-MEMBERSHIP-REMOVED-BY-ADMIN",
            "REV-LEFT-THE-SPACE", "REV-ACCOUNT-DELETED-BY-HOLDER", "REV-ROLE-CHANGED-BY-OWNER", "REV-DEMOTED-TO-VIEWER-BY-OWNER",
            "REV-OWNERSHIP-TRANSFERRED",
        ];

        Assert.Equal(pushed.Order(StringComparer.Ordinal), RevocationCases.PushedRows.Select(row => row.Id).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(RevocationCases.PushedRows, row => row.Id is "REV-MEMBERSHIP-REMOVED" or "REV-SPACE-DELETED" or "REV-ACCOUNT-DELETED" or "REV-ROLE-CHANGED");
    }

    /// <summary>
    /// The three Token-narrowing rows trace to FR-36 (the Role at the time each request is evaluated) and NFR-2 on every
    /// surface's generated row.
    /// </summary>
    [Fact(Skip = "red: AC8 - the rows carry no Requirement traits yet: add a Requirements column emitted with WithTrait, as Assumption is")]
    [Trait("Requirement", "FR-36")]
    public void The_token_narrowing_rows_carry_FR_36_and_NFR_2_on_every_surface()
    {
        string[] narrowing = ["REV-DEMOTED-TO-VIEWER-BY-OWNER", "REV-ROLE-CHANGED-BY-OWNER", "REV-OWNERSHIP-TRANSFERRED"];

        foreach (var id in narrowing)
        {
            var rows = RevocationCases.CrossProduct.Where(row => (row.TestDisplayName ?? string.Empty).StartsWith(id + " /", StringComparison.Ordinal)).ToList();

            Assert.Equal(Enum.GetValues<IsolationSurface>().Length, rows.Count);
            Assert.All(rows, row => Assert.Contains("FR-36", row.Traits?.GetValueOrDefault("Requirement") ?? []));
            Assert.All(rows, row => Assert.Contains("NFR-2", row.Traits?.GetValueOrDefault("Requirement") ?? []));
        }
    }

    /// <summary>
    /// Every row's Sync step holds an unsent edit across its event and, where the event is pushed, a change in flight at
    /// the act. After the event the held edit is not answered and not persisted on the ended connection, a reconnect that
    /// resends the text gets what the row's outcome dictates, and a remaining Member never reads it. The rolled-back
    /// removal persists its held edit.
    /// </summary>
    /// <param name="caseId">The row.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC3 - the events do not call SyncWatch.ActStartingAsync before their act or SyncWatch.RemainsAfter for the remaining Member yet")]
    [MemberData(nameof(HeldEditRows))]
    [Trait("Requirement", "SM-2")]
    public async Task A_held_edit_never_reaches_the_Space_once_the_event_ends_the_channel(string caseId)
    {
        var world = fixture.World;
        var @case = RevocationCases.Named(caseId);
        var cursor = await world.Host.LogCursorAsync();
        var context = new RevocationContext(world, await world.NewActorAsync());

        await RevocationCases.OpenTheChannelAsync(context);
        await SyncWatch.HoldEditsAcrossAsync(context);
        await @case.Expectations[IsolationSurface.Sync].Event(context);
        await RevocationCases.VerifyHeldEditAsync(context, @case);

        await AssertLogSliceHoldsNoSecretAsync(world, cursor);
    }

    /// <summary>
    /// The rows that hold a socket across their event.
    /// </summary>
    public static IEnumerable<TheoryDataRow<string>> HeldEditRows => RevocationCases.HeldEditRows;

    /// <summary>
    /// Story 3.4 AC14, Q8 (a) (written by its ATDD run) - <c>REV-SPACE-DELETED-BY-OWNER</c> carries the assumption it
    /// rests on (PRD §12 #2) as a row, emitted as an <c>Assumption</c> trait on the generated row for each surface, so
    /// <c>--filter "Assumption~PRD-12"</c> selects it. Activated by story 3.4: the column is
    /// <see cref="RevocationCase.Assumption"/>, emitted with <c>WithTrait</c>.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-4")]
    public void The_deletion_row_carries_its_assumption_as_a_trait_on_both_surfaces()
    {
        Assert.Equal("PRD-12-2", RevocationCases.Named("REV-SPACE-DELETED-BY-OWNER").Assumption);

        var rows = RevocationCases.CrossProduct.Where(row => (row.TestDisplayName ?? string.Empty).StartsWith("REV-SPACE-DELETED-BY-OWNER /", StringComparison.Ordinal)).ToList();

        Assert.Equal(Enum.GetValues<IsolationSurface>().Length, rows.Count);
        Assert.All(rows, row => Assert.Contains("PRD-12-2", row.Traits?.GetValueOrDefault("Assumption") ?? []));
    }

    /// <summary>
    /// 1.9-REV-001 to REV-008, as rows: after the row's event, the very next request on the surface
    /// answers as the row says.
    /// </summary>
    /// <param name="caseId">The row.</param>
    /// <param name="surface">The surface.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(Rows))]
    public Task The_very_next_request_on_each_surface_reflects_the_event(string caseId, IsolationSurface surface) =>
        RunAsync(RevocationCases.Named(caseId), surface);

    private async Task RunAsync(RevocationCase @case, IsolationSurface surface)
    {
        var world = fixture.World;
        var caseId = @case.Id;

        Assert.True(@case.Expectations.TryGetValue(surface, out var step), $"{caseId} has no expectation for {surface}: a gap, not a choice.");

        // The cursor comes first, so the slice holds the fresh Account's registration, sign-in and Token
        // issue - the requests that carry the password, the cookie and the plaintext AC10 is about.
        var cursor = await world.Host.LogCursorAsync();
        var context = new RevocationContext(world, await world.NewActorAsync());

        if (surface == IsolationSurface.Sync)
        {
            await RevocationCases.OpenTheChannelAsync(context);
        }
        else
        {
            // The anchor: the same credential succeeds on the same request first.
            var before = await context.Actor.SendAsync(surface, HttpMethod.Get, SpaceRoutes.ActiveOf(context.Actor.SpaceId));
            Assert.True(before.StatusCode == HttpStatusCode.OK, $"{caseId} / {surface}: the credential did not work before the event: {before.StatusCode} {before.Body}");
        }

        await step.Event(context);
        await step.Next.VerifyAsync(context, surface);

        await AssertLogSliceHoldsNoSecretAsync(world, cursor);
    }

    /// <summary>
    /// I-17 / AC10: the case's log slice holds no secret any actor in the world has held. Anchored on the
    /// Host's own request-finished lines, so an empty slice cannot pass.
    /// </summary>
    private static async Task AssertLogSliceHoldsNoSecretAsync(RevocationWorld world, HostLogCursor cursor)
    {
        var slice = await world.Host.LogSinceAsync(cursor);

        Assert.Contains("Request finished", slice, StringComparison.Ordinal);
        Assert.NotEmpty(world.Secrets);

        // Counted, never printed: a failure message that quoted the secret would be the leak.
        var leaked = world.Secrets.Count(secret => slice.Contains(secret, StringComparison.Ordinal));

        Assert.True(leaked == 0, $"The Host logged {leaked} secret(s) for this case (AC10, spine :274).");
    }
}
