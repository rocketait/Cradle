using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261213090000_AddFactionReputationAndTeachUnlocks")]
public partial class AddFactionReputationAndTeachUnlocks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FactionReputationJson",
            table: "Characters",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: false,
            defaultValue: "{}");

        migrationBuilder.AddColumn<string>(
            name: "UnlockedTeachIdsJson",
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
            name: "FactionReputationJson",
            table: "Characters");

        migrationBuilder.DropColumn(
            name: "UnlockedTeachIdsJson",
            table: "Characters");
    }
}
