using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GiftForfeited : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "forfeited",
                schema: "gift",
                table: "gift_voucher_transactions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // L247: spends made before this column by single-use vouchers gave up the rest of the face value with the payment
            migrationBuilder.Sql("""
                UPDATE gift.gift_voucher_transactions t SET forfeited = GREATEST(0, v.face_value - t.amount)
                FROM gift.gift_vouchers v JOIN gift.gift_voucher_batches b ON b.id = v.batch_id
                WHERE t.voucher_id = v.id AND t.kind = 'Spend' AND NOT b.multi_use;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "forfeited",
                schema: "gift",
                table: "gift_voucher_transactions");
        }
    }
}
