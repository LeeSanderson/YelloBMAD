using Yello.Domain.Memberships;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The parity sweep's world: one Space whose Owner created it, and an Admin, a Member and a Viewer who each joined through
/// an Invitation at that Role and issued themselves a Token bound there.
/// </summary>
/// <remarks>
/// Every Membership arrives through the product, so <c>FK_Membership_Account_AccountId</c>,
/// <c>AK_Membership_SpaceId_AccountId</c> and <c>UX_Membership_SpaceId_Owner</c> are the product's to keep; nothing is
/// written by hand. The joining helper is the harness's one copy, shared with the Viewer and Membership rows.
/// </remarks>
internal static partial class IsolationCases
{
    /// <summary>
    /// A fresh Space holding one Account at each Role, each with a Session and a Token for it.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <returns>The Space's Owner and the actor holding each Role, all seen from that Space.</returns>
    internal static async Task<ParityWorld> ParityWorldAsync(IsolationWorld world)
    {
        var owner = await world.NewActorAsync("Po");

        HoldsIdentity(owner);

        var admin = await JoinedThroughTheProductAsync(world, owner, "Pa", "admin");
        var member = await JoinedThroughTheProductAsync(world, owner, "Pm", "member");
        var viewer = await JoinedThroughTheProductAsync(world, owner, "Pv", "viewer");

        return new ParityWorld(
            owner.SpaceId,
            new Dictionary<Role, ProductActor>
            {
                [Role.Owner] = owner,
                [Role.Admin] = admin,
                [Role.Member] = member,
                [Role.Viewer] = viewer,
            });
    }
}

/// <summary>
/// The sweep's one Space and who holds each Role in it.
/// </summary>
/// <param name="SpaceId">The Space.</param>
/// <param name="ByRole">The actor holding each Role, seen from the Space (its Session, and a Token bound there).</param>
internal sealed record ParityWorld(Guid SpaceId, IReadOnlyDictionary<Role, ProductActor> ByRole);
