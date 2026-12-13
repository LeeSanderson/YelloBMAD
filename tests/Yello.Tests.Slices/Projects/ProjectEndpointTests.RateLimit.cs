using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.ApiTokens;
using Yello.Contracts.Projects;
using Yello.Contracts.Spaces;
using Yello.Tests.Shared;
using Yello.Host.ApiTokens;
using Yello.Host.Sessions;

namespace Yello.Tests.Slices.Projects;

/// <summary>
/// The per-Token rate limit over the wire: a Token over its rate is refused with the uniform <c>429</c> and a
/// <c>Retry-After</c>, before any Space work; the partition is the Token, so another Space's Token, a sibling Token and
/// the Session are served while one Token is limited; a refused keyed write retried on a sibling Token is applied once;
/// and the refusal line is throttled to one per partition per window.
/// </summary>
/// <remarks>
/// <para>
/// <b>A Host of its own per case</b> (<see cref="HostProcess.RunAsync(string, IReadOnlyDictionary{string, string}, Func{HttpClient, Task})"/>),
/// never the class's pool: the case lowers the Token limit, which the pool refuses to hold per case, and the log is
/// the evidence for the refusal line, which a pooled Host does not return. The database is still the class's own.
/// </para>
/// <para>
/// <b>No wall clock.</b> The limit is lowered to a few permits, so a Token is exhausted in a few requests. A fixed
/// window starts at its partition's first request, so every request of a case falls in one window; <c>Retry-After</c>
/// is asserted within <c>1..60</c>, never as an exact number. No case waits for a window to end.
/// </para>
/// <para>
/// <b>The retry case rests on the key's namespace</b> being (Space, Account): two Tokens of one Account in one Space
/// share it, so a sibling Token's retry is a replay of the first Token's record.
/// </para>
/// </remarks>
public sealed partial class ProjectEndpointTests
{
    private const string RateLimitedTitle = "Too many requests.";

    private const string RefusedMarker = "RateLimitRefused";

    private static readonly string TokenEnvironmentSetting = TokenRateLimit.PermitsPerWindowConfigurationKey.Replace(":", "__", StringComparison.Ordinal);

    private static readonly string CredentialEnvironmentSetting = CredentialHashingRateLimit.PermitsPerWindowConfigurationKey.Replace(":", "__", StringComparison.Ordinal);

    private const int LongestRetryAfterSeconds = 60;

