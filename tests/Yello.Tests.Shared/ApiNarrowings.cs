using Yello.Contracts.ApiTokens;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;

namespace Yello.Tests.Shared;

/// <summary>
/// Every Space-scoped route a Token cannot reach, each with why: the one declaration the parity sweep, the isolation gap
/// report and the Session-only gate all read.
/// </summary>
/// <remarks>
/// <para>
/// <b>A closed list.</b> A Space-scoped endpoint marked Session-only in the Host and absent here fails the narrowing gate,
/// so a new Session-only Space route cannot appear without a reason beside it. On a listed route the Token's answer is the
/// no-credential <c>401</c>, byte for byte; on any other Space-scoped route the two surfaces must agree.
/// </para>
/// <para>
/// <b>The Account routes are not here.</b> The switcher, Space creation, the Token list and revoke, Account deletion and
/// Invitation acceptance carry no Space: they are outside the Space API altogether, and the Account-scoped gates hold them.
/// </para>
/// </remarks>
public static class ApiNarrowings
{
    /// <summary>
    /// The narrowings, by method and contract route pattern.
    /// </summary>
    public static IReadOnlyList<ApiNarrowing> All { get; } =
    [
        new(
            "POST",
            TaskRoutes.Move,
            TouchesProjectsOrTasks: true,
            "Board ordering is the browser's: the position key is readable over the API and never writable"),
        new(
            "POST",
            ApiTokenRoutes.Issue,
            TouchesProjectsOrTasks: false,
            "a Token never mints a Token: a credential bound at issue cannot widen itself"),
        new(
            "GET",
            SyncRoutes.Sync,
            TouchesProjectsOrTasks: false,
            "the live channel belongs to a browser Session; a script appends to a description through the change route, which a Token reaches"),
        new(
            "CONNECT",
            SyncRoutes.Sync,
            TouchesProjectsOrTasks: false,
            "the HTTP/2 shape of the live channel's upgrade, the same endpoint as its GET"),
    ];

    /// <summary>
    /// Whether <paramref name="method"/> on <paramref name="pattern"/> is a narrowing.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="pattern">The contract route pattern.</param>
    /// <returns><c>true</c> when a Token cannot reach it by design.</returns>
    public static bool Names(string method, string pattern) =>
        All.Any(narrowing =>
            string.Equals(narrowing.Method, method, StringComparison.Ordinal)
            && string.Equals(narrowing.Pattern, pattern, StringComparison.Ordinal));
}

/// <summary>
/// One Space-scoped route a Token cannot reach.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Pattern">The contract route pattern.</param>
/// <param name="TouchesProjectsOrTasks">Whether the route acts on a Project or a Task, the subject of the API's promise.</param>
/// <param name="Reason">Why a Token cannot reach it.</param>
public sealed record ApiNarrowing(string Method, string Pattern, bool TouchesProjectsOrTasks, string Reason);
