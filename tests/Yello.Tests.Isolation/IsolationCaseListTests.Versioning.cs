using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Projects;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The version is the first path segment and a served one, the Space is the first parameter after it, the routed versions
/// are exactly the served ones and at most two, the route part of each version's snapshot holds every route the Host maps
/// under it, and the Token-admission copy the gates read agrees with the Host's own predicate.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the real Host's endpoint table</b>, in process, with no database: the same reader the gap and narrowing
/// gates use, so the internally mapped sync channel is seen.
/// </para>
/// <para>
/// <b>Exceptions by rule, never by list.</b> A route outside <c>/api</c> (the health probes) is not an API route. The
/// unmatched fallback is the one <c>/api</c> route whose only segment is a catch-all parameter.
/// </para>
/// </remarks>
public sealed partial class IsolationCaseListTests
{
    private const string ApiRoot = "/api";

    private const string TokenSurface = "token";

    /// <summary>
    /// Synthetic routes for the shape gate's oracle, and whether each must be reported with <c>v1</c> served.
    /// </summary>
    public static TheoryData<string, bool> SyntheticRouteShapes => new()
    {
        { "/api/spaces/{spaceId:guid}/projects", true },
        { "/api/v3/spaces/{spaceId:guid}/projects", true },
        { "/api/v1/projects/{projectId:guid}/spaces/{spaceId:guid}", true },
        { "/api/v1/spaces/{projectId:guid}/{spaceId:guid}", true },
        { "/api/v1/{spaceId:guid}/projects", true },
        { "/api/x/accounts", true },
        { "/api/v1/spaces/{spaceId:guid}/projects", false },
        { "/api/v1/spaces/{spaceId:guid}", false },
        { "/api/v1/accounts", false },
        { "/api/v1/invitations/{token}", false },
        { "/api/{**path}", false },
        { "/health/live", false },
    };

    /// <summary>
    /// Synthetic routed and served version sets for the version-set gate's oracle, and how many problems each must report.
    /// </summary>
    public static TheoryData<string, string, int> SyntheticVersionSets => new()
    {
        { "1", "1", 0 },
        { "1,2", "1,2", 0 },
        { "1", "1,2", 1 },
        { "1,2", "1", 1 },
        { "1,2,3", "1,2,3", 1 },
        { "2", "1", 2 },
    };

