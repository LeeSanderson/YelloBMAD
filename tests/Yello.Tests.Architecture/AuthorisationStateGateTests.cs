using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Mono.Cecil;
using Xunit;
using Yello.Infrastructure;

namespace Yello.Tests.Architecture;

/// <summary>
/// No state in the authorisation path outlives the request: no mutable static field and no collection or cache held by a
/// singleton, in the types that resolve a Space, a Session, a Token or a Role. Read from the IL, so a field is seen however
/// it is written.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why beside the type-name ban.</b> <c>No_production_code_introduces_a_cache</c> bans the framework's cache types by
/// name. A static <c>Dictionary</c> of Roles is a cache too, and that gate never sees it: the Role would then be served
/// from before the change on the very next request, which is exactly what the request-path clause forbids.
/// </para>
/// <para>
/// <b>The sync registry is outside the scanned set.</b> It is a deliberate singleton that holds connections, not
/// authority: every frame that writes re-reads the Membership, and a lease is only ever narrowed by a push.
/// </para>
/// <para>
/// <b>The oracle is a synthetic type</b> in this assembly, scanned by the same method with the same predicate, which it
/// must catch.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "NFR-2")]
[Trait("Requirement", "AD-1")]
public sealed class AuthorisationStateGateTests
{
    private static readonly string[] ScannedNamespaces = ["Yello.Host.Spaces", "Yello.Host.Sessions", "Yello.Host.ApiTokens"];

    private static readonly string[] ScannedTypes =
    [
        "Yello.Infrastructure.Persistence.MembershipActiveSpaceResolver",
        "Yello.Infrastructure.Persistence.ApiTokenStore",
        "Yello.Infrastructure.Persistence.AccountSessionStore",
    ];

    private static readonly string[] MutableHolders =
    [
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.Generic.List`1",
        "System.Lazy`1",
        "Microsoft.Extensions.Caching.Memory.MemoryCache",
        "System.Runtime.Caching.MemoryCache",
    ];

    private static readonly string[] ImmutableTypes =
    [
        "System.String", "System.Guid", "System.TimeSpan", "System.DateTime", "System.DateTimeOffset", "System.Decimal",
        "System.Type", "System.Text.RegularExpressions.Regex", "System.Text.CompositeFormat",
    ];

    private static readonly string[] ImmutableNamespaces = ["System.Collections.Frozen", "System.Collections.Immutable"];

    private static readonly Regex SingletonRegistration = new(@"AddSingleton<\s*(?:[\w.]+\s*,\s*)?([\w.]+)\s*>", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>
    /// The authorisation path holds no mutable static field and no singleton-held collection or cache.
    /// </summary>
    [Fact(Skip = "red: AC7 - the gate finds AntiforgeryRequirement.SafeMethods, a static readonly HashSet<string>; develop decides FrozenSet or a stated exemption (Q10)")]
    public void No_mutable_static_or_singleton_held_state_in_the_authorisation_path()
    {
        var singletons = SingletonTypeNames();
        var scanned = new SortedSet<string>(StringComparer.Ordinal);
        var offenders = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var assembly in new[] { ProductionAssemblies.Host, ProductionAssemblies.Infrastructure })
        {
            using var module = ModuleDefinition.ReadModule(assembly.Location);

            foreach (var type in module.GetTypes().Where(InTheAuthorisationPath))
            {
                scanned.Add(type.FullName);
                offenders.UnionWith(OffendingFields(type, singletons.Contains(type.Name)));
            }
        }

        // Vacuity guard: the resolution pipeline and every named type are scanned, so an empty scan cannot pass.
        Assert.Contains("Yello.Host.Spaces.ActiveSpaceResolution", scanned);
        Assert.All(ScannedTypes, name => Assert.Contains(name, scanned));
        Assert.DoesNotContain(scanned, name => name.StartsWith("Yello.Host.Sync.", StringComparison.Ordinal));

        Assert.True(
            offenders.Count == 0,
            "State in the authorisation path outlives the request (AD-1, NFR-2): " + string.Join(", ", offenders));
    }

