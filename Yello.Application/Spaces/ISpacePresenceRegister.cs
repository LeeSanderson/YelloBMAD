namespace Yello.Application.Spaces;

/// <summary>
/// Admits an Account to a Space's live presence, under NFR-8's concurrent-active-Sessions bound.
/// AD-25 / AR-30.
/// </summary>
/// <remarks>
/// <para>
/// <b>Called by the request pipeline, inside the resolved unit of work</b>, after the Membership is
/// confirmed and under the Space's session context. The count and the write share that transaction,
/// so a refusal is raised "inside the same transaction as the creation it refuses" (AC7) and leaves
/// nothing written. The pipeline is the only caller that admits; the sync channel's dispatcher, the
/// pipeline for a frame, only refreshes.
/// </para>
/// <para>
/// <b>The limit is passed in, not known here.</b> The pipeline reads it from
/// <c>BoundRegistry</c>, the one place NFR-8's values are declared.
/// </para>
/// </remarks>
public interface ISpacePresenceRegister
{
    /// <summary>
    /// Records the Account as present in the Space, unless doing so would exceed the limit.
    /// </summary>
    /// <param name="accountId">The acting Account.</param>
    /// <param name="spaceId">The resolved Space.</param>
    /// <param name="limit">The most Accounts that may be present at once.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>
    /// <c>true</c> when the Account is present - already, or newly admitted; <c>false</c> when the
    /// Space is at the limit and the Account was not already counted in it.
    /// </returns>
    Task<bool> TryEnterAsync(Guid accountId, Guid spaceId, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps an Account that is already present counted, as its requests would: renews its row once less than half the
    /// window remains. It never counts, never refuses and never writes a row that is missing or expired, because only the
    /// bound admits an Account.
    /// </summary>
    /// <remarks>
    /// For the sync channel's dispatcher, inside the units of work its frames already open: a tab that only sends frames
    /// makes no request, and would otherwise drop out of the count while it is still in use.
    /// </remarks>
    /// <param name="accountId">The acting Account.</param>
    /// <param name="cancellationToken">The frame's cancellation token.</param>
    /// <returns>A task.</returns>
    Task RefreshAsync(Guid accountId, CancellationToken cancellationToken);
}