    /// <summary>
    /// Over its limit, a Token is refused <c>429 rate-limited</c> on a read and a write alike, with <c>Retry-After</c> in
    /// whole seconds within the window, no <c>traceId</c>, no <c>Yello-Role</c> and no identifier. The refused write
    /// applied nothing, and nothing was recorded as a refusal - not for its own Space and not for a foreign Space the
    /// exhausted Token asked for. Anchor: the first three requests are served.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "NFR-5")]
    [Trait("Requirement", "P-9")]
    [Trait("Requirement", "AD-3")]
    public async Task A_Token_over_its_limit_is_refused_429_with_Retry_After_and_nothing_is_applied_or_recorded()
    {
        var database = Available();
        Actor? owner = null;
        Actor? stranger = null;
        IssuedToken? issued = null;
        var served = new List<WireResponse>();
        WireResponse? refusedWrite = null;
        WireResponse? refusedForeign = null;

        await HostProcess.RunAsync(fixture.ConnectionString!, TokenLimited(3), async client =>
        {
            owner = await RegisterAsync(client, database);
            stranger = await RegisterAsync(client, database);
            issued = await IssueTokenWithIdAsync(owner, owner.SpaceId, "limited script");

            served.Add(await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), issued.Token));
            served.Add(await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), issued.Token));
            served.Add(await CreateWithTokenAsync(owner, issued.Token, owner.SpaceId, "Counted"));

            refusedWrite = await CreateWithTokenAsync(owner, issued.Token, owner.SpaceId, "Refused");
            refusedForeign = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(stranger.SpaceId), issued.Token);
        });

        Assert.NotNull(owner);
        Assert.NotNull(stranger);
        Assert.NotNull(issued);
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Created], served.Select(answer => answer.StatusCode));

        foreach (var refused in new[] { refusedWrite!, refusedForeign! })
        {
            AssertRateLimited(refused);
            Assert.DoesNotContain(issued.Id.ToString("D", CultureInfo.InvariantCulture), refused.Body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(owner.SpaceId.ToString("D", CultureInfo.InvariantCulture), refused.Body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(stranger.SpaceId.ToString("D", CultureInfo.InvariantCulture), refused.Body, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(refusedWrite!.Body, refusedForeign!.Body);
        Assert.Equal(["Counted"], (await ProjectRowsAsync(database, owner.SpaceId)).Select(row => row.Name));
        Assert.Empty(await RefusalKindsAsync(database, owner.AccountId, owner.SpaceId));
        Assert.Empty(await RefusalKindsAsync(database, owner.AccountId, stranger.SpaceId));
    }

    /// <summary>
    /// The per-Token refusal's body is byte-identical to the credential limit's, and each refusal writes one
    /// <c>RateLimitRefused</c> line naming its own limit. Anchor: the Token's first request is served.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AR-39")]
    [Trait("Requirement", "AR-25")]
    public async Task The_Token_refusal_is_the_credential_refusals_body_and_each_line_names_its_limit()
    {
        var database = Available();
        WireResponse? first = null;
        WireResponse? tokenRefused = null;
        WireResponse? credentialRefused = null;

        var settings = TokenLimited(1);

        // Registration and sign-in spend two of the three credential permits; the third wrong sign-in is the first refused.
        settings[CredentialEnvironmentSetting] = "3";

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, settings, async client =>
        {
            var owner = await RegisterAsync(client, database);
            var issued = await IssueTokenWithIdAsync(owner, owner.SpaceId, "one request");

            first = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), issued.Token);
            tokenRefused = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), issued.Token);

            // Bounded: a limiter that never refuses fails on the assertion below, not by hanging.
            for (var attempt = 0; attempt < 10 && credentialRefused?.StatusCode != HttpStatusCode.TooManyRequests; attempt++)
            {
                credentialRefused = await owner.Session.SignInAsync($"nobody-{Guid.NewGuid():N}@yello.test", "not-the-password-1!");
            }
        });

        Assert.Equal(HttpStatusCode.OK, first?.StatusCode);
        AssertRateLimited(tokenRefused!);
        Assert.Equal(HttpStatusCode.TooManyRequests, credentialRefused?.StatusCode);
        Assert.Equal(credentialRefused!.Body, tokenRefused!.Body);
        Assert.Equal(credentialRefused.ContentType, tokenRefused.ContentType);

        var lines = RefusalLines(log);

        Assert.Equal(2, lines.Count);
        Assert.Single(lines, line => line.Contains(TokenRateLimit.LimitName, StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains(CredentialHashingRateLimit.PolicyName, StringComparison.Ordinal));
    }

    /// <summary>
    /// The limit is partitioned per Token: while Token A is refused, Token B of another Account and Space, Token A2 of the
    /// same Account and Space, and the same Account's Session are all served, the Session however often it asks. A's
    /// repeated refusals write one <c>RateLimitRefused</c> line naming the Token limit, and no line carries a bearer value,
    /// a Token id or a Space id. Anchor: A's first three requests are served.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "P-9")]
    [Trait("Requirement", "AR-25")]
    [Trait("Requirement", "AR-39")]
    [Trait("Requirement", "AR-34")]
    public async Task One_Tokens_limit_leaves_another_Spaces_Token_a_sibling_Token_and_the_Session_served()
    {
        var database = Available();
        Actor? owner = null;
        Actor? other = null;
        var tokens = new List<IssuedToken>();
        var anchors = new List<WireResponse>();
        var refusedA = new List<WireResponse>();
        WireResponse? servedB = null;
        WireResponse? servedA2 = null;
        var servedSession = new List<WireResponse>();

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, TokenLimited(3), async client =>
        {
            owner = await RegisterAsync(client, database);
            other = await RegisterAsync(client, database);

            var a = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A");
            var a2 = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A2");
            var b = await IssueTokenWithIdAsync(other, other.SpaceId, "token B");

            tokens.AddRange([a, a2, b]);

            for (var request = 0; request < 3; request++)
            {
                anchors.Add(await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), a.Token));
            }

            for (var request = 0; request < 3; request++)
            {
                refusedA.Add(await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), a.Token));
            }

            servedB = await other.Session.GetWithTokenAsync(ProjectRoutes.ListIn(other.SpaceId), b.Token);
            servedA2 = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), a2.Token);

            for (var request = 0; request < 6; request++)
            {
                servedSession.Add(await owner.Session.GetAsync(ProjectRoutes.ListIn(owner.SpaceId)));
            }
        });

        Assert.NotNull(owner);
        Assert.NotNull(other);
        Assert.All(anchors, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Assert.All(refusedA, AssertRateLimited);
        Assert.Equal(HttpStatusCode.OK, servedB?.StatusCode);
        Assert.Equal(HttpStatusCode.OK, servedA2?.StatusCode);
        Assert.All(servedSession, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));

        var line = Assert.Single(RefusalLines(log));

        Assert.Contains(TokenRateLimit.LimitName, line, StringComparison.Ordinal);

        // No bearer value and no Token id anywhere in the log. A Space id is logged by Space resolution on every served
        // request, so it is held out of the refusal line only.
        string[] secrets =
        [
            .. tokens.Select(token => token.Token),
            .. tokens.Select(token => token.Id.ToString("D", CultureInfo.InvariantCulture)),
        ];

        Assert.Equal([], secrets.Where(secret => log.Contains(secret, StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(owner.SpaceId.ToString("D", CultureInfo.InvariantCulture), line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(other.SpaceId.ToString("D", CultureInfo.InvariantCulture), line, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A bearer that matches no Token continues unauthenticated and is answered the no-credential <c>401</c> however many
    /// times it is sent: it has no Token id, so it never meets the per-Token limiter. The Session beside it is served.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b> It keeps the limiter off unauthenticated traffic once it exists.</remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AR-25")]
    public async Task A_bearer_that_matches_no_Token_is_answered_401_past_the_Token_limit_and_never_429()
    {
        var database = Available();
        var unmatched = new List<WireResponse>();
        var session = new List<WireResponse>();

        await HostProcess.RunAsync(fixture.ConnectionString!, TokenLimited(2), async client =>
        {
            var owner = await RegisterAsync(client, database);
            var guessed = "yello_pat_" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

            for (var request = 0; request < 5; request++)
            {
                unmatched.Add(await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), guessed));
                session.Add(await owner.Session.GetAsync(ProjectRoutes.ListIn(owner.SpaceId)));
            }
        });

        Assert.Equal(5, unmatched.Count);
        Assert.All(unmatched, answer => Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode));
        Assert.All(session, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
    }

    /// <summary>
    /// A keyed create refused <c>429</c> applied nothing, so retrying it on a sibling Token of the same Account and Space
    /// is a replay of the first, served attempt: the original <c>201</c> body and <c>Location</c>, and one row.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "P-10")]
    public async Task A_keyed_create_refused_429_and_retried_on_a_sibling_Token_replays_the_original_and_applies_once()
    {
        var database = Available();
        Actor? owner = null;
        WireResponse? original = null;
        WireResponse? anchor = null;
        WireResponse? refused = null;
        WireResponse? retried = null;
        var key = Guid.NewGuid().ToString("D");

        await HostProcess.RunAsync(fixture.ConnectionString!, TokenLimited(2), async client =>
        {
            owner = await RegisterAsync(client, database);
            var a = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A");
            var a2 = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A2");

            original = await CreateWithTokenAsync(owner, a.Token, owner.SpaceId, "Retried after a refusal", key);
            anchor = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), a.Token);
            refused = await CreateWithTokenAsync(owner, a.Token, owner.SpaceId, "Retried after a refusal", key);
            retried = await CreateWithTokenAsync(owner, a2.Token, owner.SpaceId, "Retried after a refusal", key);
        });

        Assert.NotNull(owner);
        Assert.True(original?.StatusCode == HttpStatusCode.Created, $"{original?.StatusCode} {original?.Body}");
        Assert.Equal(HttpStatusCode.OK, anchor?.StatusCode);
        AssertRateLimited(refused!);
        Assert.Equal(HttpStatusCode.Created, retried?.StatusCode);
        Assert.Equal(original!.Body, retried!.Body);
        Assert.Equal(original.Header("Location"), retried.Header("Location"));
        Assert.Equal(["Retried after a refusal"], (await ProjectRowsAsync(database, owner.SpaceId)).Select(row => row.Name));
    }

    /// <summary>
    /// A new key first sent while its Token is refused records nothing, so the same key on a sibling Token is a first use:
    /// <c>201</c>, applied once. Anchor: Token A's one permitted request is served.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "P-10")]
    public async Task A_new_key_first_sent_while_refused_is_a_first_use_on_a_sibling_Token_and_applies_once()
    {
        var database = Available();
        Actor? owner = null;
        WireResponse? anchor = null;
        WireResponse? refused = null;
        WireResponse? retried = null;
        var key = Guid.NewGuid().ToString("D");

        await HostProcess.RunAsync(fixture.ConnectionString!, TokenLimited(1), async client =>
        {
            owner = await RegisterAsync(client, database);
            var a = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A");
            var a2 = await IssueTokenWithIdAsync(owner, owner.SpaceId, "token A2");

            anchor = await owner.Session.GetWithTokenAsync(ProjectRoutes.ListIn(owner.SpaceId), a.Token);
            refused = await CreateWithTokenAsync(owner, a.Token, owner.SpaceId, "First sent while refused", key);
            retried = await CreateWithTokenAsync(owner, a2.Token, owner.SpaceId, "First sent while refused", key);
        });

        Assert.NotNull(owner);
        Assert.Equal(HttpStatusCode.OK, anchor?.StatusCode);
        AssertRateLimited(refused!);
        Assert.True(retried?.StatusCode == HttpStatusCode.Created, $"{retried?.StatusCode} {retried?.Body}");
        Assert.Equal(["First sent while refused"], (await ProjectRowsAsync(database, owner.SpaceId)).Select(row => row.Name));
    }

    /// <summary>
    /// The resolved Token limit is logged at startup, and an unusable configured value is reported naming its key, as the
    /// credential limit's is.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Requirement", "FR-38")]
    public async Task The_resolved_Token_limit_is_logged_at_startup_and_an_unusable_value_is_reported()
    {
        _ = Available();

        var settings = new Dictionary<string, string>(Configured, StringComparer.Ordinal)
        {
            [TokenEnvironmentSetting] = "many",
        };

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, settings, _ => Task.CompletedTask);
        var lines = log.Split('\n');

        Assert.Contains(lines, line => line.Contains(TokenRateLimit.PermitsPerWindowConfigurationKey, StringComparison.Ordinal) && line.Contains("'many'", StringComparison.Ordinal));
        Assert.Contains(lines, line =>
            line.Contains(TokenRateLimit.DefaultPermitsPerWindow.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            && line.Contains("Token", StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string> TokenLimited(int permits) =>
        new(Configured, StringComparer.Ordinal)
        {
            [TokenEnvironmentSetting] = permits.ToString(CultureInfo.InvariantCulture),
        };

    private static void AssertRateLimited(WireResponse refused)
    {
        Assert.True(refused.StatusCode == HttpStatusCode.TooManyRequests, $"{refused.StatusCode} {refused.Body}");
        Assert.StartsWith("application/problem+json", refused.ContentType, StringComparison.Ordinal);
        Assert.Equal(ProblemTypes.RateLimited, Problem(refused)?.Type);

        using (var document = JsonDocument.Parse(refused.Body))
        {
            Assert.Equal(RateLimitedTitle, document.RootElement.GetProperty("title").GetString());
        }

        Assert.DoesNotContain("traceId", refused.Body, StringComparison.Ordinal);
        Assert.Null(refused.Header(RoleHeader.HeaderName));

        var retryAfter = refused.Header("Retry-After");

        Assert.True(
            int.TryParse(retryAfter, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 1 and <= LongestRetryAfterSeconds,
            $"Retry-After is '{retryAfter}', not whole seconds within 1..{LongestRetryAfterSeconds}.");
    }

    private static List<string> RefusalLines(string log) =>
        [.. log.Split('\n').Where(line => line.Contains(RefusedMarker, StringComparison.Ordinal))];

    private static async Task<IssuedToken> IssueTokenWithIdAsync(Actor actor, Guid spaceId, string name)
    {
        var issued = await actor.Session.PostAsync(ApiTokenRoutes.IssueIn(spaceId), JsonContent.Create(new IssueApiTokenRequest(name), options: JsonOptions));

        Assert.True(issued.StatusCode == HttpStatusCode.Created, $"{issued.StatusCode} {issued.Body}");

        using var document = JsonDocument.Parse(issued.Body);

        return new IssuedToken(document.RootElement.GetProperty("id").GetGuid(), document.RootElement.GetProperty("token").GetString() ?? string.Empty);
    }

    /// <summary>
    /// A Token as issued: its id, which the limiter partitions by, and its bearer value.
    /// </summary>
    /// <param name="Id">The Token's id.</param>
    /// <param name="Token">The bearer value.</param>
    private sealed record IssuedToken(Guid Id, string Token);
}
