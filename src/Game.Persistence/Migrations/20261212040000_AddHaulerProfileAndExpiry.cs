using System;
using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261212040000_AddHaulerProfileAndExpiry")]
public partial class AddHaulerProfileAndExpiry : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "HaulerProfile",
            table: "InventoryContainers",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "ExpiresAtUtc",
            table: "InventoryContainers",
            type: "datetime2",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "HaulerProfile",
            table: "InventoryContainers");

        migrationBuilder.DropColumn(
            name: "ExpiresAtUtc",
            table: "InventoryContainers");
    }
}
