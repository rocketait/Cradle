using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiContainerInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ItemDefinitions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SizeCategory = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Bulk = table.Column<int>(type: "int", nullable: false),
                    Weight = table.Column<float>(type: "real", nullable: false),
                    MaxStack = table.Column<int>(type: "int", nullable: false),
                    HealHealth = table.Column<float>(type: "real", nullable: false),
                    RestoreMadra = table.Column<float>(type: "real", nullable: false),
                    EmittedAuraAspect = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    EmittedAuraStrength = table.Column<float>(type: "real", nullable: false),
                    IconGlyph = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ColorHex = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InventoryContainers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerCharacterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ContainerType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MaxSlots = table.Column<int>(type: "int", nullable: false),
                    MaxWeight = table.Column<float>(type: "real", nullable: false),
                    MaxItemBulk = table.Column<int>(type: "int", nullable: false),
                    IsStealable = table.Column<bool>(type: "bit", nullable: false),
                    IsPrivate = table.Column<bool>(type: "bit", nullable: false),
                    IsEquipped = table.Column<bool>(type: "bit", nullable: false),
                    IsFollowing = table.Column<bool>(type: "bit", nullable: false),
                    ZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    X = table.Column<float>(type: "real", nullable: false),
                    Y = table.Column<float>(type: "real", nullable: false),
                    Z = table.Column<float>(type: "real", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryContainers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryContainers_Characters_OwnerCharacterId",
                        column: x => x.OwnerCharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InventoryItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContainerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemDefinitionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    SlotIndex = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryItems_InventoryContainers_ContainerId",
                        column: x => x.ContainerId,
                        principalTable: "InventoryContainers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InventoryItems_ItemDefinitions_ItemDefinitionId",
                        column: x => x.ItemDefinitionId,
                        principalTable: "ItemDefinitions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryContainers_OwnerCharacterId",
                table: "InventoryContainers",
                column: "OwnerCharacterId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryContainers_ZoneId_ContainerType",
                table: "InventoryContainers",
                columns: new[] { "ZoneId", "ContainerType" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_ContainerId_SlotIndex",
                table: "InventoryItems",
                columns: new[] { "ContainerId", "SlotIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_ItemDefinitionId",
                table: "InventoryItems",
                column: "ItemDefinitionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "InventoryItems");
            migrationBuilder.DropTable(name: "InventoryContainers");
            migrationBuilder.DropTable(name: "ItemDefinitions");
        }
    }
}
