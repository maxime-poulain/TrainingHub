using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222161442_StoreMakeUpClasses : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MakeUp",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MissedSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MissedOccurrenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                MissedStart = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ConfirmBy = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                Seat = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                BookedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                PlaceLostAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                ReopenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                EndedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                HostStartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                HostOccurrenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                HostSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MakeUp", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MakeUp_OneOpenPerAbsence",
            schema: "scheduling",
            table: "MakeUp",
            columns: new[] { "EnrollmentId", "MissedOccurrenceId" },
            unique: true,
            filter: "[Status] IN ('Requested', 'Proposed', 'Booked')");

        migrationBuilder.CreateIndex(
            name: "IX_MakeUp_TrainingId_Status",
            schema: "scheduling",
            table: "MakeUp",
            columns: new[] { "TrainingId", "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MakeUp",
            schema: "scheduling");
    }
}
