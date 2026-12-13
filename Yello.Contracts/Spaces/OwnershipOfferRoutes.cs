namespace Yello.Contracts.Spaces;

/// <summary>
/// The Ownership Offer endpoints' paths, stated once for the client that calls them and the Host that serves them.
/// </summary>
/// <remarks>
/// <b><c>{spaceId}</c> first after the version</b>, so the pipeline resolves the route because of its shape. The offer, the
/// Owner's two reads and the revoke declare <c>OfferOwnershipTransfer</c>, which only the Owner holds. The recipient's read,
/// the acceptance and the decline are decided by row identity - is the caller the Membership the offer names - so they
/// declare <c>ReadProjectsAndTasks</c>, which every Role holds. All seven are served on both surfaces.
/// </remarks>
public static class OwnershipOfferRoutes
{
    /// <summary>
    /// <c>POST</c> an <see cref="OfferOwnershipRequest"/> here: <c>201</c> with the <see cref="OwnershipOfferResponse"/> and a
    /// <c>Location</c> of <see cref="Pending"/>; <c>400 invalid-offer-recipient</c> for a body naming no other Membership of
    /// this Space; <c>409 ownership-offer-pending</c> while another offer is pending.
    /// </summary>
    public static string Offers => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers";

    /// <summary>
    /// <c>GET</c> here: <c>200</c> with the actionable pending <see cref="OwnershipOfferResponse"/>, or <c>204</c> with no body
    /// when there is none. A pending offer past its expiry reads as none.
    /// </summary>
    public static string Pending => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/pending";

    /// <summary>
    /// <c>GET</c> here: <c>200</c> with the <see cref="OwnershipOfferForRecipientResponse"/> when an actionable offer names
    /// the caller's own Membership, or <c>204</c> with no body otherwise - for everyone else, the Owner included.
    /// </summary>
    public static string Mine => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/mine";

    /// <summary>
    /// <c>GET</c> here: <c>200</c> with the <see cref="DeclinedOwnershipOfferResponse"/> when the Space's most recent offer
    /// was declined, or <c>204</c> with no body otherwise - no offer, a pending one, or a latest offer that was accepted,
    /// revoked, lapsed or expired.
    /// </summary>
    public static string Declined => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/declined";

    /// <summary>
    /// <c>DELETE</c> here revokes the offer: <c>204</c> with no body; <c>409 ownership-offer-not-pending</c> for an offer of
    /// this Space that is no longer actionable; the boundary's <c>404</c> for an id that names no offer in this Space.
    /// </summary>
    public static string Offer => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/{offerId:guid}";

    /// <summary>
    /// <c>POST</c> here, with no body, accepts the offer: <c>204</c>; <c>409 ownership-offer-not-pending</c> to its named
    /// recipient once it is no longer actionable; <c>409 owner-role-fixed</c> should the Space meet a second Owner; and the
    /// boundary's <c>404</c> for an id that names no offer to the caller in this Space.
    /// </summary>
    public static string Acceptance => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/{offerId:guid}/acceptance";

    /// <summary>
    /// <c>POST</c> here, with no body, declines the offer: <c>204</c>; <c>409 ownership-offer-not-pending</c> to its named
    /// recipient once it is no longer actionable; the boundary's <c>404</c> for an id that names no offer to the caller here.
    /// </summary>
    public static string Decline => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/ownership-offers/{offerId:guid}/decline";

    /// <summary>
    /// The offer collection of one Space, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string OffersOf(Guid spaceId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers";

    /// <summary>
    /// The pending-offer read of one Space, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string PendingOf(Guid spaceId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/pending";

    /// <summary>
    /// The recipient's read of one Space, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string MineOf(Guid spaceId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/mine";

    /// <summary>
    /// The Owner's declined read of one Space, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string DeclinedOf(Guid spaceId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/declined";

    /// <summary>
    /// One offer of one Space, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="offerId">The offer.</param>
    /// <returns>The path.</returns>
    public static string OfferOf(Guid spaceId, Guid offerId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/{offerId:D}";

    /// <summary>
    /// The acceptance of one offer, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="offerId">The offer.</param>
    /// <returns>The path.</returns>
    public static string AcceptanceOf(Guid spaceId, Guid offerId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/{offerId:D}/acceptance";

    /// <summary>
    /// The decline of one offer, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="offerId">The offer.</param>
    /// <returns>The path.</returns>
    public static string DeclineOf(Guid spaceId, Guid offerId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/ownership-offers/{offerId:D}/decline";
}
