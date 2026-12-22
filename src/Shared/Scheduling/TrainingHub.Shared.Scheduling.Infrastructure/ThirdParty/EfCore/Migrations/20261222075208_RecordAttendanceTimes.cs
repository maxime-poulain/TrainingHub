using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222075208_RecordAttendanceTimes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE sheet
            SET [Entries] = updated.document
            FROM [scheduling].[AttendanceSheet] AS sheet
            CROSS APPLY (
                SELECT N'[' + STRING_AGG(JSON_MODIFY(item.[value], '$.Times', JSON_QUERY(N'[]')), N',')
                    WITHIN GROUP (ORDER BY CONVERT(int, item.[key])) + N']' AS document
                FROM OPENJSON(sheet.[Entries]) AS item
            ) AS updated
            WHERE updated.document IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    // Rolling back removes all attendance time revisions, preserving marks and observations.
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE sheet
            SET [Entries] = updated.document
            FROM [scheduling].[AttendanceSheet] AS sheet
            CROSS APPLY (
                SELECT N'[' + STRING_AGG(JSON_MODIFY(item.[value], '$.Times', NULL), N',')
                    WITHIN GROUP (ORDER BY CONVERT(int, item.[key])) + N']' AS document
                FROM OPENJSON(sheet.[Entries]) AS item
            ) AS updated
            WHERE updated.document IS NOT NULL;
            """);
    }
}
