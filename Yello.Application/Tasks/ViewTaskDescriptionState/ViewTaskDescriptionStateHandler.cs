using Yello.Domain.Tasks;

namespace Yello.Application.Tasks.ViewTaskDescriptionState;

/// <summary>
/// Reads the encoded state and version an editor of one Task's description bootstraps its replica from, in the active
/// Space.
/// </summary>
/// <remarks>
/// <b>No Role here</b>: the pipeline required the collaborative-edit capability before this ran. The state carries every
/// deleted character, which a Role that only reads is never served.
/// </remarks>
/// <param name="log">The description log.</param>
public sealed class ViewTaskDescriptionStateHandler(ITaskDescriptionLog log)
{
    /// <summary>
    /// Reads the state.
    /// </summary>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The description, or <c>null</c> when no Task in the active Space has that id.</returns>
    public Task<DescriptionRead?> HandleAsync(Guid taskId, CancellationToken cancellationToken) =>
        log.ReadAsync(taskId, cancellationToken);
}
