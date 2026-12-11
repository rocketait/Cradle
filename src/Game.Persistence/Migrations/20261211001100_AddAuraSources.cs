using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuraSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuraSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    SourceKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false, defaultValue: "Landmark"),
                    X = table.Column<float>(type: "real", nullable: false),
                    Y = table.Column<float>(type: "real", nullable: false),
                    Z = table.Column<float>(type: "real", nullable: false, defaultValue: 0f),
                    Aspect = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SecondaryAspect = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    SecondaryRatio = table.Column<float>(type: "real", nullable: false, defaultValue: 0f),
                    PeakDensity = table.Column<float>(type: "real", nullable: false, defaultValue: 1f),
                    PeakAmount = table.Column<float>(type: "real", nullable: false, defaultValue: 1500f),
                    Radius = table.Column<float>(type: "real", nullable: false, defaultValue: 6.5f),
                    RegenPerSecond = table.Column<float>(type: "real", nullable: false, defaultValue: 0f),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuraSources", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuraSources_ZoneId_IsActive",
                table: "AuraSources",
                columns: new[] { "ZoneId", "IsActive" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuraSources");
        }
    }
}
