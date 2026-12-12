using System.Text.RegularExpressions;
using System.Xml.Linq;
using Mono.Cecil;
using Xunit;
using Yello.Client.Sessions;
using Yello.Client.Spaces;

namespace Yello.Tests.Architecture;

/// <summary>
/// What the client must hold and say across a disconnection. The connectivity copy is externalised, and the epic's fixed
/// sentence is in it exactly; none of it promises that text is kept ("held", "saved") or alarms ("Retrying",
/// "Connection lost"). The unsent text lives in a scoped client service that holds the description replicas, registers
/// with the Space purge and reads the Session, so it outlives a closed panel and never outlives the Space or the Session.
/// </summary>
/// <remarks>
/// <para>
/// <b>Found by role, not by name.</b> The buffer's name is only recommended, so the gate looks for any client type that
/// holds an <c>ITextReplica</c>, directly or through a field of another client type, and asks that one of them is
/// registered scoped and is wired to both purges.
/// </para>
/// <para>
/// <b>Connectivity copy</b> is any resource value naming the connection's state or the sending of changes: the stems in
/// <see cref="ConnectivityStems"/>.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P1")]
public sealed class ReconnectionClientGateTests
{
    private const string DisconnectedCopy = "Disconnected. Your changes are not yet sent.";

    private const string ReplicaPort = "Yello.Merge.ITextReplica";

    private static readonly string[] ConnectivityStems =
        ["Disconnected", "Reconnected", "not yet sent", "could not be sent", "changes are sent", "could not be reached"];

