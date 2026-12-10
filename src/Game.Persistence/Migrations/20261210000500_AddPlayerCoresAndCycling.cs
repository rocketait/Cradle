using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerCoresAndCycling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ActiveCoreId",
                table: "Characters",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "CoreSplitRetentionRatio",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0.4f);

            migrationBuilder.AddColumn<float>(
                name: "CoreSwitchStrainCost",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 14f);

            migrationBuilder.CreateTable(
                name: "PlayerCores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CharacterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CoreIndex = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AspectCompositionJson = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    ActiveCyclingTechnique = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TargetPurifyAspect = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    MadraCurrent = table.Column<float>(type: "real", nullable: false),
                    MadraMax = table.Column<float>(type: "real", nullable: false),
                    CoreDensity = table.Column<float>(type: "real", nullable: false),
                    CoreSwingThreshold = table.Column<float>(type: "real", nullable: false),
                    OverchargeLimitRatio = table.Column<float>(type: "real", nullable: false),
                    UnderchargeLimitRatio = table.Column<float>(type: "real", nullable: false),
                    MadraRegenRate = table.Column<float>(type: "real", nullable: false),
                    CycleEfficiencyMultiplier = table.Column<float>(type: "real", nullable: false),
                    FocusEfficiencyMultiplier = table.Column<float>(type: "real", nullable: false),
                    CoreGrowthMultiplier = table.Column<float>(type: "real", nullable: false),
                    OverchargeFatigue = table.Column<float>(type: "real", nullable: false),
                    UnderchargeFatigue = table.Column<float>(type: "real", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerCores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerCores_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerCores_CharacterId_CoreIndex",
                table: "PlayerCores",
                columns: new[] { "CharacterId", "CoreIndex" },
                unique: true);

            // Backfill a Primary Core row for every existing character and point ActiveCoreId at it.
            migrationBuilder.Sql(@"
INSERT INTO [dbo].[PlayerCores] (
    [Id], [CharacterId], [CoreIndex], [Name], [AspectCompositionJson],
    [ActiveCyclingTechnique], [TargetPurifyAspect],
    [MadraCurrent], [MadraMax], [CoreDensity],
    [CoreSwingThreshold], [OverchargeLimitRatio], [UnderchargeLimitRatio],
    [MadraRegenRate], [CycleEfficiencyMultiplier], [FocusEfficiencyMultiplier],
    [CoreGrowthMultiplier], [OverchargeFatigue], [UnderchargeFatigue], [CreatedAt]
)
SELECT
    NEWID(),
    c.[Id],
    0,
    N'Primary Core',
    N'{""' + COALESCE(NULLIF(LTRIM(RTRIM(c.[CoreAspect])), N''), N'Pure') + N'"":1}',
    N'Balanced',
    NULL,
    c.[MadraCurrent],
    c.[MadraMax],
    CASE WHEN UPPER(c.[Stage]) = N'COPPER' AND c.[CoreDensity] < 100 THEN 100 + c.[CoreDensity] ELSE c.[CoreDensity] END,
    c.[CoreSwingThreshold],
    c.[OverchargeLimitRatio],
    c.[UnderchargeLimitRatio],
    c.[MadraRegenRate],
    c.[CycleEfficiencyMultiplier],
    c.[FocusEfficiencyMultiplier],
    c.[CoreGrowthMultiplier],
    c.[OverchargeFatigue],
    c.[UnderchargeFatigue],
    c.[CreatedAt]
FROM [dbo].[Characters] AS c
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[PlayerCores] AS pc WHERE pc.[CharacterId] = c.[Id]
);

UPDATE c
SET c.[ActiveCoreId] = pc.[Id]
FROM [dbo].[Characters] AS c
INNER JOIN [dbo].[PlayerCores] AS pc
    ON pc.[CharacterId] = c.[Id] AND pc.[CoreIndex] = 0
WHERE c.[ActiveCoreId] IS NULL;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "PlayerCores");
            migrationBuilder.DropColumn(name: "ActiveCoreId", table: "Characters");
            migrationBuilder.DropColumn(name: "CoreSplitRetentionRatio", table: "Characters");
            migrationBuilder.DropColumn(name: "CoreSwitchStrainCost", table: "Characters");
        }
    }
}
