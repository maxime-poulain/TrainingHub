using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class AttendSessionDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AttendanceSheet",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingOccurrenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Entries = table.Column<string>(type: "nvarchar(max)", nullable: false),
                EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AttendanceSheet", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AttendanceSheet_OnePerOccurrence",
            schema: "scheduling",
            table: "AttendanceSheet",
            column: "TrainingOccurrenceId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AttendanceSheet_TrainingSessionId",
            schema: "scheduling",
            table: "AttendanceSheet",
            column: "TrainingSessionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AttendanceSheet",
            schema: "scheduling");
    }
}
