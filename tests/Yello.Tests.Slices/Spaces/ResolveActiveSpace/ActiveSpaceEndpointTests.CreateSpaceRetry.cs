using System.Net;
using Xunit;
using Yello.Contracts;
using Yello.Tests.Shared;

namespace Yello.Tests.Slices.Spaces.ResolveActiveSpace;

/// <summary>
/// Space creation's Account-scoped key under overlap: two first uses of one key at one below the bound both answer the
/// one creation, and below the bound the loser's Space, Membership and Statuses are rolled back.
/// </summary>
/// <remarks>
/// <para>
/// <b>The overlap is held on the Account's own application lock</b> (<see cref="SpacesPerAccountLockOf"/>), which the
/// creation takes after its key lookup and holds to its commit. Both requests look the key up, find nothing, and queue on
/// the lock; the test waits until both are blocked, then lets go.
/// </para>
/// <para>
/// <b>Rows rolled back, checked by what the schema allows.</b> A Status cannot outlive its Space
/// (<c>FK_StatusDefinition_Space_SpaceId</c>), nor a Membership (<c>FK_Membership_Space_SpaceId</c>), so one Space of the
/// name and the Account's Membership count say the loser left nothing behind.
/// </para>
/// </remarks>
public sealed partial class ActiveSpaceEndpointTests
{
    /// <summary>
    /// An Account holding 49 Memberships sends one keyed creation from two Sessions while its lock is held. Released, the
    /// first creates the 50th; the second counts 50, finds the first's record, and answers the same <c>201</c> body and
    /// <c>Location</c> - never <c>409 bound-reached</c> for a creation that succeeded. The Account holds 50, one Space of
    /// that name.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC4 - the Account-scoped key lookup is not repeated after the bound count, so the second same-key first use at 49 answers 409 bound-reached")]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "NFR-5")]
    [Trait("Requirement", "AR-25")]
    public async Task Two_first_uses_of_one_creation_key_at_49_both_answer_the_one_Space()
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = RandomAddress();
        var name = "Sent twice at forty-nine " + Suffix();
        var key = Guid.NewGuid().ToString("D");
        var accountId = Guid.Empty;
        WireResponse[] answers = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var first = await SignedInAsync(client, address);
            var second = await SignedInWithoutRegisteringAsync(client, address);

            accountId = await AccountIdOfAsync(database, address);
            await SeedMembershipsAsync(database, accountId, SpacesPerAccount - 2);

            await first.FetchAntiforgeryTokenAsync();
            await second.FetchAntiforgeryTokenAsync();

            await using var holder = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, SpacesPerAccountLockOf(accountId), cancellationToken);

            var racing = Task.WhenAll(CreateSpaceAsync(first, name, key), CreateSpaceAsync(second, name, key));

            await Tasks.TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, racing, cancellationToken);

            await held.CommitAsync(cancellationToken);

            answers = await racing;
        });

        Assert.Equal(2, answers.Length);
        Assert.All(answers, answer => Assert.True(answer.StatusCode == HttpStatusCode.Created, $"{answer.StatusCode} {answer.Body}"));
        Assert.Equal(answers[0].Body, answers[1].Body);
        Assert.Equal(answers[0].Header("Location"), answers[1].Header("Location"));
        Assert.Equal(SpacesPerAccount, await MembershipCountOfAsync(database, accountId));
        Assert.Single(await SpaceIdsNamedAsync(database, name));
    }

    /// <summary>
    /// Below the bound, two first uses of one creation key overlap on the Account's lock. Released, the first commits its
    /// Space and its record; the second creates its Space, Membership and Statuses, loses on the record's unique index,
    /// answers <c>409 idempotency-key-in-flight</c> with no <c>Location</c>, and every row it saved is rolled back.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b> It is the creation saved and then rolled back that no test
    /// drove before.</remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "AR-25")]
    public async Task A_creation_that_loses_its_key_below_the_bound_rolls_back_its_Space_Membership_and_Statuses()
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        var address = RandomAddress();
        var name = "Sent twice below the bound " + Suffix();
        var key = Guid.NewGuid().ToString("D");
        var accountId = Guid.Empty;
        WireResponse[] answers = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var first = await SignedInAsync(client, address);
            var second = await SignedInWithoutRegisteringAsync(client, address);

            accountId = await AccountIdOfAsync(database, address);

            await first.FetchAntiforgeryTokenAsync();
            await second.FetchAntiforgeryTokenAsync();

            await using var holder = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await TakeApplicationLockAsync(holder, held, SpacesPerAccountLockOf(accountId), cancellationToken);

            var racing = Task.WhenAll(CreateSpaceAsync(first, name, key), CreateSpaceAsync(second, name, key));

            await Tasks.TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, racing, cancellationToken);

            await held.CommitAsync(cancellationToken);

            answers = await racing;
        });

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], answers.Select(answer => answer.StatusCode).Order());

        var loser = answers.Single(answer => answer.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(ProblemTypes.IdempotencyKeyInFlight, ProblemType(loser));
        Assert.Null(loser.Header("Location"));

        // The Personal Space and the one creation that committed.
        Assert.Equal(2, await MembershipCountOfAsync(database, accountId));
        Assert.Single(await SpaceIdsNamedAsync(database, name));
    }
}
