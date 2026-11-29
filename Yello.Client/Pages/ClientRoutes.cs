using System.Buffers;
using System.Globalization;
using Yello.Contracts.Sync;

namespace Yello.Client.Pages;

/// <summary>
/// The client's own routes, stated once so the composition root, the components and the tests
/// cannot disagree about them.
/// </summary>
/// <remarks>
/// <para>
/// <b>What <c>/</c> is.</b> Story 1.3 routed registration there and called it provisional; story
/// 1.4 took it for sign-in; story 1.7 made it the <b>entry point</b>, which is what it was waiting
/// for. Signed out, it goes to sign-in. Signed in, it asks the Space switcher and lands on the first
/// Space listed, in the order served - or, for an Account holding no Membership, says so and creates
/// nothing (UX-DR35). Sign-in itself lives at <c>/sign-in</c> alone.
/// </para>
/// <para>
/// <b>Never a remembered last Space</b> (UX-DR32). Nothing records which Space was visited last:
/// the refusal page's route back is <see cref="Home"/>, and <see cref="Home"/> draws its Space from
/// the switcher's current answer. <c>SpaceSwitcherGateTests.No_client_code_remembers_a_last_Space</c>
/// holds it.
/// </para>
/// <para>
/// <b>Registration stays reachable, by a link on the sign-in surface.</b>
/// </para>
/// </remarks>
public static class ClientRoutes
{
    /// <summary>
    /// The first segment of every Space-scoped client route.
    /// </summary>
    private const string SpacesSegment = "spaces";

    private const string InvitationsPath = "/invitations/";

    /// <summary>
    /// What ends a route's path: its query, or its fragment. <c>SearchValues</c>, not an array, so nothing static in the
    /// client is a mutable collection (story 3.4, AC12).
    /// </summary>
    private static readonly SearchValues<char> PathEnds = SearchValues.Create("?#");

    /// <summary>
    /// The sign-in surface.
    /// </summary>
    public static string SignIn => "/sign-in";

    /// <summary>
    /// The entry point: where sign-in lands and where the refusal surface's one link goes. Resolves
    /// to a Space drawn from the switcher, never to a remembered one.
    /// </summary>
    public static string Home => "/";

    /// <summary>
    /// The refusal surface, at a route of its own.
    /// </summary>
    public static string NotAvailable => "/not-available";

    /// <summary>
    /// The registration surface.
    /// </summary>
    public static string Register => "/register";

    /// <summary>
    /// Account settings - AD-24's second Account-scoped surface, reached from the context bar. Story
    /// 1.8 gives it the API Token section.
    /// </summary>
    public static string AccountSettings => "/account";

    /// <summary>
    /// The create page (story 3.1, open question 3 (a)), reached from the switcher's foot and the no-Space state. Under
    /// <c>/spaces</c> but never a Space: <c>new</c> is not a Space id, so the <c>{SpaceId:guid}</c> routes never match it
    /// and <see cref="SpaceIn"/> reads it as outside every Space - arriving here purges the departed Space like any other
    /// Account-scoped route.
    /// </summary>
    public static string CreateSpace => "/spaces/new";

    /// <summary>
    /// The query-string key the sign-in surface reads its reason from.
    /// </summary>
    /// <remarks>
    /// A query parameter rather than client state, because the navigation that carries it destroys
    /// the component tree that would have held the state - and because it survives the reload a
    /// person may well perform next.
    /// </remarks>
    public static string ReasonQueryKey => "reason";

    /// <summary>
    /// The one reason value: the Session ended.
    /// </summary>
    /// <remarks>
    /// <b>It names the Session and nothing else.</b> UJ-6 tells a <i>live</i> participant that
    /// access ended, because that connection was already authorised for the Space; UJ-4's cold
    /// path must not, and UX-DR38 keeps the Space name out of the copy "in any case". A sign-out
    /// lands on <see cref="SignIn"/> with no reason at all: the person chose it, and nothing ended
    /// under them.
    /// </remarks>
    public static string SessionEndedReason => SyncCloseReasons.SessionEnded;

    /// <summary>
    /// The other reason value: the person deleted their own Account. Said politely, not as an alert -
    /// nothing ended under them.
    /// </summary>
    public static string AccountDeletedReason => "account-deleted";

    /// <summary>
    /// Where a client whose Session has ended is returned to, with the reason stated.
    /// </summary>
    public static string SignInAfterSessionEnd =>
        $"{SignIn}?{ReasonQueryKey}={SessionEndedReason}";

    /// <summary>
    /// Where a client lands once its Account is deleted.
    /// </summary>
    public static string SignInAfterAccountDeletion =>
        $"{SignIn}?{ReasonQueryKey}={AccountDeletedReason}";

    /// <summary>
    /// A Space's home, the first Space-scoped route.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string SpaceHome(Guid spaceId) => $"/spaces/{spaceId:D}";

