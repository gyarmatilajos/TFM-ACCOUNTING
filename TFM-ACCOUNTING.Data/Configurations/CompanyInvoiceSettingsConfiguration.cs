using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Data.Configurations;

internal sealed class CompanyInvoiceSettingsConfiguration : IEntityTypeConfiguration<CompanyInvoiceSettings>
{
    public void Configure(EntityTypeBuilder<CompanyInvoiceSettings> b)
    {
        b.HasKey(x => x.OwnCompanyId);
        b.HasOne<OwnCompany>().WithOne().HasForeignKey<CompanyInvoiceSettings>(x => x.OwnCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Prefix).HasMaxLength(50);
        b.Property(x => x.BankName).HasMaxLength(100);
        b.Property(x => x.BankAccount).HasMaxLength(50);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
