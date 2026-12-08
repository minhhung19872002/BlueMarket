using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VoucherTargets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "target_province_codes",
                schema: "promo",
                table: "vouchers",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<Guid>>(
                name: "target_tier_ids",
                schema: "promo",
                table: "vouchers",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<Guid>>(
                name: "target_union_ids",
                schema: "promo",
                table: "vouchers",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "target_province_codes",
                schema: "promo",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "target_tier_ids",
                schema: "promo",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "target_union_ids",
                schema: "promo",
                table: "vouchers");
        }
    }
}
