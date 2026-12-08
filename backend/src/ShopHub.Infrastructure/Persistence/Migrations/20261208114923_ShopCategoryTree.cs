using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShopCategoryTree : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "parent_id",
                schema: "shop",
                table: "shop_categories",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "platform_category_id",
                schema: "shop",
                table: "shop_categories",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_shop_categories_parent_id",
                schema: "shop",
                table: "shop_categories",
                column: "parent_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_shop_categories_parent_id",
                schema: "shop",
                table: "shop_categories");

            migrationBuilder.DropColumn(
                name: "parent_id",
                schema: "shop",
                table: "shop_categories");

            migrationBuilder.DropColumn(
                name: "platform_category_id",
                schema: "shop",
                table: "shop_categories");
        }
    }
}
