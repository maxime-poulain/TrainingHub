using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261226054645_RemindOfClosingSurveys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FeedbackReminder",
            schema: "scheduling",
            columns: table => new
            {
                FeedbackSurveyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RecordedOn = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeedbackReminder", x => x.FeedbackSurveyId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FeedbackReminder",
            schema: "scheduling");
    }
}