    /// <summary>
    /// A Project's Board (story 2.2). Ids only, never a name (UX-DR33); the Space leads, so
    /// <see cref="SpaceIn"/> reads it and the purge hook covers the Board as it covers Space home.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="projectId">The Project.</param>
    /// <returns>The path.</returns>
    public static string Board(Guid spaceId, Guid projectId) => $"/spaces/{spaceId:D}/projects/{projectId:D}";

    /// <summary>
    /// A Project's List View (story 2.10, open question 6 (a)): the Board's address with <c>/list</c> after it. Ids only -
    /// no filter, sort or name ever reaches it (UX-DR33) - and the Space leads, so <see cref="SpaceIn"/> reads it and the
    /// purge hook covers it unchanged.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="projectId">The Project.</param>
    /// <returns>The path.</returns>
    public static string List(Guid spaceId, Guid projectId) => $"/spaces/{spaceId:D}/projects/{projectId:D}/list";

    /// <summary>
    /// A Project's settings: its Status delta editor. Ids only; the Space leads, so <see cref="SpaceIn"/> reads it
    /// and the purge hook covers it unchanged.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="projectId">The Project.</param>
    /// <returns>The path.</returns>
    public static string ProjectSettings(Guid spaceId, Guid projectId) => $"/spaces/{spaceId:D}/projects/{projectId:D}/settings";

    /// <summary>
    /// A Space's settings (story 2.4, open question 7): its Labels today. Ids only (UX-DR33); the Space leads, so the
    /// purge hook covers it as it covers Space home.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <returns>The path.</returns>
    public static string SpaceSettings(Guid spaceId) => $"/spaces/{spaceId:D}/settings";

    /// <summary>
    /// The Invitation view (story 4.3, AC2, AC13): the page the email's link opens, the opaque token and nothing else in the
    /// path - no Space name, no Space id (UX-DR18). The segment is the Host's <c>InvitationLinks.Path</c>, which this client
    /// cannot reference across the ring; <c>DesignFoundationGateTests.The_client_invitation_route_is_the_Hosts_link_path_and_is_reached_without_a_Session</c>
    /// holds the two equal.
    /// </summary>
    /// <param name="token">The token, exactly as the link carries it.</param>
    /// <returns>The path.</returns>
    public static string Invitation(string token) => InvitationsPath + token;

    /// <summary>
    /// The Space a client route is in, or <c>null</c> for a route outside every Space.
    /// </summary>
    /// <param name="relativePath">
    /// The path relative to the base address, as <c>NavigationManager.ToBaseRelativePath</c> gives
    /// it - with or without a query or fragment.
    /// </param>
    /// <returns>The Space id in the route's first two segments, if they are <c>spaces/{id}</c>.</returns>
    /// <remarks>
    /// Read as the router reads it: the segment case-insensitively, and the id in any format the
    /// <c>:guid</c> constraint accepts. A stricter reading would leave an address the router renders
    /// as a Space page looking like no Space at all to the purge hook.
    /// </remarks>
    public static Guid? SpaceIn(string? relativePath)
    {
        var path = PathOf(relativePath);
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        return segments is [var first, var id, ..]
            && string.Equals(first, SpacesSegment, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(id, CultureInfo.InvariantCulture, out var spaceId)
            ? spaceId
            : null;
    }

    /// <summary>
    /// Whether a client route is one a person reaches without a Session - sign-in, registration, or an Invitation's view
    /// (story 4.3, AC2: a link holder is never bounced to sign-in) - where the context bar is never drawn.
    /// </summary>
    /// <param name="relativePath">The path relative to the base address.</param>
    /// <returns><c>true</c> for sign-in, registration and an Invitation, with or without a query, in any case.</returns>
    public static bool IsReachedWithoutASession(string? relativePath)
    {
        var path = PathOf(relativePath);

        return string.Equals(path, SignIn.TrimStart('/'), StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, Register.TrimStart('/'), StringComparison.OrdinalIgnoreCase)
            || IsAnInvitation(path);
    }

    /// <summary>
    /// Whether a path (already trimmed of slashes, query and fragment) is an Invitation's view: the segment and one token.
    /// </summary>
    private static bool IsAnInvitation(string path) =>
        path.Split('/') is [var first, var token]
        && string.Equals(first, InvitationsPath.Trim('/'), StringComparison.OrdinalIgnoreCase)
        && token.Length > 0;

    /// <summary>
    /// Whether a client route is the entry point, <see cref="Home"/>.
    /// </summary>
    /// <param name="relativePath">The path relative to the base address.</param>
    /// <returns><c>true</c> for <c>/</c>, with or without a query or fragment.</returns>
    public static bool IsHome(string? relativePath) => PathOf(relativePath).Length == 0;

    /// <summary>
    /// A client route's path without its query, its fragment or its outer slashes.
    /// </summary>
    /// <param name="relativePath">The path relative to the base address.</param>
    /// <returns>The path, for example <c>spaces/{id}/settings</c>; empty for <c>/</c>.</returns>
    public static string PathOf(string? relativePath)
    {
        var path = relativePath ?? string.Empty;
        var end = path.AsSpan().IndexOfAny(PathEnds);

        return (end < 0 ? path : path[..end]).Trim('/');
    }
}
