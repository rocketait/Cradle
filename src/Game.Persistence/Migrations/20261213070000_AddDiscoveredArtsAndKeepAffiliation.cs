using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261213070000_AddDiscoveredArtsAndKeepAffiliation")]
public partial class AddDiscoveredArtsAndKeepAffiliation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DiscoveredTechniqueIdsJson",
            table: "Characters",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "DiscoveredCyclingIdsJson",
            table: "Characters",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: false,
            defaultValue: "[]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DiscoveredTechniqueIdsJson",
            table: "Characters");

        migrationBuilder.DropColumn(
            name: "DiscoveredCyclingIdsJson",
            table: "Characters");
    }
}
