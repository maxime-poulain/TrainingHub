using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class SuggestAnIndicativePrice : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "IndicativePriceExcludingVat",
            table: "Training",
            type: "decimal(9,2)",
            precision: 9,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "IndicativeVatRate",
            table: "Training",
            type: "int",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IndicativePriceExcludingVat",
            table: "Training");

        migrationBuilder.DropColumn(
            name: "IndicativeVatRate",
            table: "Training");
    }
}
