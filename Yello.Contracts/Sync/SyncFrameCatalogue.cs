using System.Collections.Frozen;
using Yello.Contracts.Tasks;

namespace Yello.Contracts.Sync;

/// <summary>
/// For each inbound frame that reads or writes Space data, the REST route it is equivalent to. The isolation suites read it
/// to decide which rows run a real socket and which assert that no frame reaches their route.
/// </summary>
/// <remarks>
/// A new frame type that reaches Space data must be added here, or a row on its route would assert nothing reaches it while
/// something does.
/// </remarks>
public static class SyncFrameCatalogue
{
    /// <summary>
    /// The inbound frame type, mapped to the route template it is equivalent to.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Equivalents { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SyncFrameTypes.Join] = TaskRoutes.DescriptionState,
        [SyncFrameTypes.Changes] = TaskRoutes.DescriptionChanges,
    }.ToFrozenDictionary(StringComparer.Ordinal);
}
