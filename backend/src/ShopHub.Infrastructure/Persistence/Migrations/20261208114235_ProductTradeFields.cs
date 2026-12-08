using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductTradeFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "barcode",
                schema: "catalog",
                table: "skus",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                schema: "catalog",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_vietnamese",
                schema: "catalog",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "min_stock",
                schema: "catalog",
                table: "products",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "shelf_item_id",
                schema: "catalog",
                table: "products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "unit_item_id",
                schema: "catalog",
                table: "products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "warranty_months",
                schema: "catalog",
                table: "products",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "warranty_note",
                schema: "catalog",
                table: "products",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_skus_barcode",
                schema: "catalog",
                table: "skus",
                column: "barcode",
                filter: "barcode IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_products_shop_id_code",
                schema: "catalog",
                table: "products",
                columns: new[] { "shop_id", "code" },
                unique: true,
                filter: "code IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_skus_barcode",
                schema: "catalog",
                table: "skus");

            migrationBuilder.DropIndex(
                name: "ix_products_shop_id_code",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "barcode",
                schema: "catalog",
                table: "skus");

            migrationBuilder.DropColumn(
                name: "code",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "is_vietnamese",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "min_stock",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "shelf_item_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "unit_item_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "warranty_months",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "warranty_note",
                schema: "catalog",
                table: "products");
        }
    }
}
