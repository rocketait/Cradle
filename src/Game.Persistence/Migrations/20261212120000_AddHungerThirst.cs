using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261212120000_AddHungerThirst")]
public partial class AddHungerThirst : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<float>(
            name: "Hunger",
            table: "Characters",
            type: "real",
            nullable: false,
            defaultValue: 100f);

        migrationBuilder.AddColumn<float>(
            name: "MaxHunger",
            table: "Characters",
            type: "real",
            nullable: false,
            defaultValue: 100f);

        migrationBuilder.AddColumn<float>(
            name: "Thirst",
            table: "Characters",
            type: "real",
            nullable: false,
            defaultValue: 100f);

        migrationBuilder.AddColumn<float>(
            name: "MaxThirst",
            table: "Characters",
            type: "real",
            nullable: false,
            defaultValue: 100f);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Hunger", table: "Characters");
        migrationBuilder.DropColumn(name: "MaxHunger", table: "Characters");
        migrationBuilder.DropColumn(name: "Thirst", table: "Characters");
        migrationBuilder.DropColumn(name: "MaxThirst", table: "Characters");
    }
}
