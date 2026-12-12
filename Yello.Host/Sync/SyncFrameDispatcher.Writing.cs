using Yello.Application.Memberships;
using Yello.Application.Spaces;
using Yello.Application.Tasks.EditTaskDescription;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Domain.Memberships;
using Yello.Domain.Tasks;
using Yello.Host.Endpoints;

namespace Yello.Host.Sync;

internal sealed partial class SyncFrameDispatcher
{
    /// <summary>
    /// <c>changes</c> sends a batch into the description slice and, once it commits, answers and relays it.
    /// </summary>
    /// <param name="scopes">Opens each frame's scope.</param>
    /// <param name="registry">The editing leases and the other editors.</param>
    /// <param name="judge">The capability and unit-of-work judgements.</param>
    /// <param name="logger">The channel's log.</param>
    private sealed class Writing(IServiceScopeFactory scopes, SyncLeaseRegistry registry, Judge judge, ILogger logger)
    {
        /// <summary>
        /// The capability, the editing lease, the caps, then the batch through the description slice in the frame's own
        /// unit of work.
        /// </summary>
        internal async Task ChangesAsync(SyncConnection connection, ChangesFrame frame, int messageBytes)
        {
            var taskId = frame.TaskId;

            if (!await judge.PermittedAsync(connection, SyncFrameTypes.Changes, taskId).ConfigureAwait(false))
            {
                return;
            }

            if (!connection.IsEditing(taskId))
            {
                Judge.Refuse(connection, logger, SyncFrameTypes.Changes, taskId, ProblemTypes.SyncNotJoined);
                return;
            }

            if ((frame.Changes?.Count ?? 0) > TaskDescriptionBody.MostChanges || messageBytes > TaskDescriptionBody.MostBodyBytes)
            {
                Judge.Refuse(connection, logger, SyncFrameTypes.Changes, taskId, ProblemTypes.DescriptionBatchTooLarge);
                return;
            }

            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                var services = scope.ServiceProvider;

                services.GetRequiredService<ActingAuthority>().SetCapabilityHeldBy(RoleCapabilityMatrix.HoldersOf(Judge.Editing));

                var unitOfWork = await Judge.BeginAsync(services, connection).ConfigureAwait(false);

                if (unitOfWork is null)
                {
                    return;
                }

                await using (unitOfWork.ConfigureAwait(false))
                {
                    var append = await services.GetRequiredService<EditTaskDescriptionHandler>()
                        .HandleAsync(unitOfWork.Context, taskId, new DescriptionBatch(frame.Changes ?? [], frame.Version), CancellationToken.None)
                        .ConfigureAwait(false);

                    // An editor that only sends frames makes no request, so its frames keep its Account counted for the bound.
                    if (append.Outcome == DescriptionAppendOutcome.Applied)
                    {
                        await services.GetRequiredService<ISpacePresenceRegister>()
                            .RefreshAsync(unitOfWork.Context.AccountId, CancellationToken.None)
                            .ConfigureAwait(false);
                    }

                    await AnswerAsync(connection, unitOfWork, frame, append).ConfigureAwait(false);
                }
            }
        }

        private async Task AnswerAsync(SyncConnection connection, IActiveSpaceUnitOfWork unitOfWork, ChangesFrame frame, DescriptionAppend append)
        {
            var taskId = frame.TaskId;

            switch (append.Outcome)
            {
                case DescriptionAppendOutcome.Applied:
                    await unitOfWork.CompleteAsync(CancellationToken.None).ConfigureAwait(false);

                    connection.Send(new AnswerFrame(taskId, append.Refused, append.Version, append.Missing));
                    Relay(connection, frame, append);
                    break;

                case DescriptionAppendOutcome.InvalidVersion:
                    Judge.Refuse(connection, logger, SyncFrameTypes.Changes, taskId, ProblemTypes.InvalidDescriptionChanges);
                    break;

                case DescriptionAppendOutcome.AuthorityLost:
                    connection.End(SyncEnds.RoleChanged);
                    break;

                case DescriptionAppendOutcome.MembershipLost:
                    connection.End(SyncEnds.AccessEnded);
                    break;

                default:
                    // The connection held an editing lease on the Task, so it already knew the Task: saying it was deleted
                    // discloses nothing. Not recorded: an in-Space not-found crossed no boundary.
                    registry.Leave(connection, taskId);
                    connection.TellTaskEnded(taskId);
                    break;
            }
        }

        /// <summary>
        /// The changes the batch appended, to every other editor of the Task, after the commit. A change admitted as already
        /// held was relayed when it was appended, so a resend reaches nobody.
        /// </summary>
        private void Relay(SyncConnection sender, ChangesFrame frame, DescriptionAppend append)
        {
            if (append.Appended.Count == 0)
            {
                return;
            }

            var arrived = new ArrivedFrame(frame.TaskId, [.. append.Appended]);

            foreach (var editor in registry.OtherEditorsOf(sender, frame.TaskId))
            {
                editor.Relay(arrived);
            }
        }
    }
}
