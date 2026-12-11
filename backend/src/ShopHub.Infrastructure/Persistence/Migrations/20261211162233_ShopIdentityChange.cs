using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShopIdentityChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "identity_change_reject_reason",
                schema: "shop",
                table: "shop_kyc",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "identity_change_requested_at",
                schema: "shop",
                table: "shop_kyc",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_legal_name",
                schema: "shop",
                table: "shop_kyc",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_tax_code",
                schema: "shop",
                table: "shop_kyc",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "identity_change_reject_reason",
                schema: "shop",
                table: "shop_kyc");

            migrationBuilder.DropColumn(
                name: "identity_change_requested_at",
                schema: "shop",
                table: "shop_kyc");

            migrationBuilder.DropColumn(
                name: "pending_legal_name",
                schema: "shop",
                table: "shop_kyc");

            migrationBuilder.DropColumn(
                name: "pending_tax_code",
                schema: "shop",
                table: "shop_kyc");
        }
    }
}
