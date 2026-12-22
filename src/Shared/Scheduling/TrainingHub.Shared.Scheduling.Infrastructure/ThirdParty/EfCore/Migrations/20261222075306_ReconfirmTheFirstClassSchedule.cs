using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222075306_ReconfirmTheFirstClassSchedule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "FirstScheduleId",
            schema: "scheduling",
            table: "TrainingSession",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.AddColumn<Guid>(
            name: "InvitedScheduleId",
            schema: "scheduling",
            table: "Enrollment",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReconfirmedScheduleId",
            schema: "scheduling",
            table: "Enrollment",
            type: "uniqueidentifier",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // A downgrade discards the invitations and replies for every revision.
        migrationBuilder.DropColumn(
            name: "FirstScheduleId",
            schema: "scheduling",
            table: "TrainingSession");

        migrationBuilder.DropColumn(
            name: "InvitedScheduleId",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "ReconfirmedScheduleId",
            schema: "scheduling",
            table: "Enrollment");
    }
}
