using System.Data.Common;
using System.Net;
using Microsoft.Data.SqlClient;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Projects;
using Yello.Tests.Shared;
using Yello.Tests.Slices.Tasks;

namespace Yello.Tests.Slices.Projects;

/// <summary>
/// A retry never applies a write twice, and never tells a client its own successful write failed: two first uses of one
/// key at one below the bound both answer the one creation, and a keyed create the client abandoned while it was held is
/// applied exactly once when retried.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both overlaps are held, never hoped for.</b> The test takes the Space's Projects-per-Space application lock on a
/// connection of its own, which every creation takes before it counts, and waits until the requests are blocked on a lock
/// before it lets go. No case sleeps.
/// </para>
/// <para>
/// <b>Below the bound the loser still loses on the record's unique index</b> and answers <c>409
/// idempotency-key-in-flight</c> with its row rolled back (<c>A_concurrent_first_use_of_one_key_is_applied_once_and_the_loser_answered_409</c>).
/// The repeated lookup belongs on the path where the count refuses: repeated after every count, it would turn that loser
/// into a replay, and the rolled-back creation could no longer be driven.
/// </para>
/// </remarks>
public sealed partial class ProjectEndpointTests
{
    /// <summary>
    /// With 49 Projects, the same Account sends one keyed create on its Session and on its Token while the bound's lock is
    /// held. Released, the first creates the 50th; the second counts 50, finds the first's record, and answers the same
    /// <c>201</c> body and <c>Location</c> - never <c>409 bound-reached</c> for a write that succeeded. The Space holds 50,
    /// one of that name.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "NFR-5")]
    [Trait("Requirement", "AR-25")]
    public async Task Two_first_uses_of_one_key_at_one_below_the_bound_both_answer_the_one_creation()
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        Actor? owner = null;
        WireResponse[] answers = [];
        var key = Guid.NewGuid().ToString("D");

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);

            await SeedProjectsAsync(database, owner.SpaceId, ProjectsPerSpace - 1);

            await using var holder = await database.OpenForSpaceAsync(owner.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);
            await using var held = await holder.BeginTransactionAsync(cancellationToken);

            await HoldProjectsPerSpaceLockAsync(holder, held, owner.SpaceId, cancellationToken);

            var racing = Task.WhenAll(
                CreateOnAsync(IsolationSurface.Session, owner, token, "The fiftieth, sent twice", key),
                CreateOnAsync(IsolationSurface.ApiToken, owner, token, "The fiftieth, sent twice", key));

            await TaskWire.WaitUntilBlockedOnALockAsync(observer, 2, racing, cancellationToken);

            await held.RollbackAsync(cancellationToken);

            answers = await racing;
        });

        Assert.NotNull(owner);
        Assert.Equal(2, answers.Length);
        Assert.All(answers, answer => Assert.True(answer.StatusCode == HttpStatusCode.Created, $"{answer.StatusCode} {answer.Body}"));
        Assert.Equal(answers[0].Body, answers[1].Body);
        Assert.Equal(answers[0].Header("Location"), answers[1].Header("Location"));

        var rows = await ProjectRowsAsync(database, owner.SpaceId);

        Assert.Equal(ProjectsPerSpace, rows.Count);
        Assert.Single(rows, row => row.Name == "The fiftieth, sent twice");
        Assert.Empty(await RefusalKindsAsync(database, owner.AccountId, owner.SpaceId));
    }

    /// <summary>
    /// A keyed create on the Token surface is held inside its transaction at the bound's lock, and the client gives up.
    /// Once the lock is released, the same key is retried until it is no longer in flight: the answer is <c>201</c>, and
    /// the Space holds exactly one row of that name - whether the abandoned attempt committed (the retry replays it) or
    /// rolled back (the retry is a first use).
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b> The endpoint commits without the request's token once it has
    /// returned, so either outcome is possible, and both must hold.</remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Requirement", "NFR-5")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "P-10")]
    [Trait("Requirement", "FR-38")]
    public async Task A_keyed_create_abandoned_while_held_and_retried_is_applied_exactly_once()
    {
        var database = Available();
        var cancellationToken = TestContext.Current.CancellationToken;
        Actor? owner = null;
        WireResponse? retried = null;
        var attempts = 0;
        var key = Guid.NewGuid().ToString("D");

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);

            await using var holder = await database.OpenForSpaceAsync(owner.SpaceId, cancellationToken);
            await using var observer = await database.OpenWithoutSpaceContextAsync(cancellationToken);

            await using (var held = await holder.BeginTransactionAsync(cancellationToken))
            {
                await HoldProjectsPerSpaceLockAsync(holder, held, owner.SpaceId, cancellationToken);

                using var abandon = new CancellationTokenSource();
                var abandoned = SendAbandonableCreateAsync(client, token, owner.SpaceId, "Timed out once", key, abandon.Token);

                await TaskWire.WaitUntilBlockedOnALockAsync(observer, 1, abandoned, cancellationToken);

                await abandon.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);

                await held.RollbackAsync(cancellationToken);
            }

            await WaitUntilNoRequestIsBlockedAsync(observer, cancellationToken);

            // Which of the two outcomes this run met, for the record; the assertions below hold for both.
            var committedBeforeRetry = (await ProjectRowsAsync(database, owner.SpaceId)).Count;
            TestContext.Current.TestOutputHelper?.WriteLine(
                committedBeforeRetry == 0 ? "The abandoned create rolled back; the retry is a first use." : "The abandoned create committed; the retry is a replay.");

            // Bounded, and each attempt is a request: the abandoned attempt's own transaction may still be finishing.
            do
            {
                await WaitUntilNoRequestIsBlockedAsync(observer, cancellationToken);
                retried = await CreateWithTokenAsync(owner, token, owner.SpaceId, "Timed out once", key);
                attempts++;
            }
            while (attempts < 10 && retried.StatusCode == HttpStatusCode.Conflict && Problem(retried)?.Type == ProblemTypes.IdempotencyKeyInFlight);
        });

        Assert.NotNull(owner);
        Assert.True(retried?.StatusCode == HttpStatusCode.Created, $"After {attempts} attempt(s): {retried?.StatusCode} {retried?.Body}");
        Assert.Equal(["Timed out once"], (await ProjectRowsAsync(database, owner.SpaceId)).Select(row => row.Name));
    }

    private static async Task HoldProjectsPerSpaceLockAsync(SqlConnection holder, DbTransaction held, Guid spaceId, CancellationToken cancellationToken)
    {
        await using DbCommand command = holder.CreateCommand();

        command.Transaction = held;
        command.CommandText = "EXEC sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction'";
        command.Parameters.Add(new SqlParameter("@resource", $"Yello/ProjectsPerSpace/{spaceId:D}"));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// A script's keyed create sent on the shared client with a cancellation of its own, so the test can give up on it the
    /// way a client that timed out does.
    /// </summary>
    private static async Task<WireResponse> SendAbandonableCreateAsync(HttpClient client, string token, Guid spaceId, string name, string key, CancellationToken abandon)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ProjectRoutes.ListIn(spaceId), UriKind.Relative))
        {
            Content = NameBody(name),
        };

        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        request.Headers.TryAddWithoutValidation(Idempotency.HeaderName, key);

        using var response = await client.SendAsync(request, abandon);

        return await WireResponse.ReadAsync(response);
    }

    private static async Task WaitUntilNoRequestIsBlockedAsync(SqlConnection observer, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);

        while (await BlockedRequestsAsync(observer, cancellationToken) > 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "A request stayed blocked on a lock after the hold was released.");
        }
    }

    private static async Task<int> BlockedRequestsAsync(SqlConnection observer, CancellationToken cancellationToken)
    {
        await using var command = observer.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE database_id = DB_ID() AND blocking_session_id <> 0";

        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
