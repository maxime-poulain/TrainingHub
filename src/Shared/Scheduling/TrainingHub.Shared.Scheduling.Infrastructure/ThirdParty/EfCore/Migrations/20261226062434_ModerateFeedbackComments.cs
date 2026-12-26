using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261226062434_ModerateFeedbackComments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // SQL Server draws a new value for each row already there, so every comment written before gets an identifier of
        // its own, and the unique indexes below hold (ADR 0222).
        migrationBuilder.AddColumn<Guid>(
            name: "TrainerCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.AddColumn<Guid>(
            name: "TrainingCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.CreateTable(
            name: "AuthorSearch",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RemovedAnswerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuthorSearch", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CommentReport",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Subject = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Ground = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                FeedbackAnswerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: false),
                ModifiedOn = table.Column<DateTime>(type: "datetime2(7)", precision: 7, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CommentReport", x => x.Id);
                table.ForeignKey(
                    name: "FK_CommentReport_FeedbackAnswer_FeedbackAnswerId",
                    column: x => x.FeedbackAnswerId,
                    principalSchema: "scheduling",
                    principalTable: "FeedbackAnswer",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RemovedAnswer",
            schema: "scheduling",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TrainingSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Author = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                WarningNumber = table.Column<int>(type: "int", nullable: true),
                Subject = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Ground = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
                RemovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RemovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false),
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
                table.PrimaryKey("PK_RemovedAnswer", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackAnswer_TrainerCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer",
            column: "TrainerCommentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackAnswer_TrainingCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer",
            column: "TrainingCommentId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AuthorSearch_RemovedAnswerId",
            schema: "scheduling",
            table: "AuthorSearch",
            column: "RemovedAnswerId");

        migrationBuilder.CreateIndex(
            name: "IX_CommentReport_FeedbackAnswerId_Subject",
            schema: "scheduling",
            table: "CommentReport",
            columns: new[] { "FeedbackAnswerId", "Subject" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CommentReport_Status_ReportedAt",
            schema: "scheduling",
            table: "CommentReport",
            columns: new[] { "Status", "ReportedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_RemovedAnswer_EnrollmentId",
            schema: "scheduling",
            table: "RemovedAnswer",
            column: "EnrollmentId",
            unique: true,
            filter: "[EnrollmentId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RemovedAnswer_OneNumberPerWarning",
            schema: "scheduling",
            table: "RemovedAnswer",
            columns: new[] { "Author", "WarningNumber" },
            unique: true,
            filter: "[Author] IS NOT NULL AND [WarningNumber] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RemovedAnswer_RemovedAt",
            schema: "scheduling",
            table: "RemovedAnswer",
            column: "RemovedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuthorSearch",
            schema: "scheduling");

        migrationBuilder.DropTable(
            name: "CommentReport",
            schema: "scheduling");

        migrationBuilder.DropTable(
            name: "RemovedAnswer",
            schema: "scheduling");

        migrationBuilder.DropIndex(
            name: "IX_FeedbackAnswer_TrainerCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer");

        migrationBuilder.DropIndex(
            name: "IX_FeedbackAnswer_TrainingCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer");

        migrationBuilder.DropColumn(
            name: "TrainerCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer");

        migrationBuilder.DropColumn(
            name: "TrainingCommentId",
            schema: "scheduling",
            table: "FeedbackAnswer");
    }
}
