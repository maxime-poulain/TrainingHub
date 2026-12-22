using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222075104_StoreAttendanceReviews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Reviews",
            schema: "scheduling",
            table: "AttendanceSheet",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Rolling back permanently removes requests and decisions. Mark corrections remain.
        migrationBuilder.DropColumn(
            name: "Reviews",
            schema: "scheduling",
            table: "AttendanceSheet");
    }
}
