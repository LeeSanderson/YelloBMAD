using System.Reflection;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Sync;

namespace Yello.Tests.Architecture;

/// <summary>
/// The served versions are declared once: no production assembly but the catalogue carries a version literal, the
/// catalogue holds <c>v1</c> alone and current, the sync subprotocol is the API version's, and a catalogue that serves
/// three versions, withdraws early or deprecates on short notice is refused.
/// </summary>
/// <remarks>
/// <para>
/// <b>Literals are read from IL</b>, as the close-reason gate reads them: every <c>ldstr</c> and every string constant. An
/// interpolated path compiles to a literal holding its leading text, so <c>$"/api/v1/spaces/{id}"</c> is found. Comments
/// and XML documentation are not in IL and are not literals.
/// </para>
/// <para>
/// <b>Wire paths must not move.</b> Two facts here are green today and must stay green through the refactor: every
/// contract route template and path builder answers under <c>/api/v1/</c>, and the subprotocol is <c>yello.sync.v1</c>.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "FR-37")]
[Trait("Requirement", "AD-19")]
public sealed partial class ApiVersionGateTests
{
    private const string V1Prefix = "/api/v1/";

    private static readonly DateTimeOffset January = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);

    private static readonly string CatalogueTypeName = typeof(ApiVersions).FullName!;

    /// <summary>
    /// Synthetic catalogues that break one rule each, with the version the problem must name.
    /// </summary>
    public static TheoryData<string, int> BrokenCatalogues => new()
    {
        { "three-served", 3 },
        { "withdrawn-before-sunset", 1 },
        { "withdrawn-without-deprecation", 1 },
        { "deprecated-without-dates", 1 },
        { "notice-shorter-than-minimum", 1 },
        { "published-version-missing", 1 },
    };

    /// <summary>
    /// Synthetic catalogues that keep every rule.
    /// </summary>
    public static TheoryData<string> WellFormedCatalogues => new()
    {
        "v1-current",
        "v1-deprecated-on-minimum-notice-v2-current",
        "v1-withdrawn-on-sunset-v2-current",
        "v1-withdrawn-v2-deprecated-v3-current",
    };

    /// <summary>
    /// No production assembly carries an <c>/api/v&lt;n&gt;</c> or <c>yello.sync.v&lt;n&gt;</c> literal except the catalogue
    /// in <c>Yello.Contracts</c>: every route and the subprotocol derive from it.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AR-15")]
    public void No_production_assembly_but_the_catalogue_carries_a_version_literal()
    {
        // Vacuity guard: the catalogue's own literal is found, so "nowhere else" is about a scan that reads it.
        Assert.Contains(VersionLiterals(ProductionAssemblies.Contracts), found => InCatalogue(found.Type));

        var outside = ProductionAssemblies.All
            .SelectMany(assembly => VersionLiterals(assembly)
                .Where(found => assembly != ProductionAssemblies.Contracts || !InCatalogue(found.Type))
                .Select(found => $"{assembly.GetName().Name}: {found.Type}: \"{found.Literal}\""))
            .ToList();

        Assert.Equal([], outside);
    }

    /// <summary>
    /// The literal scan's oracle: it finds a planted route constant, a subprotocol, an upper-case route, a bare stem built
    /// by concatenation, an interpolated path, a relative path and a format string, and passes the unversioned fallback and
    /// <c>/api</c>.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    public void The_version_literal_scan_finds_every_planted_shape_and_passes_the_unversioned_ones()
    {
        var planted = VersionLiterals(typeof(PlantedVersionLiteral).Assembly)
            .Where(found => found.Type.StartsWith(typeof(PlantedVersionLiteral).FullName!, StringComparison.Ordinal))
            .Select(found => found.Literal)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["/API/V3/spaces", "/api/v", "/api/v3/spaces/", "/api/v3/spaces/{spaceId:guid}/projects", "/api/v{0}/spaces", "api/v3/spaces", "yello.sync.v3"], planted);
    }

    /// <summary>
    /// Every contract route template and every path builder that takes only ids answers under <c>/api/v1/</c>. Green before
    /// and after the catalogue: deriving the prefix must not move a wire path.
    /// </summary>
    [Fact]
    public void Every_contract_route_answers_under_the_v1_prefix()
    {
        var paths = ContractRoutePaths();

        // Vacuity guard: the route classes were found and read. Measured when written: 15 classes, 98 paths.
        Assert.True(paths.Select(path => path.Source.Split('.')[0]).Distinct(StringComparer.Ordinal).Count() >= 15, $"Fewer than 15 route classes were read: {paths.Select(path => path.Source.Split('.')[0]).Distinct(StringComparer.Ordinal).Count()} classes, {paths.Count} paths.");
        Assert.True(paths.Count >= 98, $"Only {paths.Count} route paths were read.");

        Assert.Equal([], paths.Where(path => !path.Value.StartsWith(V1Prefix, StringComparison.Ordinal)).Select(path => $"{path.Source}: {path.Value}"));
    }

    /// <summary>
    /// The sync subprotocol carries the API's path version and the channel's route sits under it. Green before and after
    /// the catalogue.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AR-15")]
    public void The_sync_subprotocol_is_numbered_as_the_API_path_version()
    {
        Assert.Equal("yello.sync.v1", SyncProtocol.Current);
        Assert.StartsWith(V1Prefix, SyncRoutes.Sync, StringComparison.Ordinal);
    }

    /// <summary>
    /// The catalogue declares <c>v1</c> alone, current, with the prefix <c>/api/v1</c> and the subprotocol
    /// <c>yello.sync.v1</c>, and the contract's subprotocol is that one. No version is deprecated.
    /// </summary>
    [Fact]
    public void The_catalogue_declares_v1_alone_current_with_its_prefix_and_subprotocol()
    {
        var only = Assert.Single(ApiVersions.All);

        Assert.Equal(new ApiVersion(1, ApiVersionState.Current), only);
        Assert.Equal("/api/v1", only.Prefix);
        Assert.Equal(only.Subprotocol, SyncProtocol.Current);
    }

    /// <summary>
    /// The subprotocols the server speaks are exactly the served versions' subprotocols: there is no separate frame version.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AR-15")]
    public void The_served_subprotocols_are_exactly_the_served_versions_subprotocols()
    {
        var served = ApiVersions.All.Where(version => version.Served).ToList();

        Assert.NotEmpty(served);
        Assert.Equal(
            served.Select(version => $"yello.sync.v{version.Number}").Order(StringComparer.Ordinal),
            served.Select(version => version.Subprotocol).Order(StringComparer.Ordinal));
        Assert.Contains(SyncProtocol.Current, served.Select(version => version.Subprotocol));
    }

    /// <summary>
    /// Each broken catalogue is refused with exactly one problem, naming the version: three served at once, a withdrawal
    /// before the sunset, a withdrawal never deprecated, a deprecation without dates, notice shorter than the minimum, and
    /// a published version that left the catalogue with no withdrawn entry.
    /// </summary>
    /// <param name="shape">The synthetic catalogue.</param>
    /// <param name="version">The version the problem must name.</param>
    [Theory]
    [MemberData(nameof(BrokenCatalogues))]
    [Trait("Requirement", "C-3")]
    [Trait("Requirement", "C-4")]
    public void A_catalogue_that_breaks_a_version_rule_is_refused(string shape, int version)
    {
        var (catalogue, published) = SyntheticCatalogue(shape);

        var problem = Assert.Single(ApiVersions.ProblemsIn(catalogue, published));

        Assert.Contains($"v{version}", problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each well-formed catalogue passes: one current version; a deprecation on exactly the minimum notice beside a
    /// current version; a withdrawal on the sunset day; and two served versions after a withdrawal.
    /// </summary>
    /// <param name="shape">The synthetic catalogue.</param>
    [Theory]
    [MemberData(nameof(WellFormedCatalogues))]
    [Trait("Requirement", "C-3")]
    [Trait("Requirement", "C-4")]
    public void A_well_formed_catalogue_passes_the_version_rules(string shape)
    {
        var (catalogue, published) = SyntheticCatalogue(shape);

        Assert.Equal([], ApiVersions.ProblemsIn(catalogue, published));
    }

    /// <summary>
    /// A withdrawal whose sunset or withdrawal date is still to come is refused by the clock, even though its dates keep
    /// every rule; on or after both dates it passes.
    /// </summary>
    [Fact]
    [Trait("Requirement", "C-4")]
    public void A_withdrawal_whose_dates_have_not_come_is_refused_by_the_clock()
    {
        var sunset = January.AddDays(ApiVersions.MinimumNoticeDays);
        IReadOnlyList<ApiVersion> catalogue = [Withdrawn(1, January, sunset, sunset.AddDays(7)), new(2, ApiVersionState.Current)];

        Assert.Equal([], ApiVersions.ProblemsIn(catalogue, [1, 2]));
        Assert.Contains("v1", Assert.Single(ApiVersions.ProblemsOn(catalogue, sunset.AddDays(-1))), StringComparison.Ordinal);
        Assert.Single(ApiVersions.ProblemsOn(catalogue, sunset.AddDays(6)));
        Assert.Equal([], ApiVersions.ProblemsOn(catalogue, sunset.AddDays(7)));
    }

    private static (IReadOnlyList<ApiVersion> Catalogue, IReadOnlyCollection<int> Published) SyntheticCatalogue(string shape)
    {
        var notice = ApiVersions.MinimumNoticeDays;
        var sunset = January.AddDays(notice);

        return shape switch
        {
            "three-served" => ([Deprecated(1, January, sunset), Deprecated(2, January, sunset), new(3, ApiVersionState.Current)], [1, 2, 3]),
            "withdrawn-before-sunset" => ([Withdrawn(1, January, sunset, sunset.AddDays(-1)), new(2, ApiVersionState.Current)], [1, 2]),
            "withdrawn-without-deprecation" => ([new(1, ApiVersionState.Withdrawn, WithdrawnOn: sunset), new(2, ApiVersionState.Current)], [1, 2]),
            "deprecated-without-dates" => ([new(1, ApiVersionState.Deprecated), new(2, ApiVersionState.Current)], [1, 2]),
            "notice-shorter-than-minimum" => ([Deprecated(1, January, sunset.AddDays(-1)), new(2, ApiVersionState.Current)], [1, 2]),
            "published-version-missing" => ([new(2, ApiVersionState.Current)], [1, 2]),
            "v1-current" => ([new(1, ApiVersionState.Current)], [1]),
            "v1-deprecated-on-minimum-notice-v2-current" => ([Deprecated(1, January, sunset), new(2, ApiVersionState.Current)], [1, 2]),
            "v1-withdrawn-on-sunset-v2-current" => ([Withdrawn(1, January, sunset, sunset), new(2, ApiVersionState.Current)], [1, 2]),
            "v1-withdrawn-v2-deprecated-v3-current" => ([Withdrawn(1, January, sunset, sunset.AddDays(30)), Deprecated(2, sunset, sunset.AddDays(notice)), new(3, ApiVersionState.Current)], [1, 2, 3]),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Not a synthetic catalogue this oracle knows."),
        };
    }

    private static ApiVersion Deprecated(int number, DateTimeOffset announced, DateTimeOffset sunset) =>
        new(number, ApiVersionState.Deprecated, announced, sunset);

    private static ApiVersion Withdrawn(int number, DateTimeOffset announced, DateTimeOffset sunset, DateTimeOffset withdrawnOn) =>
        new(number, ApiVersionState.Withdrawn, announced, sunset, withdrawnOn);

    private static bool InCatalogue(string type) =>
        type == CatalogueTypeName || type.StartsWith(CatalogueTypeName + "/", StringComparison.Ordinal);

    /// <summary>
    /// Every string literal in <paramref name="assembly"/> that names an API path version or a sync subprotocol version,
    /// with the type that holds it (Cecil's full name, so a compiler-generated nested type is under its declaring type).
    /// </summary>
    private static List<(string Type, string Literal)> VersionLiterals(Assembly assembly)
    {
        using var module = ModuleDefinition.ReadModule(assembly.Location);

        var loaded =
            from type in module.GetTypes()
            from method in type.Methods
            where method.HasBody
            from instruction in method.Body.Instructions
            where instruction.OpCode == OpCodes.Ldstr
            select (type.FullName, instruction.Operand as string ?? string.Empty);

        var constants =
            from type in module.GetTypes()
            from field in type.Fields
            where field.HasConstant && field.Constant is string
            select (type.FullName, field.Constant as string ?? string.Empty);

        return [.. loaded.Concat(constants).Where(found => VersionLiteral.IsMatch(found.Item2))];
    }

    /// <summary>
    /// Every route template (a static string property starting with <c>/</c>) and every path builder taking only ids, of
    /// every <c>*Routes</c> class in <c>Yello.Contracts</c>.
    /// </summary>
    private static List<(string Source, string Value)> ContractRoutePaths()
    {
        var classes = ProductionAssemblies.Contracts.GetTypes()
            .Where(type => type is { IsAbstract: true, IsSealed: true } && type.Name.EndsWith("Routes", StringComparison.Ordinal))
            .ToList();

        var templates =
            from type in classes
            from property in type.GetProperties(BindingFlags.Public | BindingFlags.Static)
            where property.PropertyType == typeof(string)
            let value = property.GetValue(null) as string ?? string.Empty
            where value.StartsWith('/')
            select ($"{type.Name}.{property.Name}", value);

        var builders =
            from type in classes
            from method in type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            where method.ReturnType == typeof(string) && !method.IsSpecialName
            let parameters = method.GetParameters()
            where parameters.Length > 0 && Array.TrueForAll(parameters, parameter => parameter.ParameterType == typeof(Guid))
            select ($"{type.Name}.{method.Name}", method.Invoke(null, [.. parameters.Select(object (_) => Guid.NewGuid())]) as string ?? string.Empty);

        return [.. templates.Concat(builders)];
    }

    [GeneratedRegex(@"(^|/)api/v(\d|\{|$)|yello\.sync\.v", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionLiteral { get; }
}
