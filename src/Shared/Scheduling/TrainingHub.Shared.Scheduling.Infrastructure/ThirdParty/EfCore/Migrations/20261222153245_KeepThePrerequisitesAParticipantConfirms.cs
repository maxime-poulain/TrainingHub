using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222153245_KeepThePrerequisitesAParticipantConfirms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ConfirmedPrerequisites",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PrerequisitesConfirmedAt",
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
            name: "ConfirmedPrerequisites",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "PrerequisitesConfirmedAt",
            schema: "scheduling",
            table: "Enrollment");
    }
}
