using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class PriceASession : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "PriceExcludingVat",
            schema: "scheduling",
            table: "TrainingSession",
            type: "decimal(9,2)",
            precision: 9,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "VatRate",
            schema: "scheduling",
            table: "TrainingSession",
            type: "int",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PriceExcludingVat",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropColumn(
            name: "VatRate",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
