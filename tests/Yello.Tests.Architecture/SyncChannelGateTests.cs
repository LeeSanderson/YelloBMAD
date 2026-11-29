using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The sync channel's shape, read from the compiled assemblies and the build: no backplane anywhere in production (one
/// replica, process-local leases); the close codes and frame types declared once in the contract and nowhere else as
/// literals; the channel's per-frame authority held by named members in <c>Yello.Host.Sync</c>, with the
/// <c>MembershipChanged</c> subscriber among them; and the Account-wide end a port in the Application layer, so
/// Infrastructure never reaches the Host.
/// </summary>
/// <remarks>
/// <para>
/// Types that do not exist yet are found by name, never by <c>typeof</c>, so this file compiles before they do.
/// </para>
/// <para>
/// The existing timer, polling and merge-port gates are not repeated here: they must stay green unchanged.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AD-8")]
[Trait("Requirement", "AD-14")]
public sealed class SyncChannelGateTests
{
    private const string SyncContractsNamespace = "Yello.Contracts.Sync";

    private const string SyncHostNamespace = "Yello.Host.Sync";

    private static readonly string[] BackplanePrefixes =
    [
        "Microsoft.AspNetCore.SignalR",
        "Microsoft.Azure.SignalR",
        "StackExchange.Redis",
        "Azure.Messaging.WebPubSub",
        "Microsoft.Azure.WebPubSub",
    ];

    private static readonly (int Code, string Reason)[] CloseReasons =
    [
        (4400, "protocol-error"),
        (4401, "session-ended"),
        (4403, "access-ended"),
        (4408, "idle"),
        (4409, "role-changed"),
        (4503, "restarting"),
    ];

    private static readonly string[] FrameTypes =
    [
        "answer", "arrived", "changes", "edit-refused", "join", "joined", "leave", "ping", "pong", "refused", "welcome",
    ];

    /// <summary>
    /// No production assembly references a backplane, and no project or central package file names one: the lease registry
    /// is process-local on one replica, never shared through SignalR, Redis or Web PubSub.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AR-17")]
    public void No_production_code_references_a_backplane()
    {
        var referenced = ProductionAssemblies.All
            .SelectMany(assembly => assembly.GetReferencedAssemblies().Select(reference => $"{assembly.GetName().Name} -> {reference.Name}"))
            .ToList();

        // Anchor: the scan read real references, so "none is a backplane" is about something.
        Assert.Contains(referenced, reference => reference.EndsWith("-> Yello.Contracts", StringComparison.Ordinal));
        Assert.Equal([], Backplanes(referenced));

        var buildFiles = RepositoryLayout.EnumerateSourceFiles("*.csproj")
            .Concat(RepositoryLayout.EnumerateSourceFiles("*.props"))
            .Where(file => !RepositoryLayout.RelativePath(file).StartsWith("tests/", StringComparison.Ordinal))
            .Select(file => $"{RepositoryLayout.RelativePath(file)}: {File.ReadAllText(file.FullName)}")
            .ToList();

        Assert.NotEmpty(buildFiles);
        Assert.Equal([], Backplanes(buildFiles));
    }

    /// <summary>
    /// The backplane scan reports a planted reference and passes a lookalike.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    public void The_backplane_scan_reports_a_planted_reference()
    {
        Assert.Single(Backplanes(["Yello.Host -> Microsoft.AspNetCore.SignalR.Core"]));
        Assert.Single(Backplanes(["<PackageVersion Include=\"StackExchange.Redis\" Version=\"2.8.0\" />"]));
        Assert.Empty(Backplanes(["Yello.Host -> Microsoft.AspNetCore.WebSockets"]));
    }

