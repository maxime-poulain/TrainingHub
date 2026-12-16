using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class StageSchedulingFactsInItsOwnOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OutboxMessage",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OccurredOnUtc = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                TraceParent = table.Column<string>(type: "nvarchar(55)", maxLength: 55, nullable: true),
                ProcessedOnUtc = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false),
                Error = table.Column<string>(type: "nvarchar(max)", nullable: true),
                NextAttemptOnUtc = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                ClaimedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ClaimedUntil = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RequeuedOnUtc = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OutboxMessage", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "OutboxMessageConsumer",
            schema: "scheduling",
            columns: table => new
            {
                MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConsumerName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                DeliveredOnUtc = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OutboxMessageConsumer", x => new { x.MessageId, x.ConsumerName });
                table.ForeignKey(
                    name: "FK_OutboxMessageConsumer_OutboxMessage_MessageId",
                    column: x => x.MessageId,
                    principalSchema: "scheduling",
                    principalTable: "OutboxMessage",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessage_Delivered",
            schema: "scheduling",
            table: "OutboxMessage",
            column: "ProcessedOnUtc",
            filter: "[ProcessedOnUtc] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessage_Unprocessed",
            schema: "scheduling",
            table: "OutboxMessage",
            column: "OccurredOnUtc",
            filter: "[ProcessedOnUtc] IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OutboxMessageConsumer",
            schema: "scheduling");

        migrationBuilder.DropTable(
            name: "OutboxMessage",
            schema: "scheduling");
    }
}
