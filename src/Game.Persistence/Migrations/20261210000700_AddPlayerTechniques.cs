using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerTechniques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerTechniques",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CharacterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SlotIndex = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TechniqueType = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Aspect = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    EnforcerTarget = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    ForgerShape = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    PathPointsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ResonanceScore = table.Column<float>(type: "real", nullable: false),
                    BindingMastery = table.Column<float>(type: "real", nullable: false),
                    MadraCost = table.Column<float>(type: "real", nullable: false),
                    StrainCost = table.Column<float>(type: "real", nullable: false),
                    PowerMultiplier = table.Column<float>(type: "real", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerTechniques", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerTechniques_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerTechniques_CharacterId_SlotIndex",
                table: "PlayerTechniques",
                columns: new[] { "CharacterId", "SlotIndex" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlayerTechniques");
        }
    }
}
