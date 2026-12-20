using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220203445_RecordExclusionDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExclusionDocument",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingOccurrence_ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence",
            column: "ReplacementTrainerId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingOccurrence_ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "ReplacementTrainerId",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "ExclusionDocument",
            schema: "scheduling",
            table: "Enrollment");
    }
}
