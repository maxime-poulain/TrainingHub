using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class CountSeatsByOccurrence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "OnsiteSeatsTaken",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "RemoteSeatsTaken",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "SeatChanges",
            schema: "scheduling",
            table: "Enrollment",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        // Until this migration every participant held, on every day, the seat they enrolled in:
        // nobody could change one (ADR 0142). So each day counts what its session counts, and no
        // enrollment has a change to remember, which the column's default already says.
        migrationBuilder.Sql(
            """
            UPDATE [Occurrence]
            SET [OnsiteSeatsTaken] = [Session].[OnsiteSeatsTaken],
                [RemoteSeatsTaken] = [Session].[RemoteSeatsTaken]
            FROM [scheduling].[TrainingOccurrence] AS [Occurrence]
            INNER JOIN [scheduling].[TrainingSession] AS [Session]
                ON [Session].[Id] = [Occurrence].[TrainingSessionId];
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "OnsiteSeatsTaken",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "RemoteSeatsTaken",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "SeatChanges",
            schema: "scheduling",
            table: "Enrollment");
    }
}
