using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261226045856_KeepEachFeedbackAnswer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The totals and receipts are dropped on purpose, never carried over: whoever answered was promised
        // that only averages over four ratings would be read, and none of those surveys has closed yet. An
        // open survey invites them again (ADR 0220).
        migrationBuilder.DropColumn(
            name: "AnswerCount",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.DropColumn(
            name: "ContentPoints",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.DropColumn(
            name: "OrganizationPoints",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.DropColumn(
            name: "Receipts",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.DropColumn(
            name: "RecommendationPoints",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.DropColumn(
            name: "TrainerPoints",
            schema: "scheduling",
            table: "FeedbackSurvey");

        migrationBuilder.CreateTable(
            name: "FeedbackAnswer",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Author = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainerComment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                TrainerStars = table.Column<int>(type: "int", nullable: false),
                TrainingComment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                TrainingStars = table.Column<int>(type: "int", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeedbackAnswer", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackAnswer_Author",
            schema: "scheduling",
            table: "FeedbackAnswer",
            column: "Author");

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackAnswer_OnePerEnrollment",
            schema: "scheduling",
            table: "FeedbackAnswer",
            column: "EnrollmentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackAnswer_TrainingSessionId",
            schema: "scheduling",
            table: "FeedbackAnswer",
            column: "TrainingSessionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The answers are lost: totals of four ratings cannot be rebuilt from two reviews. The surveys go
        // back to having received none.
        migrationBuilder.DropTable(
            name: "FeedbackAnswer",
            schema: "scheduling");

        migrationBuilder.AddColumn<int>(
            name: "AnswerCount",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "ContentPoints",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "OrganizationPoints",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "Receipts",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<int>(
            name: "RecommendationPoints",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "TrainerPoints",
            schema: "scheduling",
            table: "FeedbackSurvey",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }
}
