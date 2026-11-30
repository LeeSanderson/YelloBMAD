using Yello.Application.Spaces;
using Yello.Domain.Tasks;

namespace Yello.Application.Tasks.JoinTaskDescription;

/// <summary>
/// An editor joins one Task's description over the sync channel: it reads the state the editor bootstraps from, and binds
/// the editing identity the channel allocated to the joining Account, so no other Account can write under it.
/// </summary>
/// <remarks>
/// <b>No Role here</b>: the channel's dispatcher checked the collaborative-edit capability and the editors bound first.
/// </remarks>
/// <param name="log">The description log.</param>
public sealed class JoinTaskDescriptionHandler(ITaskDescriptionLog log)
{
    /// <summary>
    /// Reads the state and binds the identity.
    /// </summary>
    /// <param name="context">The active Space and the Account joining.</param>
    /// <param name="taskId">The Task.</param>
    /// <param name="origin">The editing identity the channel allocated.</param>
    /// <param name="cancellationToken">The frame's cancellation token.</param>
    /// <returns>The description, or <c>null</c> when no Task in the active Space has that id.</returns>
    public Task<DescriptionRead?> HandleAsync(ActiveSpaceContext context, Guid taskId, Guid origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return log.JoinAsync(context.SpaceId, taskId, origin, context.AccountId, cancellationToken);
    }
}
