using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TFM_ACCOUNTING.Data.Migrations;

[DbContext(typeof(AccountingDbContext))]
[Migration("20261210193500_InvoiceReversal")]
public sealed partial class InvoiceReversal : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.AddColumn<string>("OriginalNumber", "InvoiceDrafts", maxLength: 100, nullable: true);
        m.AddColumn<string>("ReversalState", "InvoiceDrafts", maxLength: 16, nullable: true);
    }

    protected override void Down(MigrationBuilder m)
    {
        m.Sql("IF EXISTS (SELECT 1 FROM InvoiceDrafts WHERE OriginalNumber IS NOT NULL OR ReversalState IS NOT NULL) THROW 51000, 'Reversal records exist', 1;");
        m.DropColumn("OriginalNumber", "InvoiceDrafts");
        m.DropColumn("ReversalState", "InvoiceDrafts");
    }
}
