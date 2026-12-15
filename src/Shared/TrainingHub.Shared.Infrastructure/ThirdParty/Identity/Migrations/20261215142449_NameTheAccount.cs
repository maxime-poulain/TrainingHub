using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.Shared.Infrastructure.ThirdParty.Identity.Migrations;

/// <inheritdoc />
/// <remarks>
/// The account holder's name, a fourth guest of the Identity store (ADR 0126). Every account
/// registered before it was a trainer's, so each gets its trainer's name copied in once, here: the
/// one statement that reads the Catalog's table from this store, guarded so that a database whose
/// Catalog has not been created yet — a fresh one, which has no account to name — skips it.
/// </remarks>
public partial class NameTheAccount : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountName",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Firstname = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Lastname = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountName", x => x.UserId);
                table.ForeignKey(
                    name: "FK_AccountName_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'[dbo].[Trainer]') IS NOT NULL
                EXEC(N'INSERT INTO [AccountName] ([UserId], [Firstname], [Lastname])
                       SELECT [trainer].[UserId], [trainer].[Firstname], [trainer].[Lastname]
                       FROM (SELECT [UserId], [Firstname], [Lastname],
                                    ROW_NUMBER() OVER (PARTITION BY [UserId] ORDER BY [Id]) AS [Rank]
                             FROM [dbo].[Trainer]) AS [trainer]
                       WHERE [trainer].[Rank] = 1
                         AND EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [AspNetUsers].[Id] = [trainer].[UserId])');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AccountName");
    }
}
