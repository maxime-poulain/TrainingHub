using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261221160022_KeepTheTitleAnEnrollmentAgreedTo : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AgreedTitle",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AgreedTitle",
            schema: "scheduling",
            table: "Enrollment");
    }
}
