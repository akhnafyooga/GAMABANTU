using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GAMABANTU.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportTaskIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Reports_TaskId",
                table: "Reports",
                column: "TaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reports_TaskId",
                table: "Reports");
        }
    }
}
