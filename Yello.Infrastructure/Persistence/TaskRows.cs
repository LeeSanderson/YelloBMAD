using Yello.Domain.Tasks;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// The Task columns a page of Tasks reads.
/// </summary>
/// <remarks>
/// <b>Every column but the description</b>: a Board or List page answers no description, and the projection is an
/// unbounded <c>nvarchar(max)</c> per Task, so reading whole rows would fetch every page's descriptions for nothing. The
/// Tasks it answers carry an empty <see cref="TaskItem.Description"/>, so it is for pages only, never for a Task a caller
/// reads or writes.
/// </remarks>
internal static class TaskRows
{
    /// <summary>
    /// The query's Tasks without their description.
    /// </summary>
    /// <param name="tasks">A query over Tasks, already filtered, ordered and limited.</param>
    /// <returns>The same rows, every column but <c>Description</c> read.</returns>
    internal static IQueryable<TaskItem> WithoutDescription(this IQueryable<TaskItem> tasks) =>
        tasks.Select(task => new TaskItem
        {
            Id = task.Id,
            SpaceId = task.SpaceId,
            ProjectId = task.ProjectId,
            StatusId = task.StatusId,
            Title = task.Title,
            DueDate = task.DueDate,
            PositionKey = task.PositionKey,
            CreatedAt = task.CreatedAt,
            FirstLabelName = task.FirstLabelName,
            AssigneeMembershipId = task.AssigneeMembershipId,
        });
}
