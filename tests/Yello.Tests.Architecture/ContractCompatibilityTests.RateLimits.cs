using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The compatibility rule over the parts that lock the rate-limit refusal and the retry contract: the problem-type
/// vocabulary, the key length limit and the header part. One synthetic pair per shape, on a baseline of their own so the
/// older rows are untouched.
/// </summary>
/// <remarks>
/// <b>The problem types are a vocabulary and the key length a limit</b>, so their rows run through the rules those parts
/// already have and are green today. The header part is new, and the rule ignores it until it is written.
/// </remarks>
public sealed partial class ContractCompatibilityTests
{
    private const string Request = "request";

    private const string Response = "response";

    /// <summary>
    /// Each breaking change to a refusal part that the existing rules already cover, its kind, and the name the message
    /// must carry.
    /// </summary>
    public static TheoryData<string, string, string> RefusalBreakingShapes => new()
    {
        { "problem-type-removed", nameof(BreakKind.Narrowed), "urn:yello:problem:rate-limited" },
        { "key-length-lowered", nameof(BreakKind.Narrowed), "Idempotency.MaxKeyLength" },
    };

    /// <summary>
    /// Each breaking change to the header part, its kind, and the name the message must carry.
    /// </summary>
    public static TheoryData<string, string, string> HeaderBreakingShapes => new()
    {
        { "response-header-removed", nameof(BreakKind.Removed), "Retry-After" },
        { "request-header-removed", nameof(BreakKind.Narrowed), "Idempotency-Key" },
        { "response-header-now-request", nameof(BreakKind.Removed), "Location" },
    };

    /// <summary>
    /// Each growth of a refusal part that the existing rules already cover.
    /// </summary>
    public static TheoryData<string> RefusalGrowthShapes => new() { "problem-type-added", "key-length-widened" };

    /// <summary>
    /// Each growth of the header part.
    /// </summary>
    public static TheoryData<string> HeaderGrowthShapes => new() { "headers-unchanged", "response-header-added", "request-header-added" };

    /// <summary>
    /// A problem type dropped from the vocabulary, or a lower key length, is reported as its own kind, naming what broke.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate</b>, through the vocabulary and limit rules.</remarks>
    /// <param name="shape">The synthetic change.</param>
    /// <param name="kind">The kind it must be reported as.</param>
    /// <param name="name">The name the message must carry.</param>
    [Theory]
    [MemberData(nameof(RefusalBreakingShapes))]
    [Trait("Requirement", "FR-38")]
    public void A_breaking_change_to_a_refusal_part_is_reported_as_its_own_kind(string shape, string kind, string name) =>
        AssertBreak(RefusalChanged(shape), kind, name);

    /// <summary>
    /// A header the API promised or read, dropped, is reported as its own kind, naming the header.
    /// </summary>
    /// <param name="shape">The synthetic change.</param>
    /// <param name="kind">The kind it must be reported as.</param>
    /// <param name="name">The name the message must carry.</param>
    [Theory(Skip = "red: AC8 - ContractCompatibility.Breaks has no rule for the header part")]
    [MemberData(nameof(HeaderBreakingShapes))]
    [Trait("Requirement", "FR-38")]
    public void A_breaking_change_to_the_header_part_is_reported_as_its_own_kind(string shape, string kind, string name) =>
        AssertBreak(RefusalChanged(shape), kind, name);

    /// <summary>
    /// A new problem type or a longer key passes the rule with no break.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b></remarks>
    /// <param name="shape">The synthetic change.</param>
    [Theory]
    [MemberData(nameof(RefusalGrowthShapes))]
    [Trait("Requirement", "FR-38")]
    public void A_growth_of_a_refusal_part_passes_the_rule(string shape) => AssertGrowth(RefusalChanged(shape));

    /// <summary>
    /// A new header, read or promised, passes the rule with no break.
    /// </summary>
    /// <remarks>Green today only because the rule ignores the part; it stays a gate once the header rule is written.</remarks>
    /// <param name="shape">The synthetic change.</param>
    [Theory(Skip = "red: AC8 - activate with the header rule, so growth is proved against the rule and not its absence")]
    [MemberData(nameof(HeaderGrowthShapes))]
    [Trait("Requirement", "FR-38")]
    public void A_growth_of_the_header_part_passes_the_rule(string shape) => AssertGrowth(RefusalChanged(shape));

    private static void AssertBreak(ContractSnapshot current, string kind, string name)
    {
        var breaks = ContractCompatibility.Breaks(RefusalBaseline(), current);

        Assert.NotEmpty(breaks);
        Assert.Equal([Enum.Parse<BreakKind>(kind)], breaks.Select(found => found.Kind).Distinct());
        Assert.Contains(breaks, found => found.Message.Contains(name, StringComparison.Ordinal));
    }

    private static void AssertGrowth(ContractSnapshot current)
    {
        var breaks = ContractCompatibility.Breaks(RefusalBaseline(), current);

        Assert.True(breaks.Count == 0, string.Join(Environment.NewLine, breaks.Select(found => $"{found.Kind}: {found.Message}")));
    }

    private static ContractSnapshot RefusalBaseline() => new(
        1,
        [],
        [],
        [],
        [new SnapshotVocabulary("ProblemTypes", ["urn:yello:problem:idempotency-key-in-flight", "urn:yello:problem:rate-limited"])],
        [new SnapshotLimit("Idempotency.MaxKeyLength", 255)],
        [],
        [],
        [
            new SnapshotHeader("Authorization", Request),
            new SnapshotHeader("Idempotency-Key", Request),
            new SnapshotHeader("Location", Response),
            new SnapshotHeader("Retry-After", Response),
        ]);

    private static ContractSnapshot RefusalChanged(string shape)
    {
        var baseline = RefusalBaseline();
        var headers = baseline.Headers ?? [];

        return shape switch
        {
            "problem-type-removed" => baseline with { Vocabularies = [new SnapshotVocabulary("ProblemTypes", ["urn:yello:problem:idempotency-key-in-flight"])] },
            "key-length-lowered" => baseline with { Limits = [new SnapshotLimit("Idempotency.MaxKeyLength", 128)] },
            "problem-type-added" => baseline with { Vocabularies = [new SnapshotVocabulary("ProblemTypes", ["urn:yello:problem:idempotency-key-in-flight", "urn:yello:problem:quota-exceeded", "urn:yello:problem:rate-limited"])] },
            "key-length-widened" => baseline with { Limits = [new SnapshotLimit("Idempotency.MaxKeyLength", 512)] },
            "response-header-removed" => baseline with { Headers = [.. headers.Where(header => header.Name != "Retry-After")] },
            "request-header-removed" => baseline with { Headers = [.. headers.Where(header => header.Name != "Idempotency-Key")] },
            "response-header-now-request" => baseline with { Headers = [.. headers.Select(header => header.Name == "Location" ? header with { Direction = Request } : header)] },
            "headers-unchanged" => baseline,
            "response-header-added" => baseline with { Headers = [.. headers, new SnapshotHeader("RateLimit", Response)] },
            "request-header-added" => baseline with { Headers = [.. headers, new SnapshotHeader("If-Match", Request)] },
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Not a synthetic change this oracle knows."),
        };
    }
}
