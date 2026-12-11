using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddElevationAndWorldTiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "Z",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.CreateTable(
                name: "WorldTiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TileX = table.Column<int>(type: "int", nullable: false),
                    TileY = table.Column<int>(type: "int", nullable: false),
                    Z = table.Column<float>(type: "real", nullable: false, defaultValue: 0f),
                    TileType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorldTiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorldTiles_ZoneId_TileX_TileY_Z",
                table: "WorldTiles",
                columns: new[] { "ZoneId", "TileX", "TileY", "Z" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorldTiles");

            migrationBuilder.DropColumn(
                name: "Z",
                table: "Characters");
        }
    }
}
