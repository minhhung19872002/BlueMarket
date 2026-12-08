using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SmsMonitor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sms_messages",
                schema: "sys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    purpose = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    content = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    request_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    send_latency_ms = table.Column<int>(type: "integer", nullable: true),
                    delivery_latency_ms = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sms_messages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_otp_codes_created",
                schema: "iam",
                table: "otp_codes",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_otp_codes_ip_created",
                schema: "iam",
                table: "otp_codes",
                columns: new[] { "ip", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sms_messages_phone",
                schema: "sys",
                table: "sms_messages",
                columns: new[] { "phone", "queued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sms_messages_queued",
                schema: "sys",
                table: "sms_messages",
                column: "queued_at");

            migrationBuilder.CreateIndex(
                name: "ix_sms_messages_request",
                schema: "sys",
                table: "sms_messages",
                columns: new[] { "provider", "request_id" },
                filter: "request_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sms_messages",
                schema: "sys");

            migrationBuilder.DropIndex(
                name: "ix_otp_codes_created",
                schema: "iam",
                table: "otp_codes");

            migrationBuilder.DropIndex(
                name: "ix_otp_codes_ip_created",
                schema: "iam",
                table: "otp_codes");
        }
    }
}
