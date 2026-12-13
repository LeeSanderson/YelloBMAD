using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// The response and frame part of a snapshot: every <c>Yello.Contracts</c> type the API answers with, and every sync frame,
/// as JSON members named, typed and made nullable by the web defaults both ends use.
/// </summary>
/// <remarks>
/// <para>
/// <b>The schema exporter decides type, format and nullability</b>, from the records' annotations
/// (<c>TreatNullObliviousAsNonNullable</c>); the serializer's own contract names the members and the CLR type behind a
/// nested object or an array's items, so a nested contract type is a shape of its own and is referred to by name.
/// </para>
/// <para>
/// <b>The responses are every public <c>*Response</c> type</b> outside the sync namespace, and everything they reach.
/// </para>
/// </remarks>
internal static class ContractShapes
{
    private const string SyncNamespace = "Yello.Contracts.Sync";

    private static readonly JsonSchemaExporterOptions Exporting = new() { TreatNullObliviousAsNonNullable = true };

    /// <summary>
    /// Every response type, and every contract type a response reaches.
    /// </summary>
    /// <returns>The shapes, by type name.</returns>
    public static IReadOnlyList<SnapshotShape> Responses()
    {
        var roots = ProductionAssemblies.Contracts.GetTypes()
            .Where(type => type is { IsPublic: true, IsClass: true, IsAbstract: false }
                && type.Name.EndsWith("Response", StringComparison.Ordinal)
                && type.Namespace != SyncNamespace);

        var shapes = new Dictionary<string, SnapshotShape>(StringComparer.Ordinal);
        var named = new Dictionary<string, Type>(StringComparer.Ordinal);
        var pending = new Queue<Type>(roots);

        while (pending.TryDequeue(out var type))
        {
            if (named.TryGetValue(NameOf(type), out var known))
            {
                // Two contract types under one name would make the snapshot describe one of them twice.
                Assert.True(known == type, $"{known.FullName} and {type.FullName} are both named {NameOf(type)} in the snapshot.");

                continue;
            }

            named[NameOf(type)] = type;

            var (members, reached) = MembersOf(type);

            shapes[NameOf(type)] = new SnapshotShape(NameOf(type), members);

            foreach (var next in reached)
            {
                pending.Enqueue(next);
            }
        }

        return [.. shapes.Values];
    }

    /// <summary>
    /// Every frame of the sync subprotocol, by its <c>type</c>.
    /// </summary>
    /// <returns>The shapes, by frame type.</returns>
    public static IReadOnlyList<SnapshotShape> Frames() =>
    [
        .. ProductionAssemblies.Contracts.GetTypes()
            .Where(type => type is { IsPublic: true, IsClass: true } && type.Namespace == SyncNamespace && type.Name.EndsWith("Frame", StringComparison.Ordinal))
            .Select(type => new SnapshotShape(FrameTypeOf(type), MembersOf(type).Members)),
    ];

    /// <summary>
    /// The JSON members of a contract type, as the web defaults write and read them.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>Its members, and the contract types its members reach.</returns>
    public static (IReadOnlyList<SnapshotMember> Members, IReadOnlyList<Type> Reached) MembersOf(Type type)
    {
        var schema = JsonSchemaExporter.GetJsonSchemaAsNode(JsonSerializerOptions.Web, type, Exporting);
        var properties = schema["properties"]?.AsObject() ?? throw new InvalidOperationException($"{type.Name} exports no properties.");
        var required = (schema["required"] as JsonArray)?.Select(name => name?.GetValue<string>()).ToHashSet(StringComparer.Ordinal) ?? [];
        var members = new List<SnapshotMember>();
        var reached = new List<Type>();

        // A property the serializer never writes (JsonIgnore) keeps its JsonPropertyInfo but has no schema: not a member.
        foreach (var property in JsonSerializerOptions.Web.GetTypeInfo(type).Properties.Where(property => properties.ContainsKey(property.Name)))
        {
            var (member, contract) = MemberOf(property, properties[property.Name], required.Contains(property.Name));

            members.Add(member);
            reached.AddRange(contract);
        }

        return (members, reached);
    }

    private static (SnapshotMember Member, IEnumerable<Type> Reached) MemberOf(JsonPropertyInfo property, JsonNode? node, bool required)
    {
        var types = TypesOf(node);
        var jsonType = types.Count == 0 ? "any" : string.Join('|', types);
        var clr = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var format = node?["format"]?.GetValue<string>();
        IEnumerable<Type> reached = [];

        if (types.Contains("array") && ElementOf(clr) is { } element)
        {
            format = $"of {ItemOf(element, node?["items"])}";
            reached = Contract(element) ? [element] : [];
        }
        else if (types.Contains("object") && Contract(clr))
        {
            format = NameOf(clr);
            reached = [clr];
        }
        else
        {
            // A scalar: its type and format are all there is.
        }

        return (new SnapshotMember(property.Name, jsonType, format, CanBeNull(node), required), reached);
    }

    private static string ItemOf(Type element, JsonNode? items)
    {
        if (Contract(element))
        {
            return NameOf(element);
        }

        var types = TypesOf(items);
        var described = types.Count == 0 ? "any" : string.Join('|', types);
        var format = items?["format"]?.GetValue<string>();

        return format is null ? described : $"{described}/{format}";
    }

    private static List<string> TypesOf(JsonNode? node) => node?["type"] switch
    {
        JsonArray types => [.. types.Select(type => type?.GetValue<string>() ?? string.Empty).Where(type => type != "null").Order(StringComparer.Ordinal)],
        JsonValue type when type.GetValue<string>() != "null" => [type.GetValue<string>()],
        _ => [],
    };

    private static bool CanBeNull(JsonNode? node) => node?["type"] switch
    {
        JsonArray types => types.Any(type => type?.GetValue<string>() == "null"),
        JsonValue type => type.GetValue<string>() == "null",
        _ => false,
    };

    private static Type? ElementOf(Type type) =>
        type.IsArray
            ? type.GetElementType()
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GetGenericArguments()[0];

    private static bool Contract(Type type) => type.Assembly == ProductionAssemblies.Contracts && type.IsClass;

    /// <summary>
    /// The name a contract type has in the snapshot: a nested type under its declaring type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string NameOf(Type type) => type.IsNested ? $"{type.DeclaringType!.Name}.{type.Name}" : type.Name;

    // The frame's own default, read from an instance built with every constructor argument at its default.
    private static string FrameTypeOf(Type frame)
    {
        var constructor = frame.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var instance = constructor.Invoke([.. constructor.GetParameters().Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)]);

        return frame.GetProperty("Type")?.GetValue(instance) as string ?? throw new InvalidOperationException($"{frame.Name} names no frame type.");
    }
}
