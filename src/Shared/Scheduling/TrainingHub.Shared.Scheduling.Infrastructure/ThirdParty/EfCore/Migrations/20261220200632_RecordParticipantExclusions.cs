using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220200632_RecordParticipantExclusions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CorrectedExclusions",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ExcludedAt",
            schema: "scheduling",
            table: "Enrollment",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ExcludedBy",
            schema: "scheduling",
            table: "Enrollment",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExclusionExplanation",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExclusionMotive",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Reprimands",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CorrectedExclusions",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "ExcludedAt",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "ExcludedBy",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "ExclusionExplanation",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "ExclusionMotive",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "Reprimands",
            schema: "scheduling",
            table: "Enrollment");
    }
}
