using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class KeepASessionForItsParticipants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "KeptForItsParticipants",
            schema: "scheduling",
            table: "TrainingSession",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSession_TrainerId",
            schema: "scheduling",
            table: "TrainingSession",
            column: "TrainerId");

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSession_TrainingId",
            schema: "scheduling",
            table: "TrainingSession",
            column: "TrainingId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingSession_TrainerId",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropIndex(
            name: "IX_TrainingSession_TrainingId",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropColumn(
            name: "KeptForItsParticipants",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
