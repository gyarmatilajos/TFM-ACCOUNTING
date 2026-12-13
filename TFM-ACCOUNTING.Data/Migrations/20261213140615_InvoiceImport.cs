using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DraftLine",
                table: "DraftLines");

            migrationBuilder.AddColumn<decimal>(
                name: "ImportedGross",
                table: "InvoiceDrafts",
                type: "decimal(24,2)",
                precision: 24,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportedType",
                table: "InvoiceDrafts",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportDecision",
                table: "DraftLines",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImportedServiceId",
                table: "DraftLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedServiceName",
                table: "DraftLines",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DraftLines_ImportedServiceId",
                table: "DraftLines",
                column: "ImportedServiceId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DraftLine",
                table: "DraftLines",
                sql: "DAY(SourceMonth) = 1 AND ((ImportDecision IS NULL AND Quantity > 0 AND Price > 0 AND Gross > 0) OR (ImportDecision IS NOT NULL AND ImportDecision IN ('Later','Skip','Create','Link','Excluded') AND ServiceId IS NULL))");

            migrationBuilder.AddForeignKey(
                name: "FK_DraftLines_BillingServices_ImportedServiceId",
                table: "DraftLines",
                column: "ImportedServiceId",
                principalTable: "BillingServices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DraftLines_BillingServices_ImportedServiceId",
                table: "DraftLines");

            migrationBuilder.DropIndex(
                name: "IX_DraftLines_ImportedServiceId",
                table: "DraftLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DraftLine",
                table: "DraftLines");

            migrationBuilder.DropColumn(
                name: "ImportedGross",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "ImportedType",
                table: "InvoiceDrafts");

            migrationBuilder.DropColumn(
                name: "ImportDecision",
                table: "DraftLines");

            migrationBuilder.DropColumn(
                name: "ImportedServiceId",
                table: "DraftLines");

            migrationBuilder.DropColumn(
                name: "ProposedServiceName",
                table: "DraftLines");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DraftLine",
                table: "DraftLines",
                sql: "DAY(SourceMonth) = 1 AND Quantity > 0 AND Price > 0 AND Gross > 0");
        }
    }
}