    /// <summary>
    /// Every endpoint under <c>/api</c> has a served version as its first segment after <c>/api</c>, and a Space-scoped one
    /// continues with exactly <c>spaces/{spaceId:guid}</c>, so the Space is the first route parameter after the version.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "AR-9")]
    [Trait("Requirement", "AR-26")]
    public async Task Every_API_endpoint_starts_with_a_served_version_and_a_Space_scoped_one_continues_with_its_Space()
    {
        var endpoints = await HostRouteTable.ReadEndpointsAsync();

        // Vacuity guard: the table holds versioned Space-scoped routes and the fallback, so both rules are exercised.
        Assert.Contains(endpoints, endpoint => endpoint.Pattern == ProjectRoutes.List);
        Assert.Contains(endpoints, endpoint => IsUnmatchedFallback(endpoint.Pattern));

        var problems = RouteShapeProblems(endpoints.Select(endpoint => endpoint.Pattern), ServedVersions());

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// The shape gate's oracle: an unversioned route, a version that is not served, a non-version first segment and a Space
    /// that is not the first parameter after the version are each reported; well-formed routes, the fallback and a probe
    /// outside <c>/api</c> are not.
    /// </summary>
    /// <param name="pattern">The synthetic pattern.</param>
    /// <param name="reported">Whether the gate must report it.</param>
    [Theory]
    [MemberData(nameof(SyntheticRouteShapes))]
    [Trait("Requirement", "AD-19")]
    public void The_route_shape_gate_reports_an_unversioned_route_an_unserved_version_and_a_Space_not_first(string pattern, bool reported)
    {
        var problems = RouteShapeProblems([pattern], [1]);

        Assert.True(problems.Count == (reported ? 1 : 0), $"{pattern}: {string.Join("; ", problems)}");
    }

    /// <summary>
    /// The versions the real Host routes are exactly the catalogue's served versions, and there are at most two: a served
    /// version with no route fails, and so does a routed version that is not served.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "C-3")]
    public async Task The_routed_versions_are_exactly_the_served_versions_and_at_most_two()
    {
        var routed = RoutedVersions((await HostRouteTable.ReadEndpointsAsync()).Select(endpoint => endpoint.Pattern));

        Assert.Contains(1, routed);

        var problems = VersionSetProblems(routed, ServedVersions());

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// The version-set gate's oracle.
    /// </summary>
    /// <param name="routed">The routed versions, comma-separated.</param>
    /// <param name="served">The served versions, comma-separated.</param>
    /// <param name="expected">How many problems it must report.</param>
    [Theory]
    [MemberData(nameof(SyntheticVersionSets))]
    [Trait("Requirement", "C-3")]
    public void The_version_set_gate_reports_an_unrouted_an_unserved_and_a_third_version(string routed, string served, int expected)
    {
        var problems = VersionSetProblems(Numbers(routed), Numbers(served));

        Assert.True(problems.Count == expected, $"routed {routed}, served {served}: {string.Join("; ", problems)}");
    }

    /// <summary>
    /// Every route a served version's committed snapshot holds is still mapped by the real Host with the same method, and a
    /// Token-reachable one is still Token-reachable: a removed route or a route narrowed to the Session breaks a live
    /// version.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "C-1")]
    [Trait("Requirement", "C-2")]
    public async Task Every_route_a_served_versions_snapshot_holds_is_still_mapped_on_the_same_surface()
    {
        var mapped = await MappedRoutesAsync();
        var breaks = new List<string>();

        foreach (var version in ServedVersions())
        {
            var committed = CommittedRoutes(version);

            // Vacuity guard: the snapshot holds at least as many routes as the Host maps under the version.
            Assert.True(committed.Count >= mapped.Count(route => route.Key.Pattern.StartsWith($"{ApiRoot}/v{version}/", StringComparison.Ordinal)), $"v{version}'s snapshot holds fewer routes than the Host maps.");

            foreach (var (key, route) in committed)
            {
                breaks.AddRange(RouteBreaks(version, route, mapped.GetValueOrDefault(key)));
            }
        }

        Assert.True(breaks.Count == 0, string.Join(Environment.NewLine, breaks));
    }

    /// <summary>
    /// Every route the real Host maps under a served version is in that version's committed snapshot: a new route is growth,
    /// and it is recorded in the change that adds it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "C-1")]
    public async Task Every_route_the_Host_maps_under_a_served_version_is_in_its_snapshot()
    {
        var mapped = await MappedRoutesAsync();

        foreach (var version in ServedVersions())
        {
            var under = mapped.Values.Where(route => route.Pattern.StartsWith($"{ApiRoot}/v{version}/", StringComparison.Ordinal)).ToList();

            if (RouteSnapshot.RebaselineRequested)
            {
                RouteSnapshot.Write(version, under, CommittedRoutes(version).Values);
            }

            var committed = CommittedRoutes(version);
            var unrecorded = under
                .Where(route => committed.GetValueOrDefault((route.Method, route.Pattern)) != route)
                .Select(route => $"{route.Method} {route.Pattern} ({route.Surface}; query: {string.Join(", ", route.Query)})")
                .ToList();

            Assert.True(unrecorded.Count == 0, $"v{version}'s snapshot does not hold these routes as mapped. If the difference is growth, run: {RouteSnapshot.Command}{Environment.NewLine}{string.Join(Environment.NewLine, unrecorded)}");
        }
    }

    /// <summary>
    /// Every write route the real Host maps under a served version has an accepted-input entry in that version's snapshot,
    /// and every entry is a mapped write route: the input part is declared by route, so a write route it does not hold
    /// would go unlocked.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "C-1")]
    public async Task Every_write_route_the_Host_maps_under_a_served_version_has_its_accepted_input_in_the_snapshot()
    {
        var writes = (await MappedRoutesAsync()).Keys.Where(route => route.Method is "POST" or "PUT" or "PATCH" or "DELETE").ToList();

        // Vacuity guard: the table maps writes of every method.
        Assert.Contains(writes, route => route.Method == "PATCH");

        foreach (var version in ServedVersions())
        {
            var inputs = CommittedInputs(version);
            var under = writes.Where(route => route.Pattern.StartsWith($"{ApiRoot}/v{version}/", StringComparison.Ordinal)).ToList();

            Assert.Equal(
                under.Select(route => $"{route.Method} {route.Pattern}").Order(StringComparer.Ordinal),
                inputs.Select(route => $"{route.Method} {route.Pattern}").Order(StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// The route-snapshot check's oracle: a route gone, a Token route made Session-only and a query parameter no longer read
    /// are each one break; the same route, a wider surface and a new query parameter are none.
    /// </summary>
    /// <param name="change">The synthetic change.</param>
    /// <param name="expected">How many breaks it must report.</param>
    [Theory]
    [InlineData("gone", 1)]
    [InlineData("session-only", 1)]
    [InlineData("query-dropped", 1)]
    [InlineData("unchanged", 0)]
    [InlineData("query-added", 0)]
    [Trait("Requirement", "C-2")]
    public void The_route_snapshot_check_reports_a_removed_route_a_narrowed_surface_and_a_dropped_query_parameter(string change, int expected)
    {
        var committed = new RouteSnapshot.Route("GET", ProjectRoutes.List, TokenSurface, ["after", "sort"]);

        var now = change switch
        {
            "gone" => null,
            "session-only" => committed with { Surface = "session-only" },
            "query-dropped" => committed with { Query = ["sort"] },
            "query-added" => committed with { Query = ["after", "sort", "status"] },
            _ => committed,
        };

        Assert.Equal(expected, RouteBreaks(1, committed, now).Count);
    }

    /// <summary>
    /// One line per way a committed route broke: no longer mapped, narrowed from a Token to the Session, or no longer
    /// reading a query parameter.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="committed">The route as committed.</param>
    /// <param name="now">The route as mapped now, or <c>null</c>.</param>
    /// <returns>The breaks, described.</returns>
    internal static List<string> RouteBreaks(int version, RouteSnapshot.Route committed, RouteSnapshot.Route? now)
    {
        var name = $"{committed.Method} {committed.Pattern}";

        if (now is null)
        {
            return [$"Removed: {name} is in v{version}'s snapshot and no longer mapped"];
        }

        var breaks = new List<string>();

        if (committed.Surface == TokenSurface && now.Surface != TokenSurface)
        {
            breaks.Add($"Narrowed: {name} took a Token in v{version} and is now {now.Surface}");
        }

        breaks.AddRange(committed.Query.Except(now.Query, StringComparer.Ordinal).Select(parameter => $"Narrowed: {name} no longer reads the query parameter {parameter}"));

        return breaks;
    }

    /// <summary>
    /// The copy of the Token-admission rule the gates read (<see cref="HostEndpoint.AdmitsTokens"/>) agrees with the Host's
    /// own predicate, run on the very endpoint each request would be routed to, for every endpoint the Host maps.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "AD-24")]
    public async Task The_Token_admission_copy_agrees_with_the_Hosts_own_predicate_on_every_endpoint()
    {
        var endpoints = await HostRouteTable.ReadRouteEndpointsAsync();
        var admits = HostAdmission();

        // Vacuity guards: the Host's predicate admits some endpoints and refuses others, the narrowed move among them.
        Assert.Contains(endpoints, read => admits(read.Endpoint));
        Assert.Contains(endpoints, read => read.Entry.Pattern == TaskRoutes.Move && !admits(read.Endpoint));

        Assert.Equal([], AdmissionDisagreements(endpoints, entry => entry.AdmitsTokens, admits));
    }

    /// <summary>
    /// The admission agreement check's oracle: a planted copy that ignores the Session-only marker disagrees with the Host on
    /// the narrowed move, and is reported.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-35")]
    public async Task The_admission_agreement_check_reports_a_copy_that_ignores_the_Session_only_marker()
    {
        var endpoints = await HostRouteTable.ReadRouteEndpointsAsync();

        var disagreements = AdmissionDisagreements(endpoints, entry => entry.SpaceScoped, HostAdmission());

        Assert.Contains($"POST {TaskRoutes.Move}: the copy admits a Token and the Host does not", disagreements);
        Assert.Equal(ApiNarrowings.All.Count, disagreements.Count);
    }

    /// <summary>
    /// One line per <c>/api</c> pattern whose first segment after <c>/api</c> is not a served version, or that carries the
    /// Space but not as <c>spaces/{spaceId:guid}</c> right after the version.
    /// </summary>
    /// <param name="patterns">The raw route patterns.</param>
    /// <param name="served">The served version numbers.</param>
    /// <returns>The problems, described.</returns>
    internal static List<string> RouteShapeProblems(IEnumerable<string> patterns, IReadOnlyCollection<int> served)
    {
        var problems = new List<string>();

        foreach (var pattern in patterns.Distinct(StringComparer.Ordinal))
        {
            if (!pattern.StartsWith(ApiRoot + "/", StringComparison.Ordinal) || IsUnmatchedFallback(pattern))
            {
                continue;
            }

            var segments = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var version = VersionOf(segments[1]);

            if (version is null)
            {
                problems.Add($"{pattern}: the first segment after {ApiRoot} is not a version");
            }
            else if (!served.Contains(version.Value))
            {
                problems.Add($"{pattern}: v{version} is not a served version");
            }
            else if (CarriesSpace(segments) && !(segments.Length > 3 && segments[2] == "spaces" && segments[3] == "{spaceId:guid}"))
            {
                problems.Add($"{pattern}: the Space is not the first parameter after the version, as spaces/{{spaceId:guid}}");
            }
            else
            {
                // A served version, and the Space where it belongs or absent.
            }
        }

        return problems;
    }

    /// <summary>
    /// One line per difference between the routed and the served versions, and one if more than two are served.
    /// </summary>
    /// <param name="routed">The versions the Host routes.</param>
    /// <param name="served">The versions the catalogue serves.</param>
    /// <returns>The problems, described.</returns>
    internal static List<string> VersionSetProblems(IReadOnlyCollection<int> routed, IReadOnlyCollection<int> served)
    {
        var problems = new List<string>();

        if (served.Count > 2)
        {
            problems.Add($"{served.Count} versions are served; at most two may be");
        }

        problems.AddRange(served.Except(routed).Select(version => $"v{version} is served and maps no route"));
        problems.AddRange(routed.Except(served).Select(version => $"v{version} is routed and not served"));

        return problems;
    }

    /// <summary>
    /// The version numbers the patterns route, read from the first segment after <c>/api</c>.
    /// </summary>
    /// <param name="patterns">The raw route patterns.</param>
    /// <returns>The distinct versions.</returns>
    internal static List<int> RoutedVersions(IEnumerable<string> patterns) =>
    [
        .. patterns
            .Where(pattern => pattern.StartsWith(ApiRoot + "/", StringComparison.Ordinal))
            .Select(pattern => VersionOf(pattern.Split('/', StringSplitOptions.RemoveEmptyEntries)[1]))
            .OfType<int>()
            .Distinct()
            .Order(),
    ];

    /// <summary>
    /// One line per endpoint where the copy of the admission rule and the Host's predicate disagree.
    /// </summary>
    /// <param name="endpoints">The endpoints, each with the framework's endpoint.</param>
    /// <param name="copy">The copy under test.</param>
    /// <param name="host">The Host's predicate.</param>
    /// <returns>The disagreements, described.</returns>
    internal static List<string> AdmissionDisagreements(
        IEnumerable<(HostEndpoint Entry, RouteEndpoint Endpoint)> endpoints,
        Func<HostEndpoint, bool> copy,
        Func<RouteEndpoint, bool> host) =>
    [
        .. endpoints
            .Where(read => copy(read.Entry) != host(read.Endpoint))
            .Select(read => $"{read.Entry.Method} {read.Entry.Pattern}: the copy {(copy(read.Entry) ? "admits" : "refuses")} a Token and the Host does {(host(read.Endpoint) ? string.Empty : "not")}".TrimEnd()),
    ];

    private static bool IsUnmatchedFallback(string pattern) =>
        pattern.Split('/', StringSplitOptions.RemoveEmptyEntries) is ["api", var only] && only.StartsWith("{**", StringComparison.Ordinal);

    private static bool CarriesSpace(string[] segments) =>
        Array.Exists(segments, segment => segment.StartsWith("{spaceId", StringComparison.Ordinal));

    private static int? VersionOf(string segment)
    {
        var match = VersionSegment.Match(segment);

        return match.Success ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    private static List<int> Numbers(string list) =>
        [.. list.Split(',').Select(number => int.Parse(number, System.Globalization.CultureInfo.InvariantCulture))];

    /// <summary>
    /// The Host's own <c>ApiTokenAuthentication.AdmitsTokens</c>, run on a request routed to the endpoint. Reached by
    /// reflection: it is internal, and this suite has no friend access to the Host.
    /// </summary>
    private static Func<RouteEndpoint, bool> HostAdmission()
    {
        var predicate = typeof(Yello.Host.AssemblyMarker).Assembly
            .GetType("Yello.Host.ApiTokens.ApiTokenAuthentication", throwOnError: true)!
            .GetMethod("AdmitsTokens", BindingFlags.NonPublic | BindingFlags.Static, [typeof(HttpContext)])
            ?? throw new InvalidOperationException("ApiTokenAuthentication.AdmitsTokens(HttpContext) is not found.");

        return endpoint =>
        {
            var context = new DefaultHttpContext();
            context.SetEndpoint(endpoint);

            return predicate.Invoke(null, [context]) is true;
        };
    }

    private static async Task<Dictionary<(string Method, string Pattern), RouteSnapshot.Route>> MappedRoutesAsync() =>
        (await HostRouteTable.ReadRouteEndpointsAsync())
            .Where(read => read.Entry.Pattern.StartsWith(ApiRoot + "/v", StringComparison.Ordinal))
            .ToDictionary(
                read => (read.Entry.Method, read.Entry.Pattern),
                read => new RouteSnapshot.Route(read.Entry.Method, read.Entry.Pattern, SurfaceOf(read.Entry), RouteSnapshot.QueryOf(read.Endpoint)));

    private static string SurfaceOf(HostEndpoint endpoint)
    {
        if (endpoint.AdmitsTokens)
        {
            return TokenSurface;
        }

        return endpoint.SpaceScoped ? "session-only" : "account";
    }

    private static Dictionary<(string Method, string Pattern), RouteSnapshot.Route> CommittedRoutes(int version) =>
        RouteSnapshot.Read(version).ToDictionary(route => (route.Method, route.Pattern));

    private static List<(string Method, string Pattern)> CommittedInputs(int version)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(RouteSnapshot.FileOf(version).FullName));

        return
        [
            .. document.RootElement.GetProperty("inputs").EnumerateArray()
                .Select(input => (input.GetProperty("method").GetString() ?? string.Empty, input.GetProperty("pattern").GetString() ?? string.Empty)),
        ];
    }

    private static List<int> ServedVersions() => [.. ApiVersions.Served.Select(version => version.Number)];
    [GeneratedRegex(@"^v(\d+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionSegment { get; }
}
