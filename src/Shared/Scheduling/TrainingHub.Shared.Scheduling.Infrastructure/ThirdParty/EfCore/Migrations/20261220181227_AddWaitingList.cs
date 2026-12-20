using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220181227_AddWaitingList : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "LastWaitingPosition",
            schema: "scheduling",
            table: "TrainingSession",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.CreateTable(
            name: "WaitingEntry",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Member = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Position = table.Column<long>(type: "bigint", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WaitingEntry", x => x.Id);
                table.ForeignKey(
                    name: "FK_WaitingEntry_TrainingSession_TrainingSessionId",
                    column: x => x.TrainingSessionId,
                    principalSchema: "scheduling",
                    principalTable: "TrainingSession",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WaitingEntry_ExpiresAt",
            schema: "scheduling",
            table: "WaitingEntry",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_WaitingEntry_TrainingSessionId_Member",
            schema: "scheduling",
            table: "WaitingEntry",
            columns: new[] { "TrainingSessionId", "Member" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WaitingEntry_TrainingSessionId_Position",
            schema: "scheduling",
            table: "WaitingEntry",
            columns: new[] { "TrainingSessionId", "Position" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WaitingEntry",
            schema: "scheduling");

        migrationBuilder.DropColumn(
            name: "LastWaitingPosition",
            schema: "scheduling",
            table: "TrainingSession");
    }
}
