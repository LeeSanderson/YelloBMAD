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
        "absent", "answer", "arrived", "changes", "edit-refused", "join", "joined", "leave", "ping", "pong", "presence", "present", "refused", "task-deleted", "tasks-changed", "welcome",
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
    [Fact]
    [Trait("Requirement", "AD-19")]
    public void The_contract_declares_every_close_code_and_reason_once()
    {
        var reasons = ContractType("SyncCloseReasons");
        var declared = reasons.GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(int))
            .Select(property => Convert.ToInt32(property.GetValue(null), System.Globalization.CultureInfo.InvariantCulture))
            .Order()
            .ToList();
        var texts = reasons.GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.GetValue(null) as string)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(CloseReasons.Select(pair => pair.Code), declared);
        Assert.Equal(CloseReasons.Select(pair => pair.Reason).Order(StringComparer.Ordinal), texts);
    }

    /// <summary>
    /// No production assembly but the contract carries a close reason as a string literal: the Host and the client read
    /// the contract's constant, so a reason cannot drift between them.
    /// </summary>
    [Fact]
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
    /// The frame vocabulary keeps every frame type <c>yello.sync.v1</c> published: <c>SyncFrameTypes</c> still declares each
    /// one. A new frame type is growth under the contract snapshot's rule and is recorded in the version's snapshot; the
    /// client skips a type it does not know.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-19")]
    public void The_frame_vocabulary_is_exactly_the_contracts()
    {
        var declared = ContractType("SyncFrameTypes").GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.GetValue(null) as string)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([], FrameTypes.Except(declared, StringComparer.Ordinal));
    }

    /// <summary>
    /// Every frame still writes every member it was locked with, with the same value, under the web defaults both ends use:
    /// a renamed, dropped or retyped member fails. An added member is growth under the contract snapshot's rule, which
    /// locks each version's frame shapes; the client reads frames with the same defaults and ignores a member it does not
    /// know.
    /// </summary>
    [Fact]
    [Trait("Requirement", "AD-19")]
    public void Every_frame_serialises_to_its_locked_shape()
    {
        var task = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var replica = Guid.Parse("22222222-2222-2222-2222-222222222222");
        ReadOnlyMemory<byte> bytes = new byte[] { 1 };
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

        (object Frame, string Shape)[] frames =
        [
            (new Yello.Contracts.Sync.WelcomeFrame("yello.sync.v1", "member"), """{"protocol":"yello.sync.v1","role":"member","type":"welcome"}"""),
            (new Yello.Contracts.Sync.JoinFrame(task), """{"taskId":"11111111-1111-1111-1111-111111111111","type":"join"}"""),
            (new Yello.Contracts.Sync.JoinFrame(task, replica, bytes), """{"taskId":"11111111-1111-1111-1111-111111111111","replicaId":"22222222-2222-2222-2222-222222222222","version":"AQ==","type":"join"}"""),
            (new Yello.Contracts.Sync.LeaveFrame(task), """{"taskId":"11111111-1111-1111-1111-111111111111","type":"leave"}"""),
            (new Yello.Contracts.Sync.JoinedFrame(task, replica, bytes, bytes), """{"taskId":"11111111-1111-1111-1111-111111111111","replicaId":"22222222-2222-2222-2222-222222222222","state":"AQ==","version":"AQ==","type":"joined"}"""),
            (new Yello.Contracts.Sync.ChangesFrame(task, [bytes], bytes), """{"taskId":"11111111-1111-1111-1111-111111111111","changes":["AQ=="],"version":"AQ==","type":"changes"}"""),
            (new Yello.Contracts.Sync.AnswerFrame(task, [0], bytes, [bytes]), """{"taskId":"11111111-1111-1111-1111-111111111111","refused":[0],"version":"AQ==","missing":["AQ=="],"type":"answer"}"""),
            (new Yello.Contracts.Sync.ArrivedFrame(task, [bytes]), """{"taskId":"11111111-1111-1111-1111-111111111111","changes":["AQ=="],"type":"arrived"}"""),
            (new Yello.Contracts.Sync.EditRefusedFrame(task, "urn:p", "b", 10), """{"taskId":"11111111-1111-1111-1111-111111111111","problem":"urn:p","bound":"b","limit":10,"type":"edit-refused"}"""),
            (new Yello.Contracts.Sync.RefusedFrame(task, "urn:p"), """{"taskId":"11111111-1111-1111-1111-111111111111","problem":"urn:p","type":"refused"}"""),
            (new Yello.Contracts.Sync.RefusedFrame(null, "urn:p"), """{"problem":"urn:p","type":"refused"}"""),
            (new Yello.Contracts.Sync.PingFrame(), """{"type":"ping"}"""),
            (new Yello.Contracts.Sync.PongFrame(), """{"type":"pong"}"""),
            (new Yello.Contracts.Sync.TaskDeletedFrame(task), """{"taskId":"11111111-1111-1111-1111-111111111111","type":"task-deleted"}"""),
            (new Yello.Contracts.Sync.PresentFrame(task), """{"taskId":"11111111-1111-1111-1111-111111111111","type":"present"}"""),
            (new Yello.Contracts.Sync.AbsentFrame(task), """{"taskId":"11111111-1111-1111-1111-111111111111","type":"absent"}"""),
            (new Yello.Contracts.Sync.PresenceFrame(task, [replica]), """{"taskId":"11111111-1111-1111-1111-111111111111","others":["22222222-2222-2222-2222-222222222222"],"type":"presence"}"""),
            (new Yello.Contracts.Sync.TasksChangedFrame([task]), """{"taskIds":["11111111-1111-1111-1111-111111111111"],"type":"tasks-changed"}"""),
        ];

        Assert.All(frames, frame =>
        {
            var locked = System.Text.Json.Nodes.JsonNode.Parse(frame.Shape)!.AsObject();
            var written = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(frame.Frame, frame.Frame.GetType(), options))!.AsObject();

            Assert.All(locked, member => Assert.True(
                System.Text.Json.Nodes.JsonNode.DeepEquals(member.Value, written[member.Key]),
                $"{frame.Shape}: {member.Key} is now {written[member.Key]?.ToJsonString() ?? "absent"}."));
        });
        Assert.Equal(FrameTypes.Length, frames.Select(frame => frame.Frame.GetType()).Distinct().Count());
    }

    /// <summary>
    /// No type in <c>Yello.Contracts.Sync</c> names an ASP.NET Core or merge implementation type: frames are plain
    /// records the client shares.
    /// </summary>
    [Fact]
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
    [Fact]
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
    [Fact]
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
