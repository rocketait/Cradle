using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261211100000_AddItemDefinitionEquipSlot")]
public partial class AddItemDefinitionEquipSlot : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EquipSlot",
            table: "ItemDefinitions",
            type: "nvarchar(16)",
            maxLength: 16,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EquipSlot",
            table: "ItemDefinitions");
    }
}
