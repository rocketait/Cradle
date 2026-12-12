using System;
using Game.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(GameDbContext))]
[Migration("20261212020000_AddPlayerSkills")]
public partial class AddPlayerSkills : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PlayerSkills",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CharacterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SkillId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Value = table.Column<float>(type: "real", nullable: false),
                Experience = table.Column<float>(type: "real", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlayerSkills", x => x.Id);
                table.ForeignKey(
                    name: "FK_PlayerSkills_Characters_CharacterId",
                    column: x => x.CharacterId,
                    principalTable: "Characters",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PlayerSkills_CharacterId_SkillId",
            table: "PlayerSkills",
            columns: new[] { "CharacterId", "SkillId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "PlayerSkills");
    }
}
