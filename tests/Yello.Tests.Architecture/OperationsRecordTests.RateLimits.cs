using System.Globalization;
using System.Reflection;
using Xunit;
using Yello.Application.Spaces;
using Yello.Contracts;

namespace Yello.Tests.Architecture;

/// <summary>
/// The operations record tells a script's author the rate limit and how to retry safely, with the numbers the code holds:
/// the per-Token permits and window, the <c>429</c> and its type, <c>Retry-After</c>, and the <c>Idempotency-Key</c>
/// rules - its length, its retention, the replay and the two refusals a retry can meet.
/// </summary>
public sealed partial class OperationsRecordTests
{
    private const string RateLimitsHeading = "API rate limits and retries";

    /// <summary>
    /// The Host's per-Token limit, which this suite has no friend access to, so it is read by name.
    /// </summary>
    private const string TokenRateLimitType = "Yello.Host.ApiTokens.TokenRateLimit";

    /// <summary>
    /// The record's rate-limit section states the code's per-Token permits and window, the refusal a client meets, and how
    /// to retry it without applying a write twice.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AR-39")]
    [Trait("Requirement", "NFR-5")]
    public void The_record_states_the_Token_limit_and_how_to_retry_with_the_codes_numbers()
    {
        var section = RateLimitsSection(OperationsRecord());
        var limit = typeof(Yello.Host.AssemblyMarker).Assembly.GetType(TokenRateLimitType, throwOnError: true)!;
        var permits = Assert.IsType<int>(StaticValue(limit, "DefaultPermitsPerWindow"));
        var window = Assert.IsType<TimeSpan>(StaticValue(limit, "Window"));

        string[] phrases =
        [
            permits.ToString(CultureInfo.InvariantCulture),
            window == TimeSpan.FromMinutes(1) ? "per minute" : $"per {window.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} seconds",
            "429",
            ProblemTypes.RateLimited,
            "Retry-After",
            Idempotency.HeaderName,
            $"{Idempotency.MaxKeyLength} characters",
            $"{IIdempotencyStore.Retention.TotalHours.ToString("0", CultureInfo.InvariantCulture)} hours",
            ProblemTypes.IdempotencyKeyReused,
            ProblemTypes.IdempotencyKeyInFlight,
            $"from 1 to {window.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)}",
            $"more than {RateLimitAlertThreshold()} such lines",
        ];

        Assert.Equal([], phrases.Where(phrase => !section.Contains(phrase, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The threshold of the alert that counts <c>RateLimitRefused</c> lines, read from the module that deploys it.
    /// </summary>
    private static string RateLimitAlertThreshold()
    {
        var module = File.ReadAllText(Path.Combine(RepositoryLayout.Root.FullName, "infra", "modules", "monitoring.bicep"));
        var alert = module.IndexOf("resource rateLimitAlert ", StringComparison.Ordinal);

        Assert.True(alert >= 0, "infra/modules/monitoring.bicep has no rateLimitAlert resource.");

        var threshold = System.Text.RegularExpressions.Regex.Match(
            module[alert..],
            @"threshold:\s*(\d+)",
            System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromSeconds(1));

        Assert.True(threshold.Success, "The rateLimitAlert resource has no numeric threshold.");

        return threshold.Groups[1].Value;
    }

    private static object StaticValue(Type type, string name) =>
        type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException($"{type.FullName}.{name} is not found.");

    private static string RateLimitsSection(string record)
    {
        var heading = Array.Find(record.Split('\n'), line => line.StartsWith("## ", StringComparison.Ordinal) && line.Contains(RateLimitsHeading, StringComparison.Ordinal));

        Assert.True(heading is not null, $"docs/operations.md has no '## ... {RateLimitsHeading}' section.");

        var start = record.IndexOf(heading, StringComparison.Ordinal);
        var end = record.IndexOf("\n## ", start + 1, StringComparison.Ordinal);

        return end < 0 ? record[start..] : record[start..end];
    }
}
