using Yello.Application.Spaces;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Domain.AccessRefusals;
using Yello.Domain.Memberships;

namespace Yello.Host.Sync;

internal sealed partial class SyncFrameDispatcher
{
    /// <summary>
    /// The pipeline's judgements, per frame: the capability against the lease's Role with the refusal recorded, and the
    /// frame's unit of work, which ends the connection when the Membership no longer matches the lease.
    /// </summary>
    /// <param name="scopes">Opens the scope a refusal is recorded in.</param>
    /// <param name="logger">The channel's log.</param>
    private sealed class Judge(IServiceScopeFactory scopes, ILogger logger)
    {
        internal const Capability Editing = Capability.EditTaskDescriptionCollaboratively;

        /// <summary>
        /// Sends a <c>refused</c> frame; the connection stays.
        /// </summary>
        internal static void Refuse(SyncConnection connection, ILogger logger, string frameType, Guid? taskId, string problem)
        {
            SyncLog.FrameRefused(logger, connection.Lease.SpaceId, frameType, problem);
            connection.Send(new RefusedFrame(taskId, problem));
        }

        /// <summary>
        /// The frame's unit of work, or <c>null</c> - with the connection ended - when the lease no longer matches the
        /// Membership: gone is <c>access-ended</c>, another Role is <c>role-changed</c>.
        /// </summary>
        internal static async Task<IActiveSpaceUnitOfWork?> BeginAsync(IServiceProvider services, SyncConnection connection)
        {
            var lease = connection.Lease;
            var unitOfWork = await services.GetRequiredService<IActiveSpaceResolver>()
                .BeginAsync(lease.AccountId, lease.SpaceId, CancellationToken.None)
                .ConfigureAwait(false);

            if (unitOfWork is null)
            {
                connection.End(SyncEnds.AccessEnded);
                return null;
            }

            if (unitOfWork.Context.Role != lease.Role)
            {
                await unitOfWork.DisposeAsync().ConfigureAwait(false);
                connection.End(SyncEnds.RoleChanged);
                return null;
            }

            return unitOfWork;
        }

        /// <summary>
        /// Whether the lease's Role may edit collaboratively; a denial is recorded <c>InsufficientRole</c> and answered,
        /// and the connection stays, because a Viewer may hold a lease.
        /// </summary>
        internal async Task<bool> PermittedAsync(SyncConnection connection, string frameType, Guid taskId)
        {
            var lease = connection.Lease;

            if (RoleCapabilityMatrix.Decide(lease.Role, Editing) != CapabilityDecision.Denied)
            {
                return true;
            }

            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                await scope.ServiceProvider.GetRequiredService<IAccessRefusalRecorder>()
                    .RecordAsync(lease.AccountId, lease.SpaceId, Editing, AccessRefusalKind.InsufficientRole, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            Refuse(connection, logger, frameType, taskId, ProblemTypes.InsufficientRole);

            return false;
        }
    }
}
