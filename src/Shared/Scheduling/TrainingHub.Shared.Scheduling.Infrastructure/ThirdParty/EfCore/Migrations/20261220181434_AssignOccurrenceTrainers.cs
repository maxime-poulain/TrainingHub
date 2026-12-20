using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220181434_AssignOccurrenceTrainers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "NeedsReplacement",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PostponedAt",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "TrainerReplacement",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CandidateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                AnsweredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Selection = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ProposedEnd = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                ProposedStart = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainerReplacement", x => x.Id);
                table.ForeignKey(
                    name: "FK_TrainerReplacement_TrainingSession_TrainingSessionId",
                    column: x => x.TrainingSessionId,
                    principalSchema: "scheduling",
                    principalTable: "TrainingSession",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingOccurrence_ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence",
            column: "ReplacementTrainerId");

        migrationBuilder.CreateIndex(
            name: "IX_TrainerReplacement_CandidateId",
            schema: "scheduling",
            table: "TrainerReplacement",
            column: "CandidateId");

        migrationBuilder.CreateIndex(
            name: "IX_TrainerReplacement_Outcome_ExpiresAt",
            schema: "scheduling",
            table: "TrainerReplacement",
            columns: new[] { "Outcome", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_TrainerReplacement_TrainingSessionId",
            schema: "scheduling",
            table: "TrainerReplacement",
            column: "TrainingSessionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TrainerReplacement",
            schema: "scheduling");

        migrationBuilder.DropIndex(
            name: "IX_TrainingOccurrence_ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "NeedsReplacement",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "PostponedAt",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence");
    }
}
