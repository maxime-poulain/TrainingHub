using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261226122438_CountWarningsForNinetyDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FeedbackRight",
            schema: "scheduling",
            columns: table => new
            {
                MemberId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SuspendedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                Warnings = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeedbackRight", x => x.MemberId);
            });

        // The removals decided before this change are read again in the order of their decisions, under the rules of
        // FeedbackRight.Warn: ninety days for a warning, the third active one suspends, and a removal during a suspension
        // gives none. No period starts today, and what has already ended is not written (ADR 0225).
        migrationBuilder.Sql(
            """
            DECLARE @Warning TABLE (MemberId uniqueidentifier NOT NULL, DecidedAt datetimeoffset(7) NOT NULL, Ground nvarchar(20) NOT NULL);
            DECLARE @Member TABLE (MemberId uniqueidentifier NOT NULL PRIMARY KEY, SuspendedUntil datetimeoffset(7) NULL);
            DECLARE @MemberId uniqueidentifier, @DecidedAt datetimeoffset(7), @Ground nvarchar(20);

            DECLARE Removals CURSOR LOCAL FAST_FORWARD FOR
                SELECT [Author], [RemovedAt], [Ground] FROM [scheduling].[RemovedAnswer]
                WHERE [Author] IS NOT NULL
                ORDER BY [RemovedAt], [WarningNumber];
            OPEN Removals;
            FETCH NEXT FROM Removals INTO @MemberId, @DecidedAt, @Ground;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM @Member WHERE MemberId = @MemberId)
                    INSERT INTO @Member (MemberId) VALUES (@MemberId);

                IF NOT EXISTS (SELECT 1 FROM @Member WHERE MemberId = @MemberId AND SuspendedUntil > @DecidedAt)
                BEGIN
                    DELETE FROM @Warning WHERE MemberId = @MemberId AND DATEADD(DAY, 90, DecidedAt) <= @DecidedAt;
                    INSERT INTO @Warning (MemberId, DecidedAt, Ground) VALUES (@MemberId, @DecidedAt, @Ground);
                    UPDATE @Member
                    SET SuspendedUntil = CASE
                        WHEN (SELECT COUNT(*) FROM @Warning WHERE MemberId = @MemberId) = 3 THEN DATEADD(DAY, 90, @DecidedAt)
                    END
                    WHERE MemberId = @MemberId;
                END;

                FETCH NEXT FROM Removals INTO @MemberId, @DecidedAt, @Ground;
            END;
            CLOSE Removals;
            DEALLOCATE Removals;

            DELETE FROM @Warning WHERE DATEADD(DAY, 90, DecidedAt) <= SYSDATETIMEOFFSET();
            INSERT INTO [scheduling].[FeedbackRight] ([MemberId], [Warnings], [SuspendedUntil])
            SELECT member.MemberId,
                (SELECT CONVERT(nvarchar(40), SWITCHOFFSET(warning.DecidedAt, 0), 127) AS [DecidedAt], warning.Ground AS [Ground]
                 FROM @Warning AS warning
                 WHERE warning.MemberId = member.MemberId
                 ORDER BY warning.DecidedAt
                 FOR JSON PATH),
                member.SuspendedUntil
            FROM @Member AS member
            WHERE EXISTS (SELECT 1 FROM @Warning AS warning WHERE warning.MemberId = member.MemberId);
            """);

        // Cleanup had already unlinked the enrollment of these answers and kept the author for the warnings. The warnings
        // are counted elsewhere now, so the answers forget the author too, as any other answer did at that moment. While
        // their warning may still count they are deleted, because it holds the instant of the removal.
        migrationBuilder.Sql(
            """
            DELETE FROM [scheduling].[RemovedAnswer]
            WHERE [EnrollmentId] IS NULL AND [Author] IS NOT NULL AND DATEADD(DAY, 90, [RemovedAt]) > SYSDATETIMEOFFSET();
            UPDATE [scheduling].[RemovedAnswer] SET [Author] = NULL WHERE [EnrollmentId] IS NULL AND [Author] IS NOT NULL;
            """);

        migrationBuilder.DropIndex(
            name: "IX_RemovedAnswer_OneNumberPerWarning",
            schema: "scheduling",
            table: "RemovedAnswer");

        migrationBuilder.DropColumn(
            name: "WarningNumber",
            schema: "scheduling",
            table: "RemovedAnswer");

        migrationBuilder.CreateIndex(
            name: "IX_RemovedAnswer_Author",
            schema: "scheduling",
            table: "RemovedAnswer",
            column: "Author");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FeedbackRight",
            schema: "scheduling");

        migrationBuilder.DropIndex(
            name: "IX_RemovedAnswer_Author",
            schema: "scheduling",
            table: "RemovedAnswer");

        migrationBuilder.AddColumn<int>(
            name: "WarningNumber",
            schema: "scheduling",
            table: "RemovedAnswer",
            type: "int",
            nullable: true);

        // Before, every removal was a warning for good, numbered in the order of the decisions. The authors forgotten and
        // the answers deleted since are lost, and so are the ends of the warnings.
        migrationBuilder.Sql(
            """
            WITH Numbered AS (
                SELECT [WarningNumber], ROW_NUMBER() OVER (PARTITION BY [Author] ORDER BY [RemovedAt], [Id]) AS Number
                FROM [scheduling].[RemovedAnswer]
                WHERE [Author] IS NOT NULL
            )
            UPDATE Numbered SET [WarningNumber] = Number;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_RemovedAnswer_OneNumberPerWarning",
            schema: "scheduling",
            table: "RemovedAnswer",
            columns: new[] { "Author", "WarningNumber" },
            unique: true,
            filter: "[Author] IS NOT NULL AND [WarningNumber] IS NOT NULL");
    }
}
