using Yello.Application.Spaces;
using Yello.Application.Tasks.BePresentOnTask;
using Yello.Contracts;
using Yello.Contracts.Sync;

namespace Yello.Host.Sync;

internal sealed partial class SyncFrameDispatcher
{
    /// <summary>
    /// <c>present</c> reads the Task in the lease's Space and the caller's Membership, then tells the Space who has it open;
    /// <c>absent</c> takes the connection off it.
    /// </summary>
    /// <param name="scopes">Opens each frame's scope.</param>
    /// <param name="registry">Who has each Task open.</param>
    /// <param name="logger">The channel's log.</param>
    private sealed class Presence(IServiceScopeFactory scopes, SyncLeaseRegistry registry, ILogger logger)
    {
        /// <summary>
        /// Every Role reads a Task, so there is no capability to judge beyond the lease: the frame's unit of work ends the
        /// connection when the Membership no longer matches it. A Task missing or in another Space is refused
        /// <c>not-available</c> and changes nothing.
        /// </summary>
        internal async Task PresentAsync(SyncConnection connection, Guid taskId)
        {
            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                var services = scope.ServiceProvider;
                var unitOfWork = await Judge.BeginAsync(services, connection).ConfigureAwait(false);

                if (unitOfWork is null)
                {
                    return;
                }

                await using (unitOfWork.ConfigureAwait(false))
                {
                    var membershipId = await services.GetRequiredService<BePresentOnTaskHandler>()
                        .HandleAsync(unitOfWork.Context, taskId, CancellationToken.None)
                        .ConfigureAwait(false);

                    if (membershipId is not { } present)
                    {
                        // Not recorded: an id read under the lease's own Space crossed no boundary.
                        Judge.Refuse(connection, logger, SyncFrameTypes.Present, taskId, ProblemTypes.NotAvailable);
                        return;
                    }

                    // A tab that only sends frames makes no request, so its frames keep its Account counted for the bound.
                    await services.GetRequiredService<ISpacePresenceRegister>()
                        .RefreshAsync(unitOfWork.Context.AccountId, CancellationToken.None)
                        .ConfigureAwait(false);

                    await unitOfWork.CompleteAsync(CancellationToken.None).ConfigureAwait(false);

                    registry.Present(connection, taskId, present);
                }
            }
        }

        /// <summary>
        /// Takes the connection off the Task; it reaches no Space data.
        /// </summary>
        internal void Absent(SyncConnection connection, Guid taskId) => registry.Absent(connection, taskId);
    }
}
