using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GAMABANTU.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Photo",
                schema: "app",
                table: "Messages",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Photo",
                schema: "app",
                table: "Messages");
        }
    }
}
