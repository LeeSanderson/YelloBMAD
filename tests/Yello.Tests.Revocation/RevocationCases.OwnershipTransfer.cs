using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Spaces;
using Yello.Tests.Shared;

namespace Yello.Tests.Revocation;

/// <summary>
/// The ownership transfer's row: the row's actor, Owner of its Personal Space, offers ownership to an Admin it invited, and
/// the Admin accepts through the product. The offerer is then an Admin there, on the same Session and the same Token.
/// </summary>
internal static partial class RevocationCases
{
    private const string InsufficientRoleKind = "InsufficientRole";

    private static readonly ConditionalWeakTable<RevocationContext, TransferredOwnership> Transferred = new();

    /// <summary>
    /// A fresh Account joins the actor's Space as Admin; both HTTP surfaces read the pending offer (<c>200</c> or
    /// <c>204</c>, the anchor: the Owner held the capability on that credential); the actor offers ownership to the Admin
    /// (<c>201</c>); the Admin accepts (<c>204</c>). The acceptance is the act.
    /// </summary>
    private static async Task OwnershipAcceptedFromTheOwnerAsync(RevocationContext context)
    {
        var (world, actor) = (context.World, context.Actor);
        var recipient = await world.NewActorAsync();

        var newOwner = await JoinOwnersSpaceAsync(world, actor, recipient, "admin", "rev-new-owner");

        var recipientMembership = await world.Database.MembershipOfAsync(actor.SpaceId, recipient.AccountId);

        foreach (var surface in IsolationSurfaces.Http)
        {
            var anchor = await actor.SendAsync(surface, HttpMethod.Get, OwnershipOfferRoutes.PendingOf(actor.SpaceId));

            Assert.True(anchor.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, $"As Owner, {surface} reads the pending offer before the transfer: {anchor.StatusCode} {anchor.Body}");
        }

        var offered = await actor.SendAsync(IsolationSurface.Session, HttpMethod.Post, OwnershipOfferRoutes.OffersOf(actor.SpaceId), OwnershipOfferWire.Body(recipientMembership.Id), headers: null);

        Assert.True(offered.StatusCode == HttpStatusCode.Created, $"Offering ownership through the product: {offered.StatusCode} {offered.Body}");

        var offer = OwnershipOfferWire.Parse(offered.Body);

        await SyncWatch.BeforeActAsync(context, actor);
        SyncWatch.RemainsAfter(context, newOwner);
        await SyncWatch.ActStartingAsync(context);

        var accepted = await recipient.SendAsync(IsolationSurface.Session, HttpMethod.Post, OwnershipOfferRoutes.AcceptanceOf(actor.SpaceId, offer.Id), body: null, headers: null);

        Assert.True(accepted.StatusCode == HttpStatusCode.NoContent, $"The Admin's acceptance through the product: {accepted.StatusCode} {accepted.Body}");

        Transferred.AddOrUpdate(context, new TransferredOwnership(recipientMembership.Id));
    }

    /// <summary>
    /// After <see cref="OwnershipAcceptedFromTheOwnerAsync"/>, the very next request on the surface is an Owner-only one, and
    /// it is governed at Admin: an ownership offer is <c>403 insufficient-role</c> naming <c>offer-ownership-transfer</c>,
    /// recorded once as <c>InsufficientRole</c>; the Space is still read, at <c>admin</c>; and the Account still holds exactly
    /// the one Token it registered with, so the narrowing reached a credential that was never reissued.
    /// </summary>
    private sealed record GovernedAsFormerOwner() : NextAnswer("403 offer-ownership-transfer on the very next offer, recorded; still read at admin; the same Token")
    {
        public override async Task VerifyAsync(RevocationContext context, IsolationSurface surface)
        {
            Assert.True(Transferred.TryGetValue(context, out var transfer), "The event recorded no transfer.");

            var (world, actor) = (context.World, context.Actor);
            var before = await world.Database.RefusalKindsAsync(actor.AccountId, actor.SpaceId);
            var refused = await actor.SendAsync(surface, HttpMethod.Post, OwnershipOfferRoutes.OffersOf(actor.SpaceId), OwnershipOfferWire.Body(transfer.RecipientMembershipId), headers: null);

            Assert.True(refused.StatusCode == HttpStatusCode.Forbidden, $"{surface}: the former Owner's very next offer answered {refused.StatusCode} {refused.Body}");
            Assert.Contains(ProblemTypes.InsufficientRole, refused.Body, StringComparison.Ordinal);
            Assert.Contains(OwnershipOfferWire.CapabilityCode, refused.Body, StringComparison.Ordinal);

            var after = await world.Database.RefusalKindsAsync(actor.AccountId, actor.SpaceId);

            Assert.Equal(before.Count(kind => kind == InsufficientRoleKind) + 1, after.Count(kind => kind == InsufficientRoleKind));

            var read = await actor.SendAsync(surface, HttpMethod.Get, SpaceRoutes.ActiveOf(actor.SpaceId));

            Assert.True(read.StatusCode == HttpStatusCode.OK, $"{surface}: the former Owner's read answered {read.StatusCode} {read.Body}");

            using (var document = JsonDocument.Parse(read.Body))
            {
                Assert.Equal("admin", document.RootElement.GetProperty("role").GetString());
            }

            Assert.Equal(1, await world.Database.TokenCountAsync(actor.AccountId, actor.SpaceId));
        }
    }

    /// <summary>
    /// What the transfer's verification needs from its event.
    /// </summary>
    /// <param name="RecipientMembershipId">The new Owner's Membership, the one the probe offers to.</param>
    private sealed record TransferredOwnership(Guid RecipientMembershipId);
}
