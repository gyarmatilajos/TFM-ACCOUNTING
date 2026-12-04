using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutgoingDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InvoiceDrafts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnCompanyId = table.Column<int>(type: "int", nullable: false),
                    PartnerId = table.Column<int>(type: "int", nullable: false),
                    PaymentMethodId = table.Column<int>(type: "int", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PerformanceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Continuous = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceDrafts", x => x.Id);
                    table.CheckConstraint("CK_DraftPeriod", "PeriodStart <= PeriodEnd");
                    table.ForeignKey(
                        name: "FK_InvoiceDrafts_OwnCompanies_OwnCompanyId",
                        column: x => x.OwnCompanyId,
                        principalTable: "OwnCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvoiceDrafts_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvoiceDrafts_PaymentMethods_PaymentMethodId",
                        column: x => x.PaymentMethodId,
                        principalTable: "PaymentMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DraftLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InvoiceDraftId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    SourceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Intervals = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DefaultVat = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    VatCode = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    Net = table.Column<decimal>(type: "decimal(20,2)", precision: 20, scale: 2, nullable: false),
                    Gross = table.Column<decimal>(type: "decimal(20,2)", precision: 20, scale: 2, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DraftLines", x => x.Id);
                    table.CheckConstraint("CK_DraftLine", "DAY(SourceMonth) = 1 AND Quantity > 0 AND Price > 0 AND Gross > 0");
                    table.ForeignKey(
                        name: "FK_DraftLines_BillingServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "BillingServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DraftLines_InvoiceDrafts_InvoiceDraftId",
                        column: x => x.InvoiceDraftId,
                        principalTable: "InvoiceDrafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DraftLines_InvoiceDraftId",
                table: "DraftLines",
                column: "InvoiceDraftId");

            migrationBuilder.CreateIndex(
                name: "IX_DraftLines_ServiceId_SourceMonth",
                table: "DraftLines",
                columns: new[] { "ServiceId", "SourceMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_OwnCompanyId",
                table: "InvoiceDrafts",
                column: "OwnCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_PartnerId",
                table: "InvoiceDrafts",
                column: "PartnerId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceDrafts_PaymentMethodId",
                table: "InvoiceDrafts",
                column: "PaymentMethodId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DraftLines");

            migrationBuilder.DropTable(
                name: "InvoiceDrafts");
        }
    }
}
