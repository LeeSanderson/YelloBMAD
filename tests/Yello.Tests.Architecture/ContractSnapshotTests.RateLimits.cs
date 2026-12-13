using System.Reflection;
using Xunit;
using Yello.Contracts;

namespace Yello.Tests.Architecture;

/// <summary>
/// The snapshot locks what a client of the rate limit and of a retry relies on: every problem type, the longest key, and
/// the headers the API reads and promises - each read from the code, never copied into the generator.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the source, so it cannot drift from it.</b> The problem types are every public static string of
/// <see cref="ProblemTypes"/>; every header name must be the value of a public static string member of some
/// <c>Yello.Contracts</c> type, so the generator holds no header literal of its own.
/// </para>
/// <para>
/// <b>The committed file is written by the generator</b>, through the additive re-baseline, never by hand.
/// </para>
/// </remarks>
public sealed partial class ContractSnapshotTests
{
    private const string ProblemTypesVocabulary = "ProblemTypes";

    private const string KeyLengthLimit = "Idempotency.MaxKeyLength";

    private const string RequestDirection = "request";

    private const string ResponseDirection = "response";

    private static readonly string[] RequestHeaders = ["Authorization", "Idempotency-Key"];

    private static readonly string[] ResponseHeaders = ["Cache-Control", "Deprecation", "Link", "Location", "Retry-After", "Sunset", "Yello-Role"];

    /// <summary>
    /// The generated snapshot holds a <c>ProblemTypes</c> vocabulary equal to every URI <see cref="ProblemTypes"/> declares.
    /// </summary>
    [Fact(Skip = "red: AC8 - the generator writes no ProblemTypes vocabulary")]
    [Trait("Requirement", "FR-38")]
    public void The_generated_snapshot_holds_every_problem_type_as_a_vocabulary()
    {
        var declared = typeof(ProblemTypes)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.GetValue(null) as string ?? string.Empty)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Vacuity guard: the refusal this suite exists to lock is among them.
        Assert.Contains(ProblemTypes.RateLimited, declared);

        var vocabulary = Assert.Single(ContractSnapshots.Generate(ApiVersions.V1.Number).Vocabularies, entry => entry.Name == ProblemTypesVocabulary);

        Assert.Equal(declared, vocabulary.Values);
    }

    /// <summary>
    /// The generated snapshot holds the longest <c>Idempotency-Key</c> as a limit, read from its constant, so lowering it
    /// fails as narrowed input.
    /// </summary>
    [Fact(Skip = "red: AC8 - the generator writes no Idempotency.MaxKeyLength limit")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AR-25")]
    public void The_generated_snapshot_holds_the_longest_idempotency_key_as_a_limit()
    {
        var limit = Assert.Single(ContractSnapshots.Generate(ApiVersions.V1.Number).Limits, entry => entry.Name == KeyLengthLimit);

        Assert.Equal(Idempotency.MaxKeyLength, limit.Maximum);
    }

    /// <summary>
    /// The generated snapshot's header part is exactly the request headers the API reads and the response headers it
    /// promises, each named by a constant in <c>Yello.Contracts</c>.
    /// </summary>
    [Fact(Skip = "red: AC8 - the generator writes no header part, and some header names have no constant in Yello.Contracts")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "FR-37")]
    public void The_generated_snapshot_holds_the_headers_the_API_reads_and_promises_each_from_a_contract_constant()
    {
        var headers = ContractSnapshots.Generate(ApiVersions.V1.Number).Headers ?? [];

        Assert.Equal(RequestHeaders, headers.Where(header => header.Direction == RequestDirection).Select(header => header.Name).Order(StringComparer.Ordinal));
        Assert.Equal(ResponseHeaders, headers.Where(header => header.Direction == ResponseDirection).Select(header => header.Name).Order(StringComparer.Ordinal));

        var constants = ContractStringConstants();

        Assert.Equal([], headers.Select(header => header.Name).Where(name => !constants.Contains(name)));
    }

    /// <summary>
    /// The committed <c>v1</c> snapshot carries the refusal: the <c>rate-limited</c> type, the key length and
    /// <c>Retry-After</c> as a promised response header. Fails until the additive re-baseline has written them.
    /// </summary>
    [Fact(Skip = "red: AC8 - v1.json has no problem types, key length or headers until the generator and the re-baseline write them")]
    [Trait("Requirement", "FR-38")]
    [Trait("Requirement", "AD-19")]
    public void The_committed_v1_snapshot_locks_the_rate_limited_type_the_key_length_and_Retry_After()
    {
        var committed = ContractSnapshots.Read(ApiVersions.V1.Number);

        Assert.Contains(ProblemTypes.RateLimited, Assert.Single(committed.Vocabularies, entry => entry.Name == ProblemTypesVocabulary).Values);
        Assert.Equal(Idempotency.MaxKeyLength, Assert.Single(committed.Limits, entry => entry.Name == KeyLengthLimit).Maximum);
        Assert.Contains(new SnapshotHeader("Retry-After", ResponseDirection), committed.Headers ?? []);
        Assert.Contains(new SnapshotHeader(Idempotency.HeaderName, RequestDirection), committed.Headers ?? []);
    }

    /// <summary>
    /// The value of every public static string property and public string constant of every public type in
    /// <c>Yello.Contracts</c>.
    /// </summary>
    private static HashSet<string> ContractStringConstants() =>
    [
        .. typeof(Idempotency).Assembly.GetExportedTypes()
            .SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.Static))
            .Select(member => member switch
            {
                PropertyInfo { PropertyType: var type } property when type == typeof(string) && property.GetIndexParameters().Length == 0 => property.GetValue(null) as string,
                FieldInfo { IsLiteral: true, FieldType: var type } field when type == typeof(string) => field.GetRawConstantValue() as string,
                _ => null,
            })
            .OfType<string>(),
    ];
}
