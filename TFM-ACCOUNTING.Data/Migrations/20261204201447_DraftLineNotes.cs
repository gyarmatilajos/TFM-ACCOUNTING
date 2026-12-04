using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class DraftLineNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "DraftLines",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Notes",
                table: "DraftLines");
        }
    }
}
