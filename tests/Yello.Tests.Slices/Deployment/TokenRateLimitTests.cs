using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Xunit;
using Yello.Host.ApiTokens;
using Yello.Host.Sessions;

namespace Yello.Tests.Slices.Deployment;

/// <summary>
/// The per-Token rate limit's pure parts, with no Host and no database: the partition is the authenticated Token's id
/// and nothing else, the setting is read by the credential limit's rules, and the refusal line is throttled to one per
/// partition per window on an injected clock.
/// </summary>
/// <remarks>
/// <b>The clock is the test's own</b> (<see cref="ManualTimeProvider"/>), so "a new window logs again" is asserted by
/// moving it, never by waiting.
/// </remarks>
[Trait("Suite", "Slices")]
[Trait("Priority", "P1")]
[Trait("Requirement", "FR-38")]
[Trait("Requirement", "AD-18")]
public sealed class TokenRateLimitTests
{
    private const string NoLimiterReason = "red: AC2 - the per-Token partition function and ApiTokenPrincipal.TokenIdOf do not exist yet";

    private const string ThrottleReason = "red: AC6 - the refusal line is written once per refusal; no throttle exists yet";

    /// <summary>
    /// Principals that a Token did not authenticate, by name.
    /// </summary>
    public static TheoryData<string> NotTokenPrincipals => new() { "session", "anonymous", "token-without-id-claim", "token-unauthenticated" };

    /// <summary>
    /// Configured values and what they resolve to: the permits, and whether the value is reported unusable.
    /// </summary>
    public static TheoryData<string?, int, bool> PermitsSettings => new()
    {
        { null, TokenRateLimitStandIns.RecommendedPermits, false },
        { string.Empty, TokenRateLimitStandIns.RecommendedPermits, false },
        { "7", 7, false },
        { "0", TokenRateLimitStandIns.RecommendedPermits, true },
        { "-3", TokenRateLimitStandIns.RecommendedPermits, true },
        { "many", TokenRateLimitStandIns.RecommendedPermits, true },
        { "1.5", TokenRateLimitStandIns.RecommendedPermits, true },
    };

