namespace Yello.Tests.Architecture;

/// <summary>
/// The authorisation-state gate's planted static Role cache: the shape the gate exists to catch.
/// </summary>
internal static class PlantedRoleCache
{
    private const int Limit = 3;

    private static readonly Dictionary<Guid, string> Roles = [];

    /// <summary>
    /// A Role served from the cache.
    /// </summary>
    /// <param name="membershipId">The Membership.</param>
    /// <returns>The cached Role, or <c>null</c>.</returns>
    public static string? RoleOf(Guid membershipId) => Roles.Count < Limit ? Roles.GetValueOrDefault(membershipId) : null;
}

/// <summary>
/// The authorisation-state gate's planted singleton holding a dictionary of Roles; the gate's oracle treats it as a
/// singleton by name.
/// </summary>
internal sealed class PlantedSingletonRoles
{
    private readonly Dictionary<Guid, string> _roles = [];

    /// <summary>
    /// A Role served from the singleton's dictionary.
    /// </summary>
    /// <param name="membershipId">The Membership.</param>
    /// <returns>The held Role, or <c>null</c>.</returns>
    public string? RoleOf(Guid membershipId) => _roles.GetValueOrDefault(membershipId);
}
