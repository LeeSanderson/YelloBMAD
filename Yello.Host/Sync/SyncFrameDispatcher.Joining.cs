using Yello.Application.Tasks.JoinTaskDescription;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Domain;

namespace Yello.Host.Sync;

internal sealed partial class SyncFrameDispatcher
{
    /// <summary>
    /// <c>join</c> admits an editing lease under the bound and bootstraps the editor from the log; <c>leave</c> releases it.
    /// </summary>
    /// <param name="scopes">Opens each frame's scope.</param>
    /// <param name="registry">The editing leases.</param>
    /// <param name="judge">The capability and unit-of-work judgements.</param>
    /// <param name="logger">The channel's log.</param>
    private sealed class Joining(IServiceScopeFactory scopes, SyncLeaseRegistry registry, Judge judge, ILogger logger)
    {
        /// <summary>
        /// The capability, then the editors-per-Task bound, then the description read; answers <c>joined</c> with an
        /// identity the server allocates, and the state with no text.
        /// </summary>
        internal async Task JoinAsync(SyncConnection connection, Guid taskId)
        {
            if (!await judge.PermittedAsync(connection, SyncFrameTypes.Join, taskId).ConfigureAwait(false))
            {
                return;
            }

            if (!registry.TryJoin(connection, taskId, out var bound))
            {
                // The bound's own refusal, shaped as the REST one is; no AccessRefusal, because nothing was refused access.
                SpaceLog.BoundReachedFor(logger, connection.Lease.SpaceId, bound!);
                connection.Send(new EditRefusedFrame(taskId, ProblemTypes.BoundReached, StableCode.Of(bound!.Bound), bound.Limit));

                return;
            }

            var joined = false;

            // Admitted to the count before the read, so a read that fails must give the place back, or the dead connection
            // keeps it for the life of the process.
            try
            {
                joined = await BootstrapAsync(connection, taskId).ConfigureAwait(false);
            }
            finally
            {
                if (!joined)
                {
                    Leave(connection, taskId);
                }
            }
        }

        /// <summary>
        /// Releases the editing lease on the Task.
        /// </summary>
        internal void Leave(SyncConnection connection, Guid taskId)
        {
            registry.Leave(connection, taskId);
            connection.StopsEditing(taskId);
        }

        private async Task<bool> BootstrapAsync(SyncConnection connection, Guid taskId)
        {
            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                var unitOfWork = await Judge.BeginAsync(scope.ServiceProvider, connection).ConfigureAwait(false);

                if (unitOfWork is null)
                {
                    return false;
                }

                await using (unitOfWork.ConfigureAwait(false))
                {
                    var replicaId = scope.ServiceProvider.GetRequiredService<IIdentifierGenerator>().Next();
                    var read = await scope.ServiceProvider.GetRequiredService<JoinTaskDescriptionHandler>()
                        .HandleAsync(unitOfWork.Context, taskId, replicaId, CancellationToken.None)
                        .ConfigureAwait(false);

                    if (read is null)
                    {
                        Judge.Refuse(connection, logger, SyncFrameTypes.Join, taskId, ProblemTypes.NotAvailable);

                        return false;
                    }

                    // The identity is bound before the editor can write under it.
                    await unitOfWork.CompleteAsync(CancellationToken.None).ConfigureAwait(false);

                    connection.Edits(taskId, replicaId);
                    connection.Send(new JoinedFrame(taskId, replicaId, read.State, read.Version));

                    return true;
                }
            }
        }
    }
}
