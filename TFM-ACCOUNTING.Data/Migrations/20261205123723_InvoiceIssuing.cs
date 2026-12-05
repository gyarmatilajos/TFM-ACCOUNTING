using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceIssuing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InvoiceDrafts_OwnCompanyId",
                table: "InvoiceDrafts");

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                table: "InvoiceDrafts",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumber",
                table: "InvoiceDrafts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceXml",
                table: "InvoiceDrafts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PdfPath",
                table: "InvoiceDrafts",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmissionXml",
                table: "InvoiceDrafts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_ExternalId",
                table: "InvoiceDrafts",
                column: "ExternalId",
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_OwnCompanyId_InvoiceNumber",
                table: "InvoiceDrafts",
                columns: new[] { "OwnCompanyId", "InvoiceNumber" },
                unique: true,
                filter: "[InvoiceNumber] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InvoiceDrafts_ExternalId",
                table: "InvoiceDrafts");

            migrationBuilder.DropIndex(
                name: "IX_InvoiceDrafts_OwnCompanyId_InvoiceNumber",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "InvoiceNumber",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "InvoiceXml",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "PdfPath",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "SubmissionXml",
                table: "InvoiceDrafts");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_OwnCompanyId",
                table: "InvoiceDrafts",
                column: "OwnCompanyId");
        }
    }
}
