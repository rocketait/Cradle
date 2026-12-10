using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Game.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueNameIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Non-destructively suffix any pre-existing test duplicates so unique index creation succeeds cleanly.
            migrationBuilder.Sql(@"
WITH DupAccounts AS (
    SELECT Id, DisplayName,
           ROW_NUMBER() OVER (PARTITION BY LOWER(DisplayName) ORDER BY CreatedAt ASC, Id ASC) AS rn
    FROM Accounts
)
UPDATE DupAccounts
SET DisplayName = LEFT(DisplayName, 58) + '_' + CAST(rn AS NVARCHAR(5))
WHERE rn > 1;

WITH DupCharacters AS (
    SELECT Id, Name,
           ROW_NUMBER() OVER (PARTITION BY LOWER(Name) ORDER BY CreatedAt ASC, Id ASC) AS rn
    FROM Characters
)
UPDATE DupCharacters
SET Name = LEFT(Name, 58) + '_' + CAST(rn AS NVARCHAR(5))
WHERE rn > 1;");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_DisplayName",
                table: "Accounts",
                column: "DisplayName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Characters_Name",
                table: "Characters",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Accounts_DisplayName",
                table: "Accounts");

            migrationBuilder.DropIndex(
                name: "IX_Characters_Name",
                table: "Characters");
        }
    }
}
