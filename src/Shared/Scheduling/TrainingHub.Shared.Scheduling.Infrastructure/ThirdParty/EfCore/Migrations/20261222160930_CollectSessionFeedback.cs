using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222160930_CollectSessionFeedback : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FeedbackSurvey",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClosesAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Receipts = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AnswerCount = table.Column<int>(type: "int", nullable: false),
                ContentPoints = table.Column<int>(type: "int", nullable: false),
                OrganizationPoints = table.Column<int>(type: "int", nullable: false),
                RecommendationPoints = table.Column<int>(type: "int", nullable: false),
                TrainerPoints = table.Column<int>(type: "int", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeedbackSurvey", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackSurvey_OnePerSession",
            schema: "scheduling",
            table: "FeedbackSurvey",
            column: "TrainingSessionId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FeedbackSurvey",
            schema: "scheduling");
    }
}
