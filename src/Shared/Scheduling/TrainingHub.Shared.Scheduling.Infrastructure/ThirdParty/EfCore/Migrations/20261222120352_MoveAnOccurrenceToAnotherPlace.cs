using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class _20261222120352_MoveAnOccurrenceToAnotherPlace : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "VenueChanges",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "RoomCode",
            schema: "scheduling",
            table: "TrainingOccurrence",
            type: "nvarchar(40)",
            maxLength: 40,
            nullable: true,
            computedColumnSql: "CASE WHEN ISJSON([VenueChanges]) = 1 AND [VenueChanges] <> N'[]' THEN COALESCE(CONVERT(nvarchar(40), JSON_VALUE([VenueChanges], '$[0].NewVenue.Location.RoomCode')), N'') END");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RoomCode",
            schema: "scheduling",
            table: "TrainingOccurrence");

        migrationBuilder.DropColumn(
            name: "VenueChanges",
            schema: "scheduling",
            table: "TrainingOccurrence");
    }
}
