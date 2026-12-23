using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261223204221_HoldMakeUpPlaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "OnsiteGuestSeats",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "MovedAt",
            schema: "scheduling",
            table: "MakeUp",
            type: "datetimeoffset(7)",
            precision: 7,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ProposalsSpent",
            schema: "scheduling",
            table: "MakeUp",
            type: "int",
            nullable: false,
            defaultValue: 0);

        // Until this migration only a booking kept a place, already counted in OnsiteSeatsTaken. It is
        // counted among the guests too, and so is the place of a guest who then missed the class. A
        // class moved or canceled had given its places back, and a proposal held none: it keeps its
        // twenty-four hours without a place, which the confirmation takes. Nobody has used a proposal
        // yet, which the column's default already says (ADR 0211).
        migrationBuilder.Sql(
            """
            UPDATE [Occurrence]
            SET [OnsiteGuestSeats] = [Guests].[Seats]
            FROM [scheduling].[TrainingOccurrence] AS [Occurrence]
            INNER JOIN (
                SELECT [HostOccurrenceId], COUNT(*) AS [Seats]
                FROM [scheduling].[MakeUp]
                WHERE [Status] IN (N'Booked', N'Missed') AND [Seat] = N'Onsite'
                GROUP BY [HostOccurrenceId]) AS [Guests]
                ON [Guests].[HostOccurrenceId] = [Occurrence].[Id];
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // A proposal held no place before, so the places held for an answer are given back first. The
        // proposals used and the moves of a class are lost.
        migrationBuilder.Sql(
            """
            UPDATE [Occurrence]
            SET [OnsiteSeatsTaken] = [OnsiteSeatsTaken] - [Held].[Onsite],
                [RemoteSeatsTaken] = [RemoteSeatsTaken] - [Held].[Remote]
            FROM [scheduling].[TrainingOccurrence] AS [Occurrence]
            INNER JOIN (
                SELECT [HostOccurrenceId],
                    SUM(CASE WHEN [Seat] = N'Onsite' THEN 1 ELSE 0 END) AS [Onsite],
                    SUM(CASE WHEN [Seat] = N'Remote' THEN 1 ELSE 0 END) AS [Remote]
                FROM [scheduling].[MakeUp]
                WHERE [Status] = N'Proposed' AND [Seat] IS NOT NULL
                GROUP BY [HostOccurrenceId]) AS [Held]
                ON [Held].[HostOccurrenceId] = [Occurrence].[Id];

            UPDATE [scheduling].[MakeUp] SET [Seat] = NULL WHERE [Status] = N'Proposed';
            """);

        migrationBuilder.DropColumn(
            name: "OnsiteGuestSeats",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "MovedAt",
            schema: "scheduling",
            table: "MakeUp");

        migrationBuilder.DropColumn(
            name: "ProposalsSpent",
            schema: "scheduling",
            table: "MakeUp");
    }
}
