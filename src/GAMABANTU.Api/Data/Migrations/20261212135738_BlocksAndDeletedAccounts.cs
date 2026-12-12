using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GAMABANTU.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BlocksAndDeletedAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                schema: "app",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Blocks",
                schema: "app",
                columns: table => new
                {
                    ById = table.Column<string>(type: "character varying(64)", nullable: false),
                    PersonId = table.Column<string>(type: "character varying(64)", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Blocks", x => new { x.ById, x.PersonId });
                    table.ForeignKey(
                        name: "FK_Blocks_Users_ById",
                        column: x => x.ById,
                        principalSchema: "app",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Blocks_Users_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "app",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Blocks_PersonId",
                schema: "app",
                table: "Blocks",
                column: "PersonId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Blocks",
                schema: "app");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                schema: "app",
                table: "Users");
        }
    }
}
