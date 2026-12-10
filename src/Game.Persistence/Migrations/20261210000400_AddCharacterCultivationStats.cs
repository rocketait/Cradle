using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCharacterCultivationStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "CoreSwingThreshold",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0.5f);

            migrationBuilder.AddColumn<float>(
                name: "OverchargeLimitRatio",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1.25f);

            migrationBuilder.AddColumn<float>(
                name: "UnderchargeLimitRatio",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0.25f);

            migrationBuilder.AddColumn<float>(
                name: "MadraRegenRate",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1.4f);

            migrationBuilder.AddColumn<float>(
                name: "CycleEfficiencyMultiplier",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1f);

            migrationBuilder.AddColumn<float>(
                name: "FocusEfficiencyMultiplier",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1f);

            migrationBuilder.AddColumn<float>(
                name: "ChannelStrainMultiplier",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1f);

            migrationBuilder.AddColumn<float>(
                name: "ChannelRecoveryRate",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 22f);

            migrationBuilder.AddColumn<float>(
                name: "CoreGrowthMultiplier",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 1f);

            migrationBuilder.AddColumn<float>(
                name: "OverchargeFatigue",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "UnderchargeFatigue",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0f);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "CoreSwingThreshold", table: "Characters");
            migrationBuilder.DropColumn(name: "OverchargeLimitRatio", table: "Characters");
            migrationBuilder.DropColumn(name: "UnderchargeLimitRatio", table: "Characters");
            migrationBuilder.DropColumn(name: "MadraRegenRate", table: "Characters");
            migrationBuilder.DropColumn(name: "CycleEfficiencyMultiplier", table: "Characters");
            migrationBuilder.DropColumn(name: "FocusEfficiencyMultiplier", table: "Characters");
            migrationBuilder.DropColumn(name: "ChannelStrainMultiplier", table: "Characters");
            migrationBuilder.DropColumn(name: "ChannelRecoveryRate", table: "Characters");
            migrationBuilder.DropColumn(name: "CoreGrowthMultiplier", table: "Characters");
            migrationBuilder.DropColumn(name: "OverchargeFatigue", table: "Characters");
            migrationBuilder.DropColumn(name: "UnderchargeFatigue", table: "Characters");
        }
    }
}
