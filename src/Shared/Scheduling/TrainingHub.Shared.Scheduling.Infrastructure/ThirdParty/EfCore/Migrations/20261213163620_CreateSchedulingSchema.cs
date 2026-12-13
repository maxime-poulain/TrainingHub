using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class CreateSchedulingSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "scheduling");

        migrationBuilder.CreateTable(
            name: "TrainerCalendar",
            schema: "scheduling",
            columns: table => new
            {
                TrainerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Commitments = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainerCalendar", x => x.TrainerId);
            });

        migrationBuilder.CreateTable(
            name: "TrainingSession",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Delivery = table.Column<string>(type: "nvarchar(max)", nullable: true),
                MinimumParticipants = table.Column<int>(type: "int", nullable: true),
                EnrollmentHasBegun = table.Column<bool>(type: "bit", nullable: false),
                EnrollmentClosesAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                EnrollmentOpensAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                OnsiteSeatsTaken = table.Column<int>(type: "int", nullable: false),
                RemoteSeatsTaken = table.Column<int>(type: "int", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingSession", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TrainingOccurrence",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Reschedules = table.Column<string>(type: "nvarchar(max)", nullable: false),
                EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingOccurrence", x => x.Id);
                table.ForeignKey(
                    name: "FK_TrainingOccurrence_TrainingSession_TrainingSessionId",
                    column: x => x.TrainingSessionId,
                    principalSchema: "scheduling",
                    principalTable: "TrainingSession",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingOccurrence_TrainingSessionId",
            schema: "scheduling",
            table: "TrainingOccurrence",
            column: "TrainingSessionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TrainerCalendar",
            schema: "scheduling");

        migrationBuilder.DropTable(
            name: "TrainingOccurrence",
            schema: "scheduling");

        migrationBuilder.DropTable(
            name: "TrainingSession",
            schema: "scheduling");
    }
}
