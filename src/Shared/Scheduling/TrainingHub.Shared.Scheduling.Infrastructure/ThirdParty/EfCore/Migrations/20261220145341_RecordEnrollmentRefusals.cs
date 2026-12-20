using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220145341_RecordEnrollmentRefusals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RefusalExplanation",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RefusalMotive",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RefusedAt",
            schema: "scheduling",
            table: "Enrollment",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RefusalExplanation",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "RefusalMotive",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "RefusedAt",
            schema: "scheduling",
            table: "Enrollment");
    }
}
