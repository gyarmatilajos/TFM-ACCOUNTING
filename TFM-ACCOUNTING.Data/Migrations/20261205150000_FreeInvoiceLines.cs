using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TFM_ACCOUNTING.Data.Migrations;

[DbContext(typeof(AccountingDbContext))]
[Migration("20261205150000_FreeInvoiceLines")]
public sealed partial class FreeInvoiceLines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_DraftLines_ServiceId_SourceMonth", "DraftLines");
        migrationBuilder.AlterColumn<int>("ServiceId", "DraftLines", type: "int", nullable: true,
            oldClrType: typeof(int), oldType: "int");
        migrationBuilder.CreateIndex("IX_DraftLines_ServiceId_SourceMonth", "DraftLines",
            new[] { "ServiceId", "SourceMonth" }, unique: true, filter: "[ServiceId] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM DraftLines WHERE ServiceId IS NULL) THROW 51000, 'Manual invoice lines must be handled before rollback.', 1;");
        migrationBuilder.DropIndex("IX_DraftLines_ServiceId_SourceMonth", "DraftLines");
        migrationBuilder.AlterColumn<int>("ServiceId", "DraftLines", type: "int", nullable: false,
            oldClrType: typeof(int), oldType: "int", oldNullable: true);
        migrationBuilder.CreateIndex("IX_DraftLines_ServiceId_SourceMonth", "DraftLines",
            new[] { "ServiceId", "SourceMonth" }, unique: true);
    }
}
