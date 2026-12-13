using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261213060000_AddClanAndSchoolAffiliation")]
public partial class AddClanAndSchoolAffiliation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ClanId",
            table: "Characters",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "clanless");

        migrationBuilder.AddColumn<string>(
            name: "SchoolId",
            table: "Characters",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ClanId",
            table: "Characters");

        migrationBuilder.DropColumn(
            name: "SchoolId",
            table: "Characters");
    }
}
