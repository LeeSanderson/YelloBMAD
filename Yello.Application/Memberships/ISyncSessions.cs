namespace Yello.Application.Memberships;

/// <summary>
/// Ends every open sync connection of one Account, in-process. The Host's sync channel implements it; Application and
/// Infrastructure call it without reaching the Host.
/// </summary>
/// <remarks>
/// <b>Called after the write that ends the Account's Sessions has committed</b> (sign-out), or once an Account deletion is
/// under way: a Membership change closes one Space's connections, but a Session that ended must close all of them, with a
/// reason that tells the client not to reconnect. It must not block on a socket or throw into the caller.
/// </remarks>
public interface ISyncSessions
{
    /// <summary>
    /// Closes every connection the Account holds, in every Space.
    /// </summary>
    /// <param name="accountId">The Account whose Sessions ended.</param>
    void EndAccount(Guid accountId);
}
