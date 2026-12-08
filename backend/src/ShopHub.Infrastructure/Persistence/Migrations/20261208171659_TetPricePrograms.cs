using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TetPricePrograms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // UC09: the Chợ Tết price (kind TetPrice) runs for the whole programme beside the one discount / Flash Sale a SKU may have
            migrationBuilder.Sql("""
                ALTER TABLE promo.price_programs DROP CONSTRAINT IF EXISTS ex_price_programs_sku_period;
                ALTER TABLE promo.price_programs ADD CONSTRAINT ex_price_programs_sku_period
                EXCLUDE USING gist (sku_id WITH =, tstzrange(start_at, end_at) WITH &&) WHERE (is_active AND kind <> 'TetPrice');
                CREATE UNIQUE INDEX IF NOT EXISTS ux_price_programs_tet_sku ON promo.price_programs (sku_id) WHERE (is_active AND kind = 'TetPrice');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS promo.ux_price_programs_tet_sku;
                UPDATE promo.price_programs SET is_active = false WHERE kind = 'TetPrice';
                ALTER TABLE promo.price_programs DROP CONSTRAINT IF EXISTS ex_price_programs_sku_period;
                ALTER TABLE promo.price_programs ADD CONSTRAINT ex_price_programs_sku_period
                EXCLUDE USING gist (sku_id WITH =, tstzrange(start_at, end_at) WITH &&) WHERE (is_active);
                """);
        }
    }
}
