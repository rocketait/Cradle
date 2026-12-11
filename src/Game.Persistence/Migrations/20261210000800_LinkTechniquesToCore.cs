using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LinkTechniquesToCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlayerTechniques_CharacterId_SlotIndex",
                table: "PlayerTechniques");

            migrationBuilder.AddColumn<Guid>(
                name: "CoreId",
                table: "PlayerTechniques",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Backfill any existing PlayerTechniques rows to the matching-aspect core (or active/primary core).
            migrationBuilder.Sql(@"
UPDATE t
SET t.CoreId = COALESCE(
    (SELECT TOP 1 c.Id
     FROM [dbo].[PlayerCores] c
     WHERE c.CharacterId = t.CharacterId
       AND c.AspectCompositionJson LIKE '%' + t.Aspect + '%'
     ORDER BY c.CoreIndex),
    ch.ActiveCoreId,
    (SELECT TOP 1 c.Id
     FROM [dbo].[PlayerCores] c
     WHERE c.CharacterId = t.CharacterId
     ORDER BY c.CoreIndex)
)
FROM [dbo].[PlayerTechniques] t
INNER JOIN [dbo].[Characters] ch ON ch.Id = t.CharacterId
WHERE t.CoreId = '00000000-0000-0000-0000-000000000000';");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerTechniques_CharacterId_CoreId_SlotIndex",
                table: "PlayerTechniques",
                columns: new[] { "CharacterId", "CoreId", "SlotIndex" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlayerTechniques_CharacterId_CoreId_SlotIndex",
                table: "PlayerTechniques");

            migrationBuilder.DropColumn(
                name: "CoreId",
                table: "PlayerTechniques");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerTechniques_CharacterId_SlotIndex",
                table: "PlayerTechniques",
                columns: new[] { "CharacterId", "SlotIndex" });
        }
    }
}
