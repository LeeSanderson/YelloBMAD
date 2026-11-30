using Yello.Domain.Tasks;

namespace Yello.Application.Tasks.ViewTaskDescription;

/// <summary>
/// Reads one Task's description in the active Space as text: the projection, and nothing an editor bootstraps from.
/// </summary>
/// <remarks>
/// The text is the projection column, never computed from the log here, so this read and the List View read the same
/// representation. Every Role that reads gets it; the state, which carries every deleted character, is
/// <see cref="ViewTaskDescriptionState.ViewTaskDescriptionStateHandler"/>'s, behind the edit capability.
/// </remarks>
/// <param name="log">The description log.</param>
public sealed class ViewTaskDescriptionHandler(ITaskDescriptionLog log)
{
    /// <summary>
    /// Reads the description.
    /// </summary>
    /// <param name="taskId">The Task, from the route.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The text, or <c>null</c> when no Task in the active Space has that id.</returns>
    public Task<string?> HandleAsync(Guid taskId, CancellationToken cancellationToken) =>
        log.ReadTextAsync(taskId, cancellationToken);
}
