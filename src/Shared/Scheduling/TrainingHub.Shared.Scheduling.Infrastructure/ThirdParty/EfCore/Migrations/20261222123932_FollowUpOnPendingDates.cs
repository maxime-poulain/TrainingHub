using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222123932_FollowUpOnPendingDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PendingDateFollowUp",
            schema: "scheduling",
            columns: table => new
            {
                TrainingOccurrenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PostponedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Escalated = table.Column<bool>(type: "bit", nullable: false),
                RecordedOn = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PendingDateFollowUp", x => new { x.TrainingOccurrenceId, x.PostponedAt, x.Escalated });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PendingDateFollowUp",
            schema: "scheduling");
    }
}
