using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ForcePasswordChangeForIssuedPasswords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ATTT 1.3a (Phase 17 item 32): accounts still on a system-issued password change it at the next sign-in
            migrationBuilder.Sql(ShopHub.Infrastructure.Seed.IssuedPasswordBackfill.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversible: which accounts were flagged before is not recorded, and clearing the flag would be unsafe
        }
    }
}
