namespace Yello.Application.Memberships;

/// <summary>
/// Ends every open sync connection of one Account, in-process. The Host's sync channel implements it; Application and
/// Infrastructure call it without reaching the Host.
/// </summary>
/// <remarks>
/// <b>Called after the write that ends the Account's Sessions has committed</b> (sign-out, an Account's erase): a Membership
/// change closes one Space's connections, but a Session that ended must close all of them, with a reason that tells the
/// client not to reconnect. Neither member may block on a socket or throw into the caller.
/// </remarks>
public interface ISyncSessions
{
    /// <summary>
    /// Closes every connection the Account holds, in every Space.
    /// </summary>
    /// <param name="accountId">The Account whose Sessions ended.</param>
    void EndAccount(Guid accountId);

    /// <summary>
    /// Holds every connection the Account holds while a deletion that may yet be refused runs: nothing is admitted on them,
    /// and a Membership change meanwhile does not close them. Disposing it lets them stand again, or closes those whose
    /// access the changes ended; <see cref="EndAccount"/> before disposal closes them all.
    /// </summary>
    /// <param name="accountId">The Account being deleted.</param>
    /// <returns>The hold, released on disposal.</returns>
    IDisposable SuspendAccount(Guid accountId);
}
