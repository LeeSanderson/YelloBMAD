using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Yello.Domain.Accounts;
using Yello.Domain.Tasks;

namespace Yello.Infrastructure.Persistence.Configurations;

/// <summary>
/// The TaskDescriptionOrigin table: which Account each editing identity of a Task's description belongs to. Space-scoped:
/// covered by the row-level security policy - FILTER, and BLOCK after insert and after update - and by a query filter on the
/// request's Space.
/// </summary>
/// <remarks>
/// Cascades from its Task through <c>(SpaceId, TaskId)</c> with no key to <c>Space</c>, as the description log does, and
/// from its Account: a binding is no record of anything, so it does not outlive either.
/// </remarks>
/// <param name="context">The context whose request-scoped Space the query filter closes over.</param>
internal sealed class TaskDescriptionOriginConfiguration(YelloDbContext context) : IEntityTypeConfiguration<TaskDescriptionOrigin>
{
    public void Configure(EntityTypeBuilder<TaskDescriptionOrigin> builder)
    {
        builder.ToTable(SchemaNames.TaskDescriptionOriginTable);

        builder.HasKey(origin => new { origin.SpaceId, origin.TaskId, origin.Origin });

        builder.Property(origin => origin.SpaceId)
            .HasColumnName(SchemaNames.SpaceIdColumn)
            .IsRequired();

        // The second isolation layer, from application state. See MembershipConfiguration.
        builder.HasQueryFilter(origin => origin.SpaceId == context.ScopedSpaceId);

        builder.Property(origin => origin.AccountId).IsRequired();

        builder.HasOne<TaskItem>()
            .WithMany()
            .HasForeignKey(origin => new { origin.SpaceId, origin.TaskId })
            .HasPrincipalKey(task => new { task.SpaceId, task.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(origin => origin.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
