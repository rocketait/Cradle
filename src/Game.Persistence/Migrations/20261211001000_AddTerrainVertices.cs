using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTerrainVertices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TerrainVertices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    VertexX = table.Column<int>(type: "int", nullable: false),
                    VertexY = table.Column<int>(type: "int", nullable: false),
                    Z = table.Column<float>(type: "real", nullable: false, defaultValue: 0f),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TerrainVertices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TerrainVertices_ZoneId_VertexX_VertexY",
                table: "TerrainVertices",
                columns: new[] { "ZoneId", "VertexX", "VertexY" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TerrainVertices");
        }
    }
}
