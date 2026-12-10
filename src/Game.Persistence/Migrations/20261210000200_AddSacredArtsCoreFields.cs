using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSacredArtsCoreFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "ChannelHeat",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<string>(
                name: "CoreAspect",
                table: "Characters",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Pure");

            migrationBuilder.AddColumn<float>(
                name: "CoreDensity",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "MadraCurrent",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 50f);

            migrationBuilder.AddColumn<float>(
                name: "MadraMax",
                table: "Characters",
                type: "real",
                nullable: false,
                defaultValue: 100f);

            migrationBuilder.AddColumn<int>(
                name: "ResonanceSeed",
                table: "Characters",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ChannelHeat", table: "Characters");
            migrationBuilder.DropColumn(name: "CoreAspect", table: "Characters");
            migrationBuilder.DropColumn(name: "CoreDensity", table: "Characters");
            migrationBuilder.DropColumn(name: "MadraCurrent", table: "Characters");
            migrationBuilder.DropColumn(name: "MadraMax", table: "Characters");
            migrationBuilder.DropColumn(name: "ResonanceSeed", table: "Characters");
        }
    }
}
