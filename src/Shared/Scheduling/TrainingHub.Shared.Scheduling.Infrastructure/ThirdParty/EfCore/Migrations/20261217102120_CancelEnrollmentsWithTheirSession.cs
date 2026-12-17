using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class CancelEnrollmentsWithTheirSession : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CanceledAt",
            schema: "scheduling",
            table: "Enrollment",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        // Sessions canceled before this migration left their enrollments confirmed. Each one ends
        // with its session now (ADR 0135), at the session's own cancellation instant, or, for a
        // session canceled before cancellations were recorded, at its last change, the closest
        // instant the row still holds. The seats stay counted, as the domain keeps them.
        migrationBuilder.Sql(
            """
            UPDATE [Enrollment]
            SET [Status] = N'Canceled',
                [CanceledAt] = COALESCE(
                    TRY_CONVERT(datetimeoffset(7), JSON_VALUE([Session].[Cancellation], '$.CanceledAt')),
                    TODATETIMEOFFSET(COALESCE([Session].[ModifiedOn], [Session].[CreatedOn]), '+00:00'))
            FROM [scheduling].[Enrollment] AS [Enrollment]
            INNER JOIN [scheduling].[TrainingSession] AS [Session]
                ON [Session].[Id] = [Enrollment].[TrainingSessionId]
            WHERE [Enrollment].[Status] = N'Confirmed'
              AND [Session].[Status] = N'Canceled';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Back to the rule before ADR 0135: a canceled session's enrollments stay confirmed.
        migrationBuilder.Sql(
            """
            UPDATE [scheduling].[Enrollment]
            SET [Status] = N'Confirmed'
            WHERE [Status] = N'Canceled';
            """);

        migrationBuilder.DropColumn(
            name: "CanceledAt",
            schema: "scheduling",
            table: "Enrollment");
    }
}
