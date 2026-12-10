using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
/// <remarks>
/// The topics leave the <c>TrainingTopic</c> side table for a JSON column on the training's own
/// row, the shape EF Core 11 gives a complex collection (ADR 0107). The tool scaffolded this as a
/// table dropped and an empty column added, which would have erased every training's topics; both
/// halves are written by hand so the rows are carried across in each direction.
/// </remarks>
public partial class StoreTopicsAsAValueCollection : Migration
{
    /// <inheritdoc />
    /// <remarks>
    /// Column first, copy second, table last. <c>FOR JSON PATH</c> writes
    /// <c>[{"Name":"…"}]</c>, the document the complex collection reads; a training with no row
    /// in the side table gets the empty array the column defaults to. The order is the name's,
    /// because the side table kept none — its rows came back in key order, which was a random
    /// identifier's.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Topics",
            table: "Training",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.Sql(
            """
            UPDATE [training]
            SET [Topics] = COALESCE(
                (SELECT [topic].[Name] AS [Name]
                 FROM [TrainingTopic] AS [topic]
                 WHERE [topic].[TrainingId] = [training].[Id]
                 ORDER BY [topic].[Name]
                 FOR JSON PATH),
                N'[]')
            FROM [Training] AS [training];
            """);

        migrationBuilder.DropTable(
            name: "TrainingTopic");
    }

    /// <inheritdoc />
    /// <remarks>
    /// The same three steps in reverse: the side table as it was, a row per element of each
    /// training's array — keyed by a fresh identifier, which is all the old key ever was — and the
    /// column last.
    /// </remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TrainingTopic",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                TrainingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingTopic", x => x.Id);
                table.ForeignKey(
                    name: "FK_TrainingTopic_Training_TrainingId",
                    column: x => x.TrainingId,
                    principalTable: "Training",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingTopic_TrainingId",
            table: "TrainingTopic",
            column: "TrainingId");

        migrationBuilder.Sql(
            """
            INSERT INTO [TrainingTopic] ([Id], [Name], [TrainingId])
            SELECT NEWID(), [topic].[Name], [training].[Id]
            FROM [Training] AS [training]
            CROSS APPLY OPENJSON([training].[Topics]) WITH ([Name] nvarchar(50) '$.Name') AS [topic];
            """);

        migrationBuilder.DropColumn(
            name: "Topics",
            table: "Training");
    }
}
