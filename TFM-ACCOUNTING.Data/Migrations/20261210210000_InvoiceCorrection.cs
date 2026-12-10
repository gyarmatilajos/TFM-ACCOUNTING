using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TFM_ACCOUNTING.Data.Migrations;

[DbContext(typeof(AccountingDbContext))]
[Migration("20261210210000_InvoiceCorrection")]
public sealed partial class InvoiceCorrection : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.AddColumn<string>("CorrectionOf", "InvoiceDrafts", maxLength: 100, nullable: true);
        m.AddColumn<int>("PreviousInvoiceId", "InvoiceDrafts", nullable: true);
        m.AddColumn<decimal>("CorrectionGross", "InvoiceDrafts", type: "decimal(24,2)", precision: 24, scale: 2, nullable: true);
        m.CreateIndex("IX_InvoiceDrafts_PreviousInvoiceId", "InvoiceDrafts", "PreviousInvoiceId", unique: true, filter: "[PreviousInvoiceId] IS NOT NULL");
        m.AddForeignKey("FK_InvoiceDrafts_InvoiceDrafts_PreviousInvoiceId", "InvoiceDrafts", "PreviousInvoiceId", "InvoiceDrafts", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder m)
    {
        m.Sql("IF EXISTS (SELECT 1 FROM InvoiceDrafts WHERE CorrectionOf IS NOT NULL) THROW 51000, 'Corrections exist', 1;");
        m.DropForeignKey("FK_InvoiceDrafts_InvoiceDrafts_PreviousInvoiceId", "InvoiceDrafts");
        m.DropIndex("IX_InvoiceDrafts_PreviousInvoiceId", "InvoiceDrafts");
        m.DropColumn("PreviousInvoiceId", "InvoiceDrafts");
        m.DropColumn("CorrectionOf", "InvoiceDrafts");
        m.DropColumn("CorrectionGross", "InvoiceDrafts");
    }
}
