using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261223230646_KeepWaitingPriority : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PriorityEndsAt",
            schema: "scheduling",
            table: "WaitingEntry",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "PrioritySpent",
            schema: "scheduling",
            table: "WaitingEntry",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RequestedAt",
            schema: "scheduling",
            table: "WaitingEntry",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PriorityServedAt",
            schema: "scheduling",
            table: "TrainingSession",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        // An entry was written when its member asked, so its creation is their request. The trainer invited
        // the others after the close, and also some who had asked, whose request nothing tells apart by now:
        // those keep no rank. The requests of the sessions already begun were deleted when they began (ADR 0213).
        migrationBuilder.Sql(
            """
            UPDATE [Entry]
            SET [RequestedAt] = TODATETIMEOFFSET([Entry].[CreatedOn], 0)
            FROM [scheduling].[WaitingEntry] AS [Entry]
            WHERE NOT EXISTS (
                SELECT 1 FROM [scheduling].[LateApproval] AS [Approval]
                WHERE [Approval].[OfferId] = [Entry].[Id]);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Before this migration no request outlived its session and no seat was held before the opening, so
        // both are given up. The places in the lists still running stay.
        migrationBuilder.Sql("DELETE FROM [scheduling].[WaitingEntry] WHERE [PriorityEndsAt] IS NOT NULL;");

        migrationBuilder.DropColumn(
            name: "PriorityEndsAt",
            schema: "scheduling",
            table: "WaitingEntry");

        migrationBuilder.DropColumn(
            name: "PrioritySpent",
            schema: "scheduling",
            table: "WaitingEntry");

        migrationBuilder.DropColumn(
            name: "RequestedAt",
            schema: "scheduling",
            table: "WaitingEntry");

        migrationBuilder.DropColumn(
            name: "PriorityServedAt",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
