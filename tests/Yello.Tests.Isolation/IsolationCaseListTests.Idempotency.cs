using Microsoft.AspNetCore.Http;
using Xunit;
using Yello.Host.Spaces;

namespace Yello.Tests.Isolation;

/// <summary>
/// Every state-changing endpoint a Token reaches runs the pipeline's idempotency step: it is Space-scoped, which is what
/// makes the Host resolve a Space and honour an <c>Idempotency-Key</c>. The one recorded variance is the route that
/// destroys its own Space, which validates and looks up a key but records nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Admission is the Host's own predicate</b>, run on each real endpoint (<see cref="HostAdmission"/>), not the copy:
/// a later change that let a Token onto an Account-scoped write would pass a gate built on the copy.
/// </para>
/// <para>
/// <b>The variance is counted, not listed by pattern</b>: a second route marked as destroying its Space would be a second
/// write a retry cannot replay, so more than one is reported.
/// </para>
/// </remarks>
public sealed partial class IsolationCaseListTests
{
    /// <summary>
    /// Synthetic endpoints for the coverage gate's oracle, and how many problems each set must report.
    /// </summary>
    public static TheoryData<string, int> SyntheticIdempotencyCoverage => new()
    {
        { "space-scoped-write", 0 },
        { "token-write-without-space", 1 },
        { "token-read-without-space", 0 },
        { "session-only-write-without-space", 0 },
        { "two-routes-destroy-their-space", 1 },
        { "no-route-destroys-its-space", 1 },
    };

    /// <summary>
    /// Every endpoint the Host admits a Token on and maps <c>POST</c>, <c>PUT</c>, <c>PATCH</c> or <c>DELETE</c> is
    /// Space-scoped, and exactly one carries the recorded variance.
    /// </summary>
    /// <remarks><b>Active - green today, a standing gate.</b></remarks>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AR-25")]
    [Trait("Requirement", "AD-18")]
    [Trait("Requirement", "FR-38")]
    public async Task Every_state_changing_endpoint_a_Token_reaches_runs_the_pipelines_idempotency_step()
    {
        var endpoints = await HostRouteTable.ReadRouteEndpointsAsync();
        var admits = HostAdmission();

        var coverage = endpoints
            .Select(read => new IdempotencyCoverage(
                read.Entry.Method,
                read.Entry.Pattern,
                admits(read.Endpoint),
                read.Entry.SpaceScoped,
                read.Endpoint.Metadata.GetMetadata<DestroysItsSpace>() is not null))
            .ToList();

        // Vacuity guard: the Token surface has writes, so "every one is covered" is about something.
        Assert.True(
            coverage.Count(entry => entry.AdmitsTokens && IsStateChanging(entry.Method)) >= 10,
            "Fewer than ten Token-admitting state-changing endpoints were read from the Host.");

        Assert.Equal([], IdempotencyCoverageProblems(coverage));
    }

    /// <summary>
    /// The coverage gate's oracle: a Token-admitting write without the Space is reported, as is a variance count other than
    /// one; a read, or a Session-only write, without the Space is not.
    /// </summary>
    /// <param name="set">The synthetic endpoint set.</param>
    /// <param name="expected">How many problems it must report.</param>
    [Theory]
    [MemberData(nameof(SyntheticIdempotencyCoverage))]
    [Trait("Requirement", "AR-25")]
    [Trait("Requirement", "AD-18")]
    public void The_idempotency_coverage_gate_reports_a_Token_write_outside_a_Space_and_a_variance_count_other_than_one(string set, int expected)
    {
        IdempotencyCoverage[] destroys = [new("DELETE", "/api/v1/spaces/{spaceId:guid}", true, true, true)];

        IdempotencyCoverage[] endpoints = set switch
        {
            "space-scoped-write" => [.. destroys, new("POST", "/api/v1/spaces/{spaceId:guid}/projects", true, true, false)],
            "token-write-without-space" => [.. destroys, new("POST", "/api/v1/projects", true, false, false)],
            "token-read-without-space" => [.. destroys, new("GET", "/api/v1/projects", true, false, false)],
            "session-only-write-without-space" => [.. destroys, new("POST", "/api/v1/account/sign-out", false, false, false)],
            "two-routes-destroy-their-space" => [.. destroys, new("DELETE", "/api/v1/spaces/{spaceId:guid}/everything", true, true, true)],
            "no-route-destroys-its-space" => [new("DELETE", "/api/v1/spaces/{spaceId:guid}", true, true, false)],
            _ => throw new ArgumentOutOfRangeException(nameof(set), set, "Not a synthetic set this oracle knows."),
        };

        Assert.Equal(expected, IdempotencyCoverageProblems(endpoints).Count);
    }

    /// <summary>
    /// One line per Token-admitting state-changing endpoint that is not Space-scoped, and one when the endpoints marked as
    /// destroying their own Space are not exactly one.
    /// </summary>
    /// <param name="endpoints">The endpoints.</param>
    /// <returns>The problems, described.</returns>
    internal static List<string> IdempotencyCoverageProblems(IReadOnlyCollection<IdempotencyCoverage> endpoints)
    {
        var problems = endpoints
            .Where(entry => entry.AdmitsTokens && IsStateChanging(entry.Method) && !entry.SpaceScoped)
            .Select(entry => $"{entry.Method} {entry.Pattern}: a Token reaches this write, and it is not Space-scoped, so no Idempotency-Key is honoured")
            .ToList();

        var variances = endpoints.Where(entry => entry.DestroysItsSpace).Select(entry => $"{entry.Method} {entry.Pattern}").ToList();

        if (variances.Count != 1)
        {
            problems.Add($"{variances.Count} routes destroy their own Space ({string.Join(", ", variances)}); exactly one variance is recorded");
        }

        return problems;
    }

    private static bool IsStateChanging(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
}

/// <summary>
/// What the idempotency coverage gate reads of one endpoint and method.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Pattern">The raw route pattern.</param>
/// <param name="AdmitsTokens">Whether the Host's own predicate admits a Token on it.</param>
/// <param name="SpaceScoped">Whether the pattern carries the Space parameter.</param>
/// <param name="DestroysItsSpace">Whether it carries the marker of a route that destroys its own Space.</param>
internal sealed record IdempotencyCoverage(string Method, string Pattern, bool AdmitsTokens, bool SpaceScoped, bool DestroysItsSpace);
