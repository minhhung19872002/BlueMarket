using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// NĐ 13/2023 (Phase 15 A3): the birth date moves to an encrypted text column. The plain <c>date_of_birth</c> column is
    /// kept (unmapped) so <c>BirthDateBackfill</c> can encrypt the existing values at start-up with the application's key —
    /// SQL alone cannot; a later migration drops it once every environment has run the backfill (Q46).
    /// </summary>
    public partial class EncryptBirthDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "date_of_birth_cipher",
                schema: "iam",
                table: "users",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Encrypted values cannot be turned back into dates in SQL: going down loses the birth dates written since
            migrationBuilder.DropColumn(
                name: "date_of_birth_cipher",
                schema: "iam",
                table: "users");
        }
    }
}
