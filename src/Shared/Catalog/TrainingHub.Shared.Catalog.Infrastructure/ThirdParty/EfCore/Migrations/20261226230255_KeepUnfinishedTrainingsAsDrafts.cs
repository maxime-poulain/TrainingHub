using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
/// <remarks>
/// A draft replaces the unpublished training, needs a title alone, and is dated by its first
/// publication (ADR 0226). The tool scaffolded the schema; what it could not know is written by
/// hand: the word the stored statuses take, the date of the trainings that exist already, and a
/// column of the index renamed rather than dropped with what it holds.
/// </remarks>
public partial class _20261226230255_KeepUnfinishedTrainingsAsDrafts : Migration
{
    /// <inheritdoc />
    /// <remarks>
    /// Every training stored before this migration was published the moment it was created,
    /// whatever its status is today, so its creation is its first publication and no training
    /// changes place among the newest of the catalog. The entries of the index follow by keeping
    /// the date they have, which was that same creation.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingSearchEntry_OfferedNewest",
            table: "TrainingSearchEntry");

        migrationBuilder.RenameColumn(
            name: "CreatedOnUtc",
            table: "TrainingSearchEntry",
            newName: "FirstPublishedOnUtc");

        migrationBuilder.AlterColumn<DateTime>(
            name: "FirstPublishedOnUtc",
            table: "TrainingSearchEntry",
            type: "datetime2(7)",
            precision: 7,
            nullable: true,
            oldClrType: typeof(DateTime),
            oldType: "datetime2(7)",
            oldPrecision: 7);

        migrationBuilder.AlterColumn<string>(
            name: "Prerequisites",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500);

        migrationBuilder.AlterColumn<string>(
            name: "Description",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500);

        migrationBuilder.AlterColumn<string>(
            name: "AcquiredSkills",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "FirstPublishedOn",
            table: "Training",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        // The audit column holds UTC without saying so; the offset it is given here is that fact.
        migrationBuilder.Sql(
            """
            UPDATE [Training]
            SET [FirstPublishedOn] = TODATETIMEOFFSET([CreatedOn], '+00:00');

            UPDATE [Training]
            SET [Status] = N'Draft'
            WHERE [Status] = N'Unpublished';
            """);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSearchEntry_OfferedNewest",
            table: "TrainingSearchEntry",
            columns: new[] { "IsPublished", "IsTrainerHidden", "FirstPublishedOnUtc", "TrainingId" },
            descending: new[] { false, false, true, false });
    }

    /// <inheritdoc />
    /// <remarks>
    /// Three things are lost on the way back. The former model has no first publication, so the
    /// index is dated by the creation again and a training published long after it was started
    /// moves down the newest. It has no training without a description, prerequisites or acquired
    /// skills, and refuses an empty one when it reads the row, so whatever a draft had left out
    /// becomes the sentence "To be completed.", which nothing tells apart from a text its trainer
    /// wrote. And a draft nobody ever published becomes an unpublished training like the others.
    /// </remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrainingSearchEntry_OfferedNewest",
            table: "TrainingSearchEntry");

        // An entry can outlive its training for the moment its removal takes to be delivered, and
        // the column is about to require a date of it too.
        migrationBuilder.Sql(
            """
            UPDATE [entry]
            SET [FirstPublishedOnUtc] =
                COALESCE([training].[CreatedOn], [entry].[FirstPublishedOnUtc], SYSUTCDATETIME())
            FROM [TrainingSearchEntry] AS [entry]
            LEFT JOIN [Training] AS [training] ON [training].[Id] = [entry].[TrainingId];

            UPDATE [Training]
            SET [Description] = COALESCE([Description], N'To be completed.'),
                [Prerequisites] = COALESCE([Prerequisites], N'To be completed.'),
                [AcquiredSkills] = COALESCE([AcquiredSkills], N'To be completed.')
            WHERE [Description] IS NULL OR [Prerequisites] IS NULL OR [AcquiredSkills] IS NULL;

            UPDATE [Training]
            SET [Status] = N'Unpublished'
            WHERE [Status] = N'Draft';
            """);

        migrationBuilder.DropColumn(
            name: "FirstPublishedOn",
            table: "Training");

        migrationBuilder.AlterColumn<DateTime>(
            name: "FirstPublishedOnUtc",
            table: "TrainingSearchEntry",
            type: "datetime2(7)",
            precision: 7,
            nullable: false,
            oldClrType: typeof(DateTime),
            oldType: "datetime2(7)",
            oldPrecision: 7,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "FirstPublishedOnUtc",
            table: "TrainingSearchEntry",
            newName: "CreatedOnUtc");

        migrationBuilder.AlterColumn<string>(
            name: "Prerequisites",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Description",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "AcquiredSkills",
            table: "Training",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500,
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrainingSearchEntry_OfferedNewest",
            table: "TrainingSearchEntry",
            columns: new[] { "IsPublished", "IsTrainerHidden", "CreatedOnUtc", "TrainingId" },
            descending: new[] { false, false, true, false });
    }
}
