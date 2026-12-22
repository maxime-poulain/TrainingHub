using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261221224840_IndexManagedRooms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RoomCode",
            schema: "scheduling",
            table: "TrainingSession",
            type: "nvarchar(40)",
            maxLength: 40,
            nullable: true,
            computedColumnSql: "CASE WHEN ISJSON([Delivery]) = 1 THEN CONVERT(nvarchar(40), JSON_VALUE([Delivery], '$.Location.RoomCode')) END");

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSession_RoomCode_Status",
            schema: "scheduling",
            table: "TrainingSession",
            columns: new[] { "RoomCode", "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingSession_RoomCode_Status",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropColumn(
            name: "RoomCode",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
