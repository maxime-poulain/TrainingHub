using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class OneTrainerPerAccount : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Trainer_UserId",
            table: "Trainer",
            column: "UserId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Trainer_UserId",
            table: "Trainer");
    }
}
