using Microsoft.Extensions.DependencyInjection;
using Yello.Application.Tasks;
using Yello.Domain.Tasks;
using Yello.Infrastructure.Persistence;
using Yello.Infrastructure.Tasks;

namespace Yello.Infrastructure;

/// <summary>
/// Registers the merge adapter behind a Task's description, and the publisher that ends a deleted Task's editing sessions.
/// </summary>
internal static class TaskDescriptionServices
{
    /// <summary>
    /// Adds the description store, on the request's unit of work like every Space-scoped store. It consumes the merge port
    /// the Host registers and registers none of its own. Also adds the Task deletion publisher, which the unit of work tells
    /// after it commits.
    /// </summary>
    /// <param name="services">The container.</param>
    /// <returns>The same collection, for chaining.</returns>
    internal static IServiceCollection AddTaskDescriptionLog(this IServiceCollection services) =>
        services
            .AddScoped<ITaskDescriptionLog, TaskDescriptionStore>()
            .AddScoped<TaskDeletionPublisher>()
            .AddScoped<ITaskDeletions>(provider => provider.GetRequiredService<TaskDeletionPublisher>());
}
