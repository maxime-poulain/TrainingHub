using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222063233_LinkEnrollmentTransfers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "IncomingTransferId",
            schema: "scheduling",
            table: "Enrollment",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "OutgoingTransferId",
            schema: "scheduling",
            table: "Enrollment",
            type: "uniqueidentifier",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IncomingTransferId",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "OutgoingTransferId",
            schema: "scheduling",
            table: "Enrollment");
    }
}
