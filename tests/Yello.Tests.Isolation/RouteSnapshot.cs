using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Yello.Contracts.Lists;
using Yello.Contracts.Memberships;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The route part of each served version's contract snapshot: every route the real Host maps under the version, its
/// surface and the query parameters it reads. The rest of the file is the Architecture suite's.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written with the Architecture suite's settings</b> (<c>ContractSnapshots.Writing</c>), replacing <c>routes</c> alone,
/// so the file reads back byte for byte the same in both suites. The re-baseline refuses a break, as the Architecture
/// suite's does.
/// </para>
/// <para>
/// <b>Query parameters.</b> A handler parameter bound from the query is read from the handler itself. The List and the
/// Membership list read <c>Request.Query</c> by their contract's parameter names, which are stated here.
/// </para>
/// </remarks>
internal static class RouteSnapshot
{
    private const string Variable = "YELLO_CONTRACT_SNAPSHOT";

    private static readonly JsonSerializerOptions Writing = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static readonly Type[] QueryTypes = [typeof(string), typeof(Guid), typeof(int), typeof(bool), typeof(DateTimeOffset)];

    /// <summary>
    /// The command that rewrites the route part with the Host's growth.
    /// </summary>
    public static string Command =>
        $"{Variable}=update dotnet test --project tests/Yello.Tests.Isolation/Yello.Tests.Isolation.csproj -- --filter-method \"*_is_in_its_snapshot\"";

    /// <summary>
    /// Whether this run was asked to re-baseline.
    /// </summary>
    public static bool RebaselineRequested =>
        string.Equals(Environment.GetEnvironmentVariable(Variable), "update", StringComparison.Ordinal);

    /// <summary>
    /// The committed file of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The file.</returns>
    public static FileInfo FileOf(int version) =>
        new(Path.Combine(HostProcess.RepositoryRoot().FullName, "tests", "Yello.Tests.Architecture", "ContractSnapshots", $"v{version}.json"));

    /// <summary>
    /// The committed route part of one version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The routes.</returns>
    public static IReadOnlyList<Route> Read(int version)
    {
        var file = FileOf(version);

        Xunit.Assert.True(file.Exists, $"v{version} is served and has no committed snapshot at {file.FullName}.");

        var root = JsonNode.Parse(File.ReadAllText(file.FullName))?["routes"];

        return root?.Deserialize<List<Route>>(Writing) ?? [];
    }

    /// <summary>
    /// Rewrites the route part of one version with the Host's routes, refusing a break.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="mapped">The routes the Host maps under it.</param>
    /// <param name="committed">The routes committed now.</param>
    public static void Write(int version, IEnumerable<Route> mapped, IEnumerable<Route> committed)
    {
        var routes = Sorted(mapped);
        var breaks = committed.SelectMany(route => IsolationCaseListTests.RouteBreaks(
            version,
            route,
            routes.Find(candidate => candidate.Method == route.Method && candidate.Pattern == route.Pattern))).ToList();

        if (breaks.Count > 0)
        {
            throw new InvalidOperationException(
                $"v{version} is live; a breaking change needs a new version, never a regenerated snapshot:{Environment.NewLine}{string.Join(Environment.NewLine, breaks)}");
        }

        var file = FileOf(version);
        var root = JsonNode.Parse(File.ReadAllText(file.FullName))?.AsObject()
            ?? throw new InvalidOperationException($"v{version}'s snapshot is not an object.");

        root["routes"] = JsonSerializer.SerializeToNode(routes, Writing);

        File.WriteAllText(file.FullName, root.ToJsonString(Writing) + "\n");
    }

    /// <summary>
    /// The query parameters a route reads.
    /// </summary>
    /// <param name="endpoint">The route.</param>
    /// <returns>The parameter names.</returns>
    public static IReadOnlyList<string> QueryOf(RouteEndpoint endpoint)
    {
        var pattern = endpoint.RoutePattern.RawText ?? string.Empty;

        if (pattern == ListRoutes.List)
        {
            return
            [
                .. typeof(ListRoutes).GetProperties(BindingFlags.Public | BindingFlags.Static)
                    .Where(property => property.Name.EndsWith("Parameter", StringComparison.Ordinal))
                    .Select(property => property.GetValue(null) as string ?? string.Empty),
            ];
        }

        if (pattern == MembershipRoutes.List)
        {
            return [MembershipRoutes.AfterParameter];
        }

        return
        [
            .. endpoint.Metadata.OfType<MethodInfo>().FirstOrDefault()?.GetParameters()
                .Where(parameter => IsQuery(parameter, endpoint))
                .Select(parameter => parameter.Name ?? string.Empty) ?? [],
        ];
    }

    private static bool IsQuery(ParameterInfo parameter, RouteEndpoint endpoint)
    {
        var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;

        return Array.Exists(QueryTypes, candidate => candidate == type)
            && parameter.GetCustomAttribute<FromServicesAttribute>() is null
            && parameter.GetCustomAttribute<FromBodyAttribute>() is null
            && endpoint.RoutePattern.GetParameter(parameter.Name ?? string.Empty) is null;
    }

    private static List<Route> Sorted(IEnumerable<Route> routes) =>
    [
        .. routes
            .Select(route => route with { Query = [.. route.Query.Order(StringComparer.Ordinal)] })
            .OrderBy(route => route.Pattern, StringComparer.Ordinal)
            .ThenBy(route => route.Method, StringComparer.Ordinal),
    ];

    /// <summary>
    /// One mapped route, as the snapshot holds it.
    /// </summary>
    /// <param name="Method">The HTTP method.</param>
    /// <param name="Pattern">The raw route pattern.</param>
    /// <param name="Surface"><c>token</c>, <c>session-only</c>, or <c>account</c> for a route outside any Space.</param>
    /// <param name="Query">The query parameters it reads, sorted.</param>
    internal sealed record Route(string Method, string Pattern, string Surface, IReadOnlyList<string> Query)
    {
        /// <inheritdoc/>
        public bool Equals([NotNullWhen(true)] Route? other) =>
            other is not null
            && Method == other.Method
            && Pattern == other.Pattern
            && Surface == other.Surface
            && Query.Order(StringComparer.Ordinal).SequenceEqual(other.Query.Order(StringComparer.Ordinal), StringComparer.Ordinal);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Method, Pattern, Surface);
    }
}
