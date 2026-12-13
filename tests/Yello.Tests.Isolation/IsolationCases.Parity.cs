using System.Net;
using System.Text.Json;
using Xunit;
using Yello.Contracts.Spaces;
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

    /// <summary>
    /// One Account owning two populated Spaces, each also holding a pending Invitation and a pending ownership offer to a
    /// Member who joined through the product, so every list read in the first has rows of its own and the second has
    /// identities a leaking list would show.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <returns>The two Spaces and, for each, the identities its Invitation and offer added.</returns>
    internal static async Task<EnumerationWorld> EnumerationWorldAsync(IsolationWorld world)
    {
        var (first, second) = await world.OwnerOfTwoAsync("En");

        return new EnumerationWorld(
            first,
            second,
            await PendingInvitationAndOfferAsync(world, first.Actor, "Ea"),
            await PendingInvitationAndOfferAsync(world, second.Actor, "Eb"));
    }

    private static async Task<IReadOnlyList<string>> PendingInvitationAndOfferAsync(IsolationWorld world, ProductActor owner, string label)
    {
        var (invitationId, address, _) = await InviteWithTokenAsync(world, owner, InvitationWire.FreshAddress(label), "member");
        var joined = await JoinedThroughTheProductAsync(world, owner, label, "member");
        var membership = await world.Database.MembershipOfAsync(owner.SpaceId, joined.AccountId);
        var offered = await owner.SendAsync(IsolationSurface.Session, HttpMethod.Post, OwnershipOfferRoutes.OffersOf(owner.SpaceId), OwnershipOfferWire.Body(membership.Id), headers: null);

        Assert.True(offered.StatusCode == HttpStatusCode.Created, $"Seeding an ownership offer through the product: {offered.StatusCode} {offered.Body}");

        using var document = JsonDocument.Parse(offered.Body);

        return
        [
            address,
            invitationId.ToString("D"),
            joined.EmailAddress,
            joined.DisplayName,
            membership.Id.ToString("D"),
            document.RootElement.GetProperty("id").GetGuid().ToString("D"),
        ];
    }
}

/// <summary>
/// The enumeration case's world: one Account's two Spaces, seen from each.
/// </summary>
/// <param name="First">The Space the Token reads in.</param>
/// <param name="Second">The same Account's other Space.</param>
/// <param name="FirstIdentities">The first Space's Invitation address and id, joined Member's address, name and Membership id, and offer id.</param>
/// <param name="SecondIdentities">The same identities in the second Space.</param>
internal sealed record EnumerationWorld(SeededSpace First, SeededSpace Second, IReadOnlyList<string> FirstIdentities, IReadOnlyList<string> SecondIdentities);

/// <summary>
/// The sweep's one Space and who holds each Role in it.
/// </summary>
/// <param name="SpaceId">The Space.</param>
/// <param name="ByRole">The actor holding each Role, seen from the Space (its Session, and a Token bound there).</param>
internal sealed record ParityWorld(Guid SpaceId, IReadOnlyDictionary<Role, ProductActor> ByRole);
