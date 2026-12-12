using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GAMABANTU.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MidtransPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckoutId",
                schema: "app",
                table: "Refunds",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextTry",
                schema: "app",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Refusals",
                schema: "app",
                table: "Refunds",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Tries",
                schema: "app",
                table: "Refunds",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BillerCode",
                schema: "app",
                table: "Checkouts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ByMidtrans",
                schema: "app",
                table: "Checkouts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CheckedAt",
                schema: "app",
                table: "Checkouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QrUrl",
                schema: "app",
                table: "Checkouts",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_CheckoutId",
                schema: "app",
                table: "Refunds",
                column: "CheckoutId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Refunds_CheckoutId",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "CheckoutId",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "NextTry",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "Refusals",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "Tries",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "BillerCode",
                schema: "app",
                table: "Checkouts");

            migrationBuilder.DropColumn(
                name: "ByMidtrans",
                schema: "app",
                table: "Checkouts");

            migrationBuilder.DropColumn(
                name: "CheckedAt",
                schema: "app",
                table: "Checkouts");

            migrationBuilder.DropColumn(
                name: "QrUrl",
                schema: "app",
                table: "Checkouts");
        }
    }
}
