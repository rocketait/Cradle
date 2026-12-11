using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCombatHealth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "Health",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 100f);

            migrationBuilder.AddColumn<float>(
                name: "MaxHealth",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 100f);

            migrationBuilder.AddColumn<float>(
                name: "Health",
                table: "WorldTiles",
                type: "real",
                nullable: false,
                defaultValue: 180f);

            migrationBuilder.AddColumn<float>(
                name: "MaxHealth",
                table: "WorldTiles",
                type: "real",
                nullable: false,
                defaultValue: 180f);

            // Align existing tile durability to material defaults cleanly on migration.
            migrationBuilder.Sql("""
                UPDATE [dbo].[WorldTiles] SET [Health] = 200, [MaxHealth] = 200 WHERE [TileType] = N'StoneWall';
                UPDATE [dbo].[WorldTiles] SET [Health] = 180, [MaxHealth] = 180 WHERE [TileType] = N'StoneFloor';
                UPDATE [dbo].[WorldTiles] SET [Health] = 90,  [MaxHealth] = 90  WHERE [TileType] = N'WoodWall';
                UPDATE [dbo].[WorldTiles] SET [Health] = 75,  [MaxHealth] = 75  WHERE [TileType] = N'WoodFloor';
                UPDATE [dbo].[WorldTiles] SET [Health] = 50,  [MaxHealth] = 50  WHERE [TileType] = N'Railing';
                UPDATE [dbo].[WorldTiles] SET [Health] = 110, [MaxHealth] = 110 WHERE [TileType] LIKE N'Stairs%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Health", table: "Characters");
            migrationBuilder.DropColumn(name: "MaxHealth", table: "Characters");
            migrationBuilder.DropColumn(name: "Health", table: "WorldTiles");
            migrationBuilder.DropColumn(name: "MaxHealth", table: "WorldTiles");
        }
    }
}
