using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GAMABANTU.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Support : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SupportNote",
                schema: "app",
                table: "Tasks",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "HandledAt",
                schema: "app",
                table: "Reports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ByHand",
                schema: "app",
                table: "Refunds",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Receipt",
                schema: "app",
                table: "Refunds",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptFile",
                schema: "app",
                table: "Refunds",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SentAt",
                schema: "app",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SentBy",
                schema: "app",
                table: "Refunds",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CardViews",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    ViewerId = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardViews", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardViews_UserId",
                schema: "app",
                table: "CardViews",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardViews",
                schema: "app");

            migrationBuilder.DropColumn(
                name: "SupportNote",
                schema: "app",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "HandledAt",
                schema: "app",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "ByHand",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "Receipt",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReceiptFile",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "SentAt",
                schema: "app",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "SentBy",
                schema: "app",
                table: "Refunds");
        }
    }
}
