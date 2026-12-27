using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261227083109_RefundTimelyWithdrawals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "RefundLostByTransfer",
            schema: "scheduling",
            table: "Enrollment",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "WithdrawnWithRefund",
            schema: "scheduling",
            table: "Enrollment",
            type: "bit",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // What each withdrawal settled is lost with these columns, and nothing else in the database can tell it again.
        migrationBuilder.DropColumn(
            name: "RefundLostByTransfer",
            schema: "scheduling",
            table: "Enrollment");

        migrationBuilder.DropColumn(
            name: "WithdrawnWithRefund",
            schema: "scheduling",
            table: "Enrollment");
    }
}