    /// <summary>
    /// A Token principal is counted in the partition of its own id, read off the claim the authentication handler wrote
    /// from the Token's row.
    /// </summary>
    [Fact(Skip = NoLimiterReason)]
    [Trait("Requirement", "AR-34")]
    public void A_Token_principal_is_partitioned_by_its_Token_id()
    {
        var tokenId = Guid.NewGuid();
        var principal = ApiTokenPrincipal.For(tokenId, Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(tokenId, TokenRateLimitStandIns.TokenIdOf(principal));
        Assert.Equal(tokenId.ToString("D", CultureInfo.InvariantCulture), TokenRateLimitStandIns.PartitionOf(new DefaultHttpContext { User = principal }));

        // Two Tokens of one Account bound to one Space are two partitions: the partition is the Token, not the Space.
        var sibling = ApiTokenPrincipal.For(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Assert.NotEqual(
            TokenRateLimitStandIns.PartitionOf(new DefaultHttpContext { User = principal }),
            TokenRateLimitStandIns.PartitionOf(new DefaultHttpContext { User = sibling }));
    }

    /// <summary>
    /// A request a Token did not authenticate meets no per-Token limiter: a Session, an anonymous request, and a
    /// Token-typed identity with no id claim or not authenticated.
    /// </summary>
    /// <param name="principal">Which principal.</param>
    [Theory(Skip = NoLimiterReason)]
    [MemberData(nameof(NotTokenPrincipals))]
    [Trait("Requirement", "AR-25")]
    public void A_request_a_Token_did_not_authenticate_meets_no_Token_limiter(string principal)
    {
        var user = PrincipalOf(principal);

        Assert.Null(TokenRateLimitStandIns.TokenIdOf(user));
        Assert.Null(TokenRateLimitStandIns.PartitionOf(new DefaultHttpContext { User = user }));
    }

    /// <summary>
    /// The setting resolves by the credential limit's rules: blank is the default, a positive whole number is used, and
    /// anything else falls back to the default with a reported problem. The default and window are the proposed values.
    /// </summary>
    /// <param name="configured">The configured value.</param>
    /// <param name="permits">The permits it resolves to.</param>
    /// <param name="unusable">Whether a problem is reported.</param>
    [Theory(Skip = "red: AC1 - the per-Token permits setting does not exist yet")]
    [MemberData(nameof(PermitsSettings))]
    [Trait("Priority", "P2")]
    public void The_Token_permits_setting_is_read_by_the_credential_limits_rules(string? configured, int permits, bool unusable)
    {
        var setting = TokenRateLimitStandIns.ReadPermitsSetting(configured);

        Assert.Equal(permits, setting.PermitsPerWindow);
        Assert.Equal(unusable, setting.Problem is not null);
        Assert.Equal(TokenRateLimitStandIns.RecommendedPermits, TokenRateLimitStandIns.DefaultPermitsPerWindow());
        Assert.Equal(TokenRateLimitStandIns.RecommendedWindow, TokenRateLimitStandIns.Window());
    }

    /// <summary>
    /// The refusal line is written once per partition per window: the first refusal logs, the next in the same window
    /// does not, and another partition, or the same partition key under the other limit, logs independently.
    /// </summary>
    [Fact(Skip = ThrottleReason)]
    [Trait("Requirement", "AR-39")]
    public void The_refusal_line_is_written_once_per_partition_per_window()
    {
        var throttle = TokenRateLimitStandIns.Throttle(new ManualTimeProvider(), TokenRateLimitStandIns.RecommendedWindow);

        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));
        Assert.False(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));
        Assert.False(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));
        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "second"));
        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.CredentialLimitName, "first"));
    }

    /// <summary>
    /// Once the window has ended, the same partition logs again - once.
    /// </summary>
    [Fact(Skip = ThrottleReason)]
    [Trait("Requirement", "AR-39")]
    public void A_partition_logs_again_in_a_new_window()
    {
        var time = new ManualTimeProvider();
        var throttle = TokenRateLimitStandIns.Throttle(time, TokenRateLimitStandIns.RecommendedWindow);

        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));

        time.Advance(TokenRateLimitStandIns.RecommendedWindow - TimeSpan.FromSeconds(1));
        Assert.False(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));
        Assert.False(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "first"));
    }

    /// <summary>
    /// The throttle's memory is bounded: partitions whose window has ended are dropped on the next write, with no timer.
    /// </summary>
    [Fact(Skip = ThrottleReason)]
    [Trait("Requirement", "AD-10")]
    public void The_throttle_forgets_partitions_whose_window_has_ended()
    {
        var time = new ManualTimeProvider();
        var throttle = TokenRateLimitStandIns.Throttle(time, TokenRateLimitStandIns.RecommendedWindow);

        for (var partition = 0; partition < 100; partition++)
        {
            Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, partition.ToString(CultureInfo.InvariantCulture)));
        }

        Assert.Equal(100, throttle.Tracked);

        time.Advance(TokenRateLimitStandIns.RecommendedWindow + TimeSpan.FromSeconds(1));

        Assert.True(throttle.ShouldLog(TokenRateLimitStandIns.TokenLimitName, "after"));
        Assert.Equal(1, throttle.Tracked);
    }

    private static ClaimsPrincipal PrincipalOf(string principal)
    {
        var accountId = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);
        var spaceId = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

        return principal switch
        {
            "session" => SessionPrincipal.For(Guid.NewGuid()),
            "anonymous" => new ClaimsPrincipal(new ClaimsIdentity()),
            "token-without-id-claim" => new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ApiTokenPrincipal.AccountIdClaimType, accountId),
                    new Claim(ApiTokenPrincipal.BoundSpaceIdClaimType, spaceId),
                ],
                ApiTokenPrincipal.AuthenticationType)),
            "token-unauthenticated" => new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ApiTokenPrincipal.AccountIdClaimType, accountId),
                new Claim(ApiTokenPrincipal.BoundSpaceIdClaimType, spaceId),
                new Claim(ApiTokenPrincipal.TokenIdClaimType, Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture)),
            ])),
            _ => throw new ArgumentOutOfRangeException(nameof(principal), principal, "Not a principal this case builds."),
        };
    }
}
