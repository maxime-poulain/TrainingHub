using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <summary>
/// Declares the case-insensitive collation a training's title is compared under, which the column
/// inherited from the server until now (ADR 0154).
/// </summary>
/// <remarks>
/// SQL Server refuses to change the collation of a column an index covers, so the unique index on a
/// trainer's titles is dropped first and built again after, in both directions.
/// </remarks>
public partial class DeclareTheTitlesCollation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Training_TrainerId_Title",
            table: "Training");

        migrationBuilder.AlterColumn<string>(
            name: "Title",
            table: "Training",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            collation: "SQL_Latin1_General_CP1_CI_AS",
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100);

        migrationBuilder.CreateIndex(
            name: "IX_Training_TrainerId_Title",
            table: "Training",
            columns: new[] { "TrainerId", "Title" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Training_TrainerId_Title",
            table: "Training");

        migrationBuilder.AlterColumn<string>(
            name: "Title",
            table: "Training",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100,
            oldCollation: "SQL_Latin1_General_CP1_CI_AS");

        migrationBuilder.CreateIndex(
            name: "IX_Training_TrainerId_Title",
            table: "Training",
            columns: new[] { "TrainerId", "Title" },
            unique: true);
    }
}
