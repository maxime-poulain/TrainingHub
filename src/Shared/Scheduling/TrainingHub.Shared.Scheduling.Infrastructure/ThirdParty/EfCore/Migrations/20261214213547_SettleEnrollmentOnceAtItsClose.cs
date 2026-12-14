using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class SettleEnrollmentOnceAtItsClose : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "EnrollmentSettled",
            schema: "scheduling",
            table: "TrainingSession",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSession_Status_EnrollmentSettled",
            schema: "scheduling",
            table: "TrainingSession",
            columns: new[] { "Status", "EnrollmentSettled" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingSession_Status_EnrollmentSettled",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropColumn(
            name: "EnrollmentSettled",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