    /// <summary>
    /// The oracle: the scan catches a planted static Role cache and a singleton holding a dictionary, and passes an
    /// immutable static.
    /// </summary>
    [Fact]
    public void The_scan_catches_a_planted_static_role_cache_and_a_singleton_held_dictionary()
    {
        using var module = ModuleDefinition.ReadModule(typeof(AuthorisationStateGateTests).Assembly.Location);

        string[] plants = [typeof(PlantedRoleCache).FullName!, typeof(PlantedSingletonRoles).FullName!];

        var planted = module.GetTypes()
            .Where(type => plants.Contains(type.FullName, StringComparer.Ordinal))
            .SelectMany(type => OffendingFields(type, type.Name == nameof(PlantedSingletonRoles)))
            .ToList();

        Assert.Contains(planted, offender => offender.Contains("PlantedRoleCache::Roles", StringComparison.Ordinal));
        Assert.Contains(planted, offender => offender.Contains("PlantedSingletonRoles::_roles", StringComparison.Ordinal));
        Assert.DoesNotContain(planted, offender => offender.Contains("Limit", StringComparison.Ordinal));
        Assert.Null(PlantedRoleCache.RoleOf(Guid.Empty));
        Assert.Null(new PlantedSingletonRoles().RoleOf(Guid.Empty));
    }

    private static bool InTheAuthorisationPath(TypeDefinition type)
    {
        var outermost = type;

        while (outermost.DeclaringType is not null)
        {
            outermost = outermost.DeclaringType;
        }

        return ScannedNamespaces.Contains(outermost.Namespace, StringComparer.Ordinal)
            || ScannedTypes.Contains(outermost.FullName, StringComparer.Ordinal);
    }

    private static IEnumerable<string> OffendingFields(TypeDefinition type, bool isSingleton) =>
        type.Fields
            .Where(field => !IsCompilerGenerated(field))
            .Where(field => field.IsStatic ? IsMutableStatic(field) : isSingleton && HoldsMutableState(field.FieldType))
            .Select(field => $"{type.FullName}::{field.Name} ({field.FieldType.FullName})");

    private static bool IsMutableStatic(FieldDefinition field) =>
        !field.HasConstant && (!field.IsInitOnly || HoldsMutableState(field.FieldType) || !IsImmutable(field.FieldType));

    private static bool HoldsMutableState(TypeReference type)
    {
        var name = type is GenericInstanceType generic ? generic.ElementType.FullName : type.FullName;

        if (name == "System.Lazy`1" && type is GenericInstanceType lazy)
        {
            return !IsImmutable(lazy.GenericArguments[0]);
        }

        return MutableHolders.Contains(name, StringComparer.Ordinal) || type.IsArray;
    }

    private static bool IsImmutable(TypeReference type)
    {
        if (type.IsPrimitive || ImmutableTypes.Contains(type.FullName, StringComparer.Ordinal))
        {
            return true;
        }

        var element = type is GenericInstanceType generic ? generic.ElementType : type;

        if (ImmutableNamespaces.Contains(element.Namespace, StringComparer.Ordinal))
        {
            return true;
        }

        var definition = SafeResolve(element);

        return definition is not null && definition.IsEnum;
    }

    private static TypeDefinition? SafeResolve(TypeReference type)
    {
        try
        {
            return type.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }
    }

    private static bool IsCompilerGenerated(FieldDefinition field) =>
        field.Name.StartsWith('<')
        || field.DeclaringType.Name.StartsWith('<')
        || field.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

    /// <summary>
    /// The simple names of every type registered as a singleton: by the infrastructure's composition method, read from the
    /// container it builds, and by the Host's <c>Program.cs</c>, read from its text because top-level statements offer no
    /// composition method to call.
    /// </summary>
    private static HashSet<string> SingletonTypeNames()
    {
        var names = new ServiceCollection()
            .AddYelloInfrastructure(connectionString: null)
            .Where(descriptor => descriptor.Lifetime == ServiceLifetime.Singleton)
            .SelectMany(descriptor => new[] { descriptor.ServiceType, descriptor.ImplementationType })
            .OfType<Type>()
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

        var program = File.ReadAllText(Path.Combine(RepositoryLayout.Root.FullName, "Yello.Host", "Program.cs"));

        foreach (Match match in SingletonRegistration.Matches(program))
        {
            names.Add(match.Groups[1].Value.Split('.')[^1]);
        }

        // Vacuity guard: the Host registers the Space request establishment as a singleton, so a read that misses it is
        // not reading the registrations.
        Assert.Contains("SpaceRequestEstablishment", names);

        return names;
    }
}