    private static readonly Regex Promise = new(@"\b(held|saved|retrying)\b|connection lost", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    private static readonly FileInfo ClientCopy =
        new(Path.Combine(RepositoryLayout.Root.FullName, "Yello.Client", "Localisation", "ClientCopy.resx"));

    /// <summary>
    /// The disconnected banner's sentence is one whole resource value, and no connectivity copy says "held", "saved",
    /// "Retrying" or "Connection lost".
    /// </summary>
    [Fact(Skip = "red: AC2 - ClientCopy.resx has no disconnected copy")]
    [Trait("Requirement", "FR-33")]
    [Trait("Requirement", "FR-31")]
    [Trait("Requirement", "UX-DR35")]
    public void The_disconnected_copy_is_externalised_exactly_and_no_connectivity_copy_promises_or_alarms()
    {
        var values = ResourceValues(XDocument.Load(ClientCopy.FullName));

        Assert.Single(values, value => value == DisconnectedCopy);
        Assert.Equal([], ConnectivityBreaches(values));
    }

    /// <summary>
    /// The gate's own oracle, permanent: in planted connectivity copy the matcher reports each banned word, whatever its
    /// case, and reports neither a banned word outside connectivity copy (the deleted-Task sentence says "not saved" and is
    /// not about the connection) nor a word that merely contains one ("shelled").
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-33")]
    public void The_connectivity_copy_matcher_reports_each_banned_word_in_a_plant()
    {
        string[] planted =
        [
            "Disconnected. Your changes are held.",
            "Reconnected. Changes saved.",
            "Disconnected. RETRYING...",
            "Disconnected. Connection lost.",
        ];

        Assert.Equal(planted.Length, ConnectivityBreaches(planted).Count);
        Assert.Empty(ConnectivityBreaches(["This Task was deleted. Your text below was not saved."]));
        Assert.Empty(ConnectivityBreaches(["Disconnected. The shelled text is not yet sent."]));
    }

    /// <summary>
    /// The unsent text outlives the panel and nothing else: some client type that holds description replicas is registered
    /// scoped, registers with <see cref="ActiveSpaceState.RegisterPurge"/>, and reads <see cref="SessionState"/>; and no
    /// replica holder keeps one in a static field.
    /// </summary>
    [Fact(Skip = "red: AC3 - the replica lives in a session owned by the editor component, so it dies with the panel")]
    [Trait("Requirement", "UX-DR31")]
    [Trait("Requirement", "AD-7")]
    [Trait("Requirement", "FR-33")]
    public void A_scoped_client_service_holds_the_description_replicas_and_is_purged_with_the_Space_and_the_Session()
    {
        using var module = ModuleDefinition.ReadModule(ProductionAssemblies.Client.Location);
        var types = module.GetTypes().ToList();
        var holders = ReplicaHolders(types);
        var scoped = ScopedRegistrations(types);

        Assert.NotEmpty(holders);
        Assert.Equal([], types.SelectMany(type => type.Fields).Where(field => field.IsStatic && Mentions(field.FieldType, holders)).Select(field => $"{field.DeclaringType.FullName}.{field.Name}"));

        var buffers = holders
            .Where(holder => scoped.Contains(holder))
            .Where(holder => Calls(types, holder, typeof(ActiveSpaceState).FullName!, nameof(ActiveSpaceState.RegisterPurge)))
            .Where(holder => Reads(types, holder, typeof(SessionState).FullName!))
            .ToList();

        Assert.True(
            buffers.Count > 0,
            "No scoped client service holds the description replicas and registers with both purges; replica holders: "
            + string.Join(", ", holders.Order(StringComparer.Ordinal)));
    }

    private static List<string> ResourceValues(XDocument resx) =>
        [.. (resx.Root ?? throw new InvalidOperationException("ClientCopy.resx has no root.")).Elements("data").Select(data => data.Element("value")?.Value ?? string.Empty)];

    private static List<string> ConnectivityBreaches(IEnumerable<string> values) =>
        [.. values.Where(value => Array.Exists(ConnectivityStems, stem => value.Contains(stem, StringComparison.OrdinalIgnoreCase)) && Promise.IsMatch(value))];

    /// <summary>
    /// The client types that hold a replica in an instance field, directly or through a field of another such type.
    /// </summary>
    private static HashSet<string> ReplicaHolders(List<TypeDefinition> types)
    {
        var holders = new HashSet<string>(StringComparer.Ordinal) { ReplicaPort };
        var grew = true;

        while (grew)
        {
            grew = false;

            foreach (var type in types.Where(type => type.IsClass && !holders.Contains(type.FullName)))
            {
                if (type.Fields.Any(field => !field.IsStatic && Mentions(field.FieldType, holders)))
                {
                    grew |= holders.Add(type.FullName);
                }
            }
        }

        holders.Remove(ReplicaPort);

        return holders;
    }

    private static bool Mentions(TypeReference type, HashSet<string> names) => type switch
    {
        _ when names.Contains(type.FullName) => true,
        GenericInstanceType generic => generic.GenericArguments.Any(argument => Mentions(argument, names)),
        ArrayType array => Mentions(array.ElementType, names),
        _ => false,
    };

    /// <summary>
    /// The service types the composition root registers scoped, by the generic argument of each <c>AddScoped</c> call.
    /// </summary>
    private static HashSet<string> ScopedRegistrations(List<TypeDefinition> types) =>
        [.. from type in types
            from method in type.Methods
            where method.HasBody
            from instruction in method.Body.Instructions
            let called = instruction.Operand as GenericInstanceMethod
            where called is not null && called.Name == "AddScoped"
            from argument in called.GenericArguments
            select argument.FullName];

    /// <summary>
    /// Whether code of <paramref name="holder"/> (its nested types and lambdas included) calls the method.
    /// </summary>
    private static bool Calls(List<TypeDefinition> types, string holder, string declaringType, string method) =>
        BodiesOf(types, holder).Any(instruction =>
            instruction.Operand is MethodReference called && called.Name == method && called.DeclaringType.FullName == declaringType);

    /// <summary>
    /// Whether code of <paramref name="holder"/> calls any member of <paramref name="declaringType"/>.
    /// </summary>
    private static bool Reads(List<TypeDefinition> types, string holder, string declaringType) =>
        BodiesOf(types, holder).Any(instruction =>
            instruction.Operand is MethodReference called && called.DeclaringType.FullName == declaringType);

    private static IEnumerable<Mono.Cecil.Cil.Instruction> BodiesOf(List<TypeDefinition> types, string holder) =>
        from type in types
        where Outermost(type).FullName == holder || type.FullName == holder
        from method in type.Methods
        where method.HasBody
        from instruction in method.Body.Instructions
        select instruction;

    private static TypeDefinition Outermost(TypeDefinition type) =>
        type.DeclaringType is null ? type : Outermost(type.DeclaringType);
}
