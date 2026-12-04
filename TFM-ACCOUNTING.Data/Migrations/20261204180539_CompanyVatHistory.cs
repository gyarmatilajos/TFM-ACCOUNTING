using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TFM_ACCOUNTING.Data.Migrations
{
    /// <inheritdoc />
    public partial class CompanyVatHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompanyVatPeriods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnCompanyId = table.Column<int>(type: "int", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    IsExempt = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyVatPeriods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CompanyVatPeriods_OwnCompanies_OwnCompanyId",
                        column: x => x.OwnCompanyId,
                        principalTable: "OwnCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyVatPeriods_OwnCompanyId_EffectiveFrom",
                table: "CompanyVatPeriods",
                columns: new[] { "OwnCompanyId", "EffectiveFrom" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompanyVatPeriods");
        }
    }
}
