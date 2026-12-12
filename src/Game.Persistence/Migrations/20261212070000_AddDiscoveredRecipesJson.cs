using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261212070000_AddDiscoveredRecipesJson")]
public partial class AddDiscoveredRecipesJson : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DiscoveredRecipesJson",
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
            name: "DiscoveredRecipesJson",
            table: "Characters");
    }
}
