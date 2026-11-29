using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// Three more shapes of client state that outlive a Space, each proved against a plant: a <c>static readonly</c> field
/// whose declared type is a read-only interface but whose value is a mutable collection; a <c>static readonly</c> mutable
/// object that is not a collection; and a singleton registered through a <see cref="ServiceDescriptor"/> rather than an
/// <c>AddSingleton</c> call. The sync connection and its inbound queue are the next client-held state, so the gate is
/// tightened before they land.
/// </summary>
/// <remarks>
/// The detectors these plants exercise are the gate's own. Today each misses its plant: the collection detector judges the
/// declared type, nothing judges a non-collection object, and the singleton scan looks for a method named for singletons.
/// Extend the detectors (or add new ones beside them) until each plant is reported, then keep the live gates green.
/// </remarks>
public sealed partial class ClientStaticStateGateTests
{
    /// <summary>
    /// A <c>static readonly IReadOnlyList&lt;string&gt;</c> initialised with a <c>List&lt;string&gt;</c> is a mutable
    /// collection behind a read-only name, and is reported.
    /// </summary>
    [Fact(Skip = "red: AC12 - the collection detector judges the declared type, so an interface-typed field holding a List passes")]
    [Trait("Priority", "P1")]
    public void The_detector_fires_on_an_interface_typed_field_holding_a_mutable_collection() =>
        Assert.Single(SharedStateOf(typeof(PlantedInterfaceTypedCollection)));

    /// <summary>
    /// A <c>static readonly StringBuilder</c> is mutable shared state though it is no collection, and is reported.
    /// </summary>
    [Fact(Skip = "red: AC12 - no detector judges a static readonly mutable object that is not a collection")]
    [Trait("Priority", "P1")]
    public void The_detector_fires_on_a_static_readonly_mutable_object()
    {
        Assert.Single(SharedStateOf(typeof(PlantedMutableObject)));

        // Anchor: an immutable object in the same shape is not reported, so the detector is not "every static readonly".
        Assert.Empty(SharedStateOf(typeof(PlantedImmutable)));
    }

    /// <summary>
    /// A <see cref="ServiceDescriptor"/> constructed with <see cref="ServiceLifetime.Singleton"/> and added to the collection
    /// is a singleton registration, and is reported.
    /// </summary>
    [Fact(Skip = "red: AC12 - the singleton scan reads only calls to methods named for singletons")]
    [Trait("Priority", "P1")]
    public void The_detector_fires_on_a_singleton_registered_through_a_service_descriptor()
    {
        var planted = new ServiceCollection();

        PlantedSingletonDescriptor.Register(planted);

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(planted).Lifetime);
        Assert.Contains(
            SingletonRegistrations(typeof(ClientStaticStateGateTests).Assembly.Location),
            caller => caller.Contains(nameof(PlantedSingletonDescriptor), StringComparison.Ordinal));
    }

    private static List<string> SharedStateOf(Type planted) =>
        [.. WritableStatics([planted]).Concat(MutableCollectionStatics([planted]))];

    internal static class PlantedInterfaceTypedCollection
    {
        internal static readonly IReadOnlyList<string> Seen = new List<string>();
    }

    internal static class PlantedMutableObject
    {
        internal static readonly StringBuilder Pending = new();
    }

    internal static class PlantedSingletonDescriptor
    {
        internal static void Register(IServiceCollection services) =>
            services.Add(new ServiceDescriptor(typeof(object), _ => new object(), ServiceLifetime.Singleton));
    }
}
