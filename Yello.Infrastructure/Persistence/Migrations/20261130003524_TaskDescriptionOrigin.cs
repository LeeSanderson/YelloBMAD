using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Yello.Infrastructure.Persistence.Migrations;

/// <summary>
/// Which Account each editing identity of a Task's description belongs to: the <c>TaskDescriptionOrigin</c> table under the
/// Space policy with three predicates.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scaffolded by <c>dotnet ef</c>, then brought up to the coding standard by hand</b>, as every migration here is - see
/// <see cref="InitialSchema"/> for why the scaffolded form cannot stand. <b>Literal names rather than
/// <c>SchemaNames</c></b>, for the reason <see cref="InitialSchema"/> records.
/// </para>
/// <para>
/// <b>Cascades from its Task through <c>(SpaceId, TaskId)</c> with no key to <c>Space</c></b> (1785), as the description log
/// does, and from its Account: a binding records nothing that must outlive either.
/// </para>
/// <para>
/// <b>Expand only.</b> A new table the previous revision never reads or writes.
/// </para>
/// </remarks>
public partial class TaskDescriptionOrigin : Migration
{
    private static readonly string[] SpaceAndId = ["SpaceId", "Id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TaskDescriptionOrigin",
            columns: table => new
            {
                SpaceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Origin = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskDescriptionOrigin", x => new { x.SpaceId, x.TaskId, x.Origin });
                table.ForeignKey(
                    name: "FK_TaskDescriptionOrigin_Account_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Account",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TaskDescriptionOrigin_Task_SpaceId_TaskId",
                    columns: x => new { x.SpaceId, x.TaskId },
                    principalTable: "Task",
                    principalColumns: SpaceAndId,
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TaskDescriptionOrigin_AccountId",
            table: "TaskDescriptionOrigin",
            column: "AccountId");

        migrationBuilder.Sql("""
            ALTER SECURITY POLICY dbo.SpaceIsolationPolicy
                ADD FILTER PREDICATE dbo.fn_SpaceIsolationPredicate(SpaceId) ON dbo.[TaskDescriptionOrigin],
                ADD BLOCK PREDICATE dbo.fn_SpaceIsolationPredicate(SpaceId) ON dbo.[TaskDescriptionOrigin] AFTER INSERT,
                ADD BLOCK PREDICATE dbo.fn_SpaceIsolationPredicate(SpaceId) ON dbo.[TaskDescriptionOrigin] AFTER UPDATE;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The predicates first: they are bound to the table's column, so the table cannot go while the policy names it.
        migrationBuilder.Sql("""
            ALTER SECURITY POLICY dbo.SpaceIsolationPolicy
                DROP FILTER PREDICATE ON dbo.[TaskDescriptionOrigin],
                DROP BLOCK PREDICATE ON dbo.[TaskDescriptionOrigin] AFTER INSERT,
                DROP BLOCK PREDICATE ON dbo.[TaskDescriptionOrigin] AFTER UPDATE;
            """);

        migrationBuilder.DropTable(name: "TaskDescriptionOrigin");
    }
}
