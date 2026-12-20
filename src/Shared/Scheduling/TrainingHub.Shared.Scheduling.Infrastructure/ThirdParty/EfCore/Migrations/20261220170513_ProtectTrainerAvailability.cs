using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261220170513_ProtectTrainerAvailability : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Unavailabilities",
            schema: "scheduling",
            table: "TrainerCalendar",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        // Preserve the array order and both identifiers, including a draft with no delivery.
        // Only the address travels to the calendar. No venue instructions or remote room URL do.
        migrationBuilder.Sql("""
            UPDATE c
            SET [Commitments] = (
                SELECT JSON_VALUE(j.[value], '$.TrainingSessionId') AS [TrainingSessionId],
                       JSON_VALUE(j.[value], '$.TrainingOccurrenceId') AS [TrainingOccurrenceId],
                       JSON_QUERY(j.[value], '$.Schedule') AS [Schedule],
                       JSON_QUERY((
                           SELECT JSON_VALUE(s.[Delivery], '$.Location.Street') AS [Street],
                                  JSON_VALUE(s.[Delivery], '$.Location.PostalCode') AS [PostalCode],
                                  JSON_VALUE(s.[Delivery], '$.Location.City') AS [City]
                           WHERE JSON_QUERY(s.[Delivery], '$.Location') IS NOT NULL
                           FOR JSON PATH, WITHOUT_ARRAY_WRAPPER
                       )) AS [Address]
                FROM OPENJSON(c.[Commitments]) AS j
                LEFT JOIN [scheduling].[TrainingSession] AS s
                  ON s.[Id] = CONVERT(uniqueidentifier, JSON_VALUE(j.[value], '$.TrainingSessionId'))
                 AND s.[TrainerId] = c.[TrainerId]
                ORDER BY CONVERT(int, j.[key])
                FOR JSON PATH, INCLUDE_NULL_VALUES
            )
            FROM [scheduling].[TrainerCalendar] AS c;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE c
            SET [Commitments] = (
                SELECT JSON_VALUE(j.[value], '$.TrainingSessionId') AS [TrainingSessionId],
                       JSON_VALUE(j.[value], '$.TrainingOccurrenceId') AS [TrainingOccurrenceId],
                       JSON_QUERY(j.[value], '$.Schedule') AS [Schedule]
                FROM OPENJSON(c.[Commitments]) AS j
                ORDER BY CONVERT(int, j.[key])
                FOR JSON PATH
            )
            FROM [scheduling].[TrainerCalendar] AS c;
            """);

        migrationBuilder.DropColumn(
            name: "Unavailabilities",
            schema: "scheduling",
            table: "TrainerCalendar");
    }
}