    /// <summary>
    /// The contract declares each close code once, with its stable reason: <c>SyncCloseReasons</c> in
    /// <c>Yello.Contracts.Sync</c> holds exactly the six pairs.
    /// </summary>
    [Fact(Skip = "red: AC4 - Yello.Contracts.Sync.SyncCloseReasons does not exist")]
    [Trait("Requirement", "AD-19")]
    public void The_contract_declares_every_close_code_and_reason_once()
    {
        var reasons = ContractType("SyncCloseReasons");
        var declared = reasons.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(int))
            .Select(field => Convert.ToInt32(field.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture))
            .Order()
            .ToList();
        var texts = reasons.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => field.GetRawConstantValue() as string)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(CloseReasons.Select(pair => pair.Code), declared);
        Assert.Equal(CloseReasons.Select(pair => pair.Reason).Order(StringComparer.Ordinal), texts);
    }

    /// <summary>
    /// No production assembly but the contract carries a close reason as a string literal: the Host and the client read
    /// the contract's constant, so a reason cannot drift between them.
    /// </summary>
    [Fact(Skip = "red: AC4 - the close reasons are not yet declared in the contract")]
    [Trait("Requirement", "AD-19")]
    public void No_close_reason_is_a_literal_outside_the_contract()
    {
        Assert.Contains(CloseReasons[0].Reason, StringLiterals(ProductionAssemblies.Contracts));

        var outside = ProductionAssemblies.All
            .Where(assembly => assembly != ProductionAssemblies.Contracts)
            .SelectMany(assembly => StringLiterals(assembly)
                .Where(literal => Array.Exists(CloseReasons, pair => pair.Reason == literal) && literal != "idle")
                .Select(literal => $"{assembly.GetName().Name}: \"{literal}\""))
            .ToList();

        Assert.Equal([], outside);
    }

    /// <summary>
    /// The frame vocabulary is locked: <c>SyncFrameTypes</c> declares exactly the inbound and outbound frame types, so a new
    /// frame is a visible change to the contract, versioned alongside the API.
    /// </summary>
    [Fact(Skip = "red: AC3, AC11 - Yello.Contracts.Sync.SyncFrameTypes does not exist")]
    [Trait("Requirement", "AD-19")]
    public void The_frame_vocabulary_is_exactly_the_contracts()
    {
        var declared = ContractType("SyncFrameTypes").GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => field.GetRawConstantValue() as string)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(FrameTypes, declared);
    }

    /// <summary>
    /// No type in <c>Yello.Contracts.Sync</c> names an ASP.NET Core or merge implementation type: frames are plain
    /// records the client shares.
    /// </summary>
    [Fact(Skip = "red: AC3 - the Yello.Contracts.Sync namespace does not exist")]
    [Trait("Requirement", "AD-11")]
    public void The_frame_contracts_name_no_ASP_NET_or_merge_type()
    {
        var frames = ProductionAssemblies.Contracts.GetTypes().Where(type => type.Namespace == SyncContractsNamespace).ToList();

        Assert.NotEmpty(frames);

        var named = frames
            .SelectMany(type => type.GetProperties().Select(property => (type, property.PropertyType)))
            .Where(pair => (pair.PropertyType.Namespace ?? string.Empty).StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                || (pair.PropertyType.Namespace ?? string.Empty).StartsWith("Yello.Merge", StringComparison.Ordinal))
            .Select(pair => $"{pair.type.FullName} -> {pair.PropertyType.FullName}")
            .ToList();

        Assert.Equal([], named);
    }

    /// <summary>
    /// The channel's authority lives in named members of the pipeline in <c>Yello.Host.Sync</c>: the frame dispatcher, the
    /// lease registry, and the scoped <c>MembershipChanged</c> subscriber; the Account-wide end is an Application port that
    /// the Host implements.
    /// </summary>
    [Fact(Skip = "red: AC7, AC14 - Yello.Host.Sync and ISyncSessions do not exist")]
    [Trait("Requirement", "AD-9")]
    [Trait("Requirement", "AD-21")]
    public void The_channel_is_held_by_named_members_and_the_subscriber_is_among_them()
    {
        var host = ProductionAssemblies.Host.GetTypes().Where(type => type.Namespace == SyncHostNamespace).ToList();

        Assert.Contains(host, type => type.Name == "SyncFrameDispatcher");
        Assert.Contains(host, type => type.Name == "SyncLeaseRegistry");

        var subscriber = Assert.Single(host, type => type.Name == "SyncLeaseInvalidation");

        Assert.Contains(subscriber.GetInterfaces(), contract => contract.FullName == "Yello.Application.Memberships.IMembershipChangeSubscriber");

        var port = Assert.Single(ProductionAssemblies.Application.GetTypes(), type => type.Name == "ISyncSessions");

        Assert.True(port.IsInterface, $"{port.FullName} is not an interface.");
        Assert.Contains(host, type => type.GetInterfaces().Contains(port));
        Assert.DoesNotContain(ProductionAssemblies.Infrastructure.GetTypes(), type => type.GetInterfaces().Contains(port));
    }

    /// <summary>
    /// The lease registry reads the editors-per-Task limit from the bound registry and declares no limit of its own: no
    /// integer literal 10 is loaded in any method of the sync types.
    /// </summary>
    [Fact(Skip = "red: AC6 - the lease registry does not exist")]
    [Trait("Requirement", "AD-25")]
    [Trait("Requirement", "NFR-8")]
    public void The_editor_bound_is_read_from_the_bound_registry_and_never_restated()
    {
        using var module = ModuleDefinition.ReadModule(ProductionAssemblies.Host.Location);
        var sync = module.GetTypes().Where(type => type.Namespace == SyncHostNamespace).ToList();

        Assert.NotEmpty(sync);

        var restated = (
            from type in sync
            from method in type.Methods
            where method.HasBody
            from instruction in method.Body.Instructions
            where instruction.OpCode == OpCodes.Ldc_I4_S && instruction.Operand is sbyte and 10
                || instruction.OpCode == OpCodes.Ldc_I4 && instruction.Operand is int and 10
            select $"{type.FullName}.{method.Name}").Distinct(StringComparer.Ordinal).ToList();

        Assert.Equal([], restated);
        Assert.Contains(sync.SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions),
            instruction => instruction.Operand is MethodReference called && called.DeclaringType.Name == "BoundRegistry");
    }

    private static Type ContractType(string name) =>
        Assert.Single(ProductionAssemblies.Contracts.GetTypes(), type => type.Namespace == SyncContractsNamespace && type.Name == name);

    private static List<string> Backplanes(IEnumerable<string> lines) =>
        [.. lines.Where(line => Array.Exists(BackplanePrefixes, prefix => line.Contains(prefix, StringComparison.Ordinal)))];

    private static HashSet<string> StringLiterals(Assembly assembly)
    {
        using var module = ModuleDefinition.ReadModule(assembly.Location);

        return [.. (
            from type in module.GetTypes()
            from method in type.Methods
            where method.HasBody
            from instruction in method.Body.Instructions
            where instruction.OpCode == OpCodes.Ldstr
            select instruction.Operand as string ?? string.Empty)
            .Concat(
                from type in module.GetTypes()
                from field in type.Fields
                where field.HasConstant && field.Constant is string
                select field.Constant as string ?? string.Empty)];
    }
}
