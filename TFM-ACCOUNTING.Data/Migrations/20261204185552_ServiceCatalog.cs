using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class ServiceCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BillingServices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SuggestionDay = table.Column<int>(type: "int", nullable: true),
                    PaymentDays = table.Column<int>(type: "int", nullable: true),
                    Continuous = table.Column<bool>(type: "bit", nullable: true),
                    Recurring = table.Column<bool>(type: "bit", nullable: false),
                    InvoiceName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OwnCompanyId = table.Column<int>(type: "int", nullable: true),
                    PartnerId = table.Column<int>(type: "int", nullable: true),
                    Daily = table.Column<bool>(type: "bit", nullable: true),
                    Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    VatCode = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: true),
                    GrossPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingServices", x => x.Id);
                    table.CheckConstraint("CK_Service_Kind", "([Recurring] = 0 AND OwnCompanyId IS NULL AND PartnerId IS NULL AND InvoiceName IS NULL\n AND SuggestionDay IS NULL AND PaymentDays IS NULL AND Continuous IS NULL AND Daily IS NULL AND (GrossPrice IS NULL OR GrossPrice > 0))\nOR ([Recurring] = 1 AND OwnCompanyId IS NOT NULL AND PartnerId IS NOT NULL\n AND InvoiceName IS NOT NULL AND Daily IS NOT NULL AND [Unit] IS NOT NULL\n AND SuggestionDay IS NOT NULL AND SuggestionDay BETWEEN 1 AND 31\n AND PaymentDays IS NOT NULL AND PaymentDays >= 0 AND Continuous IS NOT NULL AND VatCode IS NOT NULL AND GrossPrice IS NULL)");
                    table.ForeignKey(
                        name: "FK_BillingServices_OwnCompanies_OwnCompanyId",
                        column: x => x.OwnCompanyId,
                        principalTable: "OwnCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingServices_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServicePeriod",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateOnly>(type: "date", nullable: false),
                    End = table.Column<DateOnly>(type: "date", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicePeriod", x => new { x.ServiceId, x.Start });
                    table.CheckConstraint("CK_ServicePeriod", "[End] IS NULL OR [End] >= [Start]");
                    table.ForeignKey(
                        name: "FK_ServicePeriod_BillingServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "BillingServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceRate",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    FromMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Gross = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceRate", x => new { x.ServiceId, x.FromMonth });
                    table.CheckConstraint("CK_ServiceRate", "DAY(FromMonth) = 1 AND Gross > 0");
                    table.ForeignKey(
                        name: "FK_ServiceRate_BillingServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "BillingServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BillingServices_OwnCompanyId",
                table: "BillingServices",
                column: "OwnCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingServices_PartnerId",
                table: "BillingServices",
                column: "PartnerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServicePeriod");

            migrationBuilder.DropTable(
                name: "ServiceRate");

            migrationBuilder.DropTable(
                name: "BillingServices");
        }
    }
}
