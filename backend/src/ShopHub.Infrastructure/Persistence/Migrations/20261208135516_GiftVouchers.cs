using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GiftVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gift");

            migrationBuilder.AddColumn<string>(
                name: "proxy_for_name",
                schema: "sales",
                table: "orders",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proxy_for_phone",
                schema: "sales",
                table: "orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proxy_for_user_id",
                schema: "sales",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_union_officer",
                schema: "iam",
                table: "member_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "gift_settlements",
                schema: "gift",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_from = table.Column<DateOnly>(type: "date", nullable: false),
                    period_to = table.Column<DateOnly>(type: "date", nullable: false),
                    spent = table.Column<long>(type: "bigint", nullable: false),
                    refunded = table.Column<long>(type: "bigint", nullable: false),
                    orders = table.Column<int>(type: "integer", nullable: false),
                    is_paid = table.Column<bool>(type: "boolean", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_by = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gift_settlements", x => x.id);
                    table.ForeignKey(
                        name: "fk_gift_settlements_shops_shop_id",
                        column: x => x.shop_id,
                        principalSchema: "shop",
                        principalTable: "shops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gift_voucher_batches",
                schema: "gift",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    face_value = table.Column<long>(type: "bigint", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    multi_use = table.Column<bool>(type: "boolean", nullable: false),
                    shop_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    notify_sms = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    issued_count = table.Column<int>(type: "integer", nullable: false),
                    issued_value = table.Column<long>(type: "bigint", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoke_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gift_voucher_batches", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "gift_vouchers",
                schema: "gift",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    face_value = table.Column<long>(type: "bigint", nullable: false),
                    balance = table.Column<long>(type: "bigint", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    first_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gift_vouchers", x => x.id);
                    table.CheckConstraint("ck_gift_vouchers_balance", "balance >= 0 AND balance <= face_value");
                    table.ForeignKey(
                        name: "fk_gift_vouchers_gift_voucher_batches_batch_id",
                        column: x => x.batch_id,
                        principalSchema: "gift",
                        principalTable: "gift_voucher_batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gift_vouchers_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "iam",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gift_voucher_transactions",
                schema: "gift",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    placed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gift_voucher_transactions", x => x.id);
                    table.CheckConstraint("ck_gift_tx_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_gift_voucher_transactions_gift_vouchers_voucher_id",
                        column: x => x.voucher_id,
                        principalSchema: "gift",
                        principalTable: "gift_vouchers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_orders_proxy_for_user_id",
                schema: "sales",
                table: "orders",
                column: "proxy_for_user_id",
                filter: "proxy_for_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_gift_settlements_period",
                schema: "gift",
                table: "gift_settlements",
                columns: new[] { "shop_id", "period_from", "period_to" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_gift_batches_code",
                schema: "gift",
                table: "gift_voucher_batches",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gift_voucher_transactions_created_at",
                schema: "gift",
                table: "gift_voucher_transactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_gift_voucher_transactions_order_id",
                schema: "gift",
                table: "gift_voucher_transactions",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_gift_voucher_transactions_shop_id_created_at",
                schema: "gift",
                table: "gift_voucher_transactions",
                columns: new[] { "shop_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_gift_voucher_transactions_voucher_id",
                schema: "gift",
                table: "gift_voucher_transactions",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_gift_vouchers_owner_user_id_status",
                schema: "gift",
                table: "gift_vouchers",
                columns: new[] { "owner_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_gift_vouchers_code",
                schema: "gift",
                table: "gift_vouchers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_gift_vouchers_owner",
                schema: "gift",
                table: "gift_vouchers",
                columns: new[] { "batch_id", "owner_user_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gift_settlements",
                schema: "gift");

            migrationBuilder.DropTable(
                name: "gift_voucher_transactions",
                schema: "gift");

            migrationBuilder.DropTable(
                name: "gift_vouchers",
                schema: "gift");

            migrationBuilder.DropTable(
                name: "gift_voucher_batches",
                schema: "gift");

            migrationBuilder.DropIndex(
                name: "ix_orders_proxy_for_user_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "proxy_for_name",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "proxy_for_phone",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "proxy_for_user_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "is_union_officer",
                schema: "iam",
                table: "member_profiles");
        }
    }
}
