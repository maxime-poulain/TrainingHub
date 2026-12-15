using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class EnrollMembersInSessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Enrollment",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Participant = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Seat = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                EnrolledAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                WithdrawnAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                AgreedPriceExcludingVat = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                AgreedVatRate = table.Column<int>(type: "int", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Enrollment", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Enrollment_OneActivePerParticipant",
            schema: "scheduling",
            table: "Enrollment",
            columns: new[] { "TrainingSessionId", "Participant" },
            unique: true,
            filter: "[Status] = 'Confirmed'");

        migrationBuilder.CreateIndex(
            name: "IX_Enrollment_Participant",
            schema: "scheduling",
            table: "Enrollment",
            column: "Participant");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Enrollment",
            schema: "scheduling");
    }
}
