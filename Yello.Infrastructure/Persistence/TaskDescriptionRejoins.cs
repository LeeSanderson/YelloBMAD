using Yello.Domain.Tasks;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// Reads a Task's description for an editor coming back under an identity it holds, inside the request's Space-scoped unit
/// of work, binding nothing.
/// </summary>
/// <param name="dbContext">The request's unit of work, already narrowed to the active Space.</param>
/// <param name="log">The description log, which rebuilds the state.</param>
internal sealed class TaskDescriptionRejoins(YelloDbContext dbContext, ITaskDescriptionLog log) : ITaskDescriptionRejoins
{
    /// <inheritdoc />
    public Task<DescriptionRejoin> RejoinAsync(Guid taskId, Guid origin, Guid accountId, CancellationToken cancellationToken) =>
        DescriptionAdmission.RejoinAsync(dbContext, log.ReadAsync(taskId, cancellationToken), taskId, origin, accountId, cancellationToken);
}
