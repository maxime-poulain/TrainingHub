using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222075017_RecordLateApprovals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LateApproval",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Seat = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ApprovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                AcceptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LateApproval", x => x.Id);
                table.ForeignKey(
                    name: "FK_LateApproval_TrainingSession_TrainingSessionId",
                    column: x => x.TrainingSessionId,
                    principalSchema: "scheduling",
                    principalTable: "TrainingSession",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LateApproval_OfferId",
            schema: "scheduling",
            table: "LateApproval",
            column: "OfferId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_LateApproval_TrainingSessionId",
            schema: "scheduling",
            table: "LateApproval",
            column: "TrainingSessionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LateApproval",
            schema: "scheduling");
    }
}
