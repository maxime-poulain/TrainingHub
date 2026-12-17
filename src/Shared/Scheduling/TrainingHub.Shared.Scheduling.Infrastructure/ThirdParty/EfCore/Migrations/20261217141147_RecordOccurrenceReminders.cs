using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class RecordOccurrenceReminders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OccurrenceReminder",
            schema: "scheduling",
            columns: table => new
            {
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingOccurrenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Waived = table.Column<bool>(type: "bit", nullable: false),
                RecordedOn = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OccurrenceReminder", x => new { x.EnrollmentId, x.TrainingOccurrenceId, x.StartsAt });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OccurrenceReminder",
            schema: "scheduling");
    }
}
