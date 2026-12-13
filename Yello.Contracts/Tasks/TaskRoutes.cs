namespace Yello.Contracts.Tasks;

/// <summary>
/// The Task endpoints' paths, stated once for the client that calls them and the Host that serves them.
/// FR-19; story 2.2, open question 5 (a).
/// </summary>
/// <remarks>
/// <para>
/// <b><c>{spaceId}</c> first after the version</b> (AR-9), so the pipeline resolves every one of these
/// because of the route's shape. There is no bare <c>/tasks/{id}</c> outside a Space.
/// </para>
/// <para>
/// <b>A Task is created under its Project and addressed under its Space alone.</b> FR-41 moves a Task
/// between Projects, so its own URL - a creation's <c>Location</c>, and story 2.3's by-id route - must not
/// hold a Project that may stop being true.
/// </para>
/// </remarks>
public static class TaskRoutes
{
    /// <summary>
    /// <c>POST</c> a <see cref="CreateTaskRequest"/> here: <c>201</c> with the <see cref="TaskResponse"/> and
    /// its <c>Location</c>.
    /// </summary>
    public static string Create => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/projects/{projectId:guid}/tasks";

    /// <summary>
    /// The route parameter naming one Task.
    /// </summary>
    public static string TaskIdParameter => "taskId";

    /// <summary>
    /// One Task: <c>GET</c> it as a <see cref="TaskResponse"/>, or <c>PATCH</c> an <see cref="EditTaskRequest"/>
    /// here for <c>200</c> with the Task as stored (story 2.3), or <c>DELETE</c> it for <c>204</c>, no body (story 2.5).
    /// The path never holds the Project (FR-41).
    /// </summary>
    public static string Task => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}";

    /// <summary>
    /// The create path for one Project, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="projectId">The Project.</param>
    /// <returns>The path.</returns>
    public static string CreateIn(Guid spaceId, Guid projectId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/projects/{projectId:D}/tasks";

    /// <summary>
    /// One Task's own path, as a creation's <c>Location</c> states it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string TaskOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}";

    /// <summary>
    /// <c>POST</c> a <see cref="MoveTaskRequest"/> here: <c>200</c> with the <see cref="TaskResponse"/> as stored, its new
    /// Status and server-chosen position key (story 2.6). Session only (FR-35): a Token is answered as no credential.
    /// </summary>
    public static string Move => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/move";

    /// <summary>
    /// One Task's move path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string MoveOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/move";

    /// <summary>
    /// <c>POST</c> a <see cref="MoveTaskToProjectRequest"/> here to move the Task into another Project of its Space:
    /// <c>200</c> with the <see cref="TaskResponse"/> as stored, its new Project stated, at the end of its column there;
    /// <c>400 invalid-task-edit</c> for a body that is not such a move; <c>400 invalid-task-project</c> for a destination
    /// that is not another Project of the Space; <c>400 invalid-status-destination</c> for a Status the destination does not
    /// hold; <c>409 status-destination-required</c> when the destination lacks the Task's Status and none was named;
    /// <c>409 bound-reached</c> for a full destination; <c>403</c> for a Role that may not move Tasks; the boundary's
    /// <c>404</c> for a Task that is not there. Both surfaces: the caller writes no position.
    /// </summary>
    public static string ProjectMove => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/project";

    /// <summary>
    /// One Task's move-to-Project path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string ProjectMoveOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/project";

    /// <summary>
    /// <c>PUT</c> an <see cref="AssignTaskRequest"/> here: <c>200</c> with the <see cref="TaskResponse"/> as stored;
    /// <c>400 invalid-assignee</c> for a body that names no Membership or one that is not this Space's; <c>403</c> for a Role
    /// that may not assign. Its own route rather than a member of the edit, so it is governed by the matrix's "Assign a
    /// Task" row alone.
    /// </summary>
    public static string Assignee => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/assignee";

    /// <summary>
    /// One Task's assignment path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string AssigneeOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/assignee";

    /// <summary>
    /// <c>GET</c> one Task's description here: <c>200</c> with a <see cref="TaskDescriptionResponse"/>, the projection as
    /// text. Every Role reads it; both surfaces.
    /// </summary>
    public static string Description => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/description";

    /// <summary>
    /// One Task's description path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string DescriptionOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/description";

    /// <summary>
    /// <c>GET</c> the state an editor of one Task's description bootstraps from here: <c>200</c> with a
    /// <see cref="TaskDescriptionStateResponse"/>; <c>403</c> for a Role that may not edit the description; the boundary's
    /// <c>404</c> for a Task that is not there. Both surfaces.
    /// </summary>
    public static string DescriptionState => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/description/state";

    /// <summary>
    /// One Task's description state path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string DescriptionStateOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/description/state";

    /// <summary>
    /// <c>POST</c> a <see cref="TaskDescriptionChangesRequest"/> here: <c>200</c> with a
    /// <see cref="TaskDescriptionChangesResponse"/>, each change admitted or refused on its own, even when every one is
    /// refused; <c>400 invalid-description-changes</c> for a body that is not a batch; <c>400 description-batch-too-large</c>
    /// over the cap; <c>403</c> for a Role that may not edit the description; the boundary's <c>404</c> for a Task that is
    /// not there. Never text in either direction. Both surfaces.
    /// </summary>
    public static string DescriptionChanges => ApiVersions.V1.Prefix + "/spaces/{spaceId:guid}/tasks/{taskId:guid}/description/changes";

    /// <summary>
    /// One Task's description change path, as a client calls it.
    /// </summary>
    /// <param name="spaceId">The Space.</param>
    /// <param name="taskId">The Task.</param>
    /// <returns>The path.</returns>
    public static string DescriptionChangesOf(Guid spaceId, Guid taskId) => $"{ApiVersions.V1.Prefix}/spaces/{spaceId:D}/tasks/{taskId:D}/description/changes";
}
