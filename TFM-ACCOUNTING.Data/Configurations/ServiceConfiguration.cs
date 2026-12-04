using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Data.Configurations;

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<BillingServiceItem>,
    IEntityTypeConfiguration<ServiceRate>, IEntityTypeConfiguration<ServicePeriod>
{
    public void Configure(EntityTypeBuilder<BillingServiceItem> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.InvoiceName).HasMaxLength(200);
        b.Property(x => x.Unit).HasMaxLength(30);
        b.Property(x => x.VatCode).HasMaxLength(15);
        b.Property(x => x.GrossPrice).HasPrecision(18, 2);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.OwnCompany).WithMany().HasForeignKey(x => x.OwnCompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Rates).WithOne().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Periods).WithOne().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Service_Kind", """
            ([Recurring] = 0 AND OwnCompanyId IS NULL AND PartnerId IS NULL AND InvoiceName IS NULL
             AND SuggestionDay IS NULL AND PaymentDays IS NULL AND Continuous IS NULL AND Daily IS NULL AND (GrossPrice IS NULL OR GrossPrice > 0))
            OR ([Recurring] = 1 AND OwnCompanyId IS NOT NULL AND PartnerId IS NOT NULL
             AND InvoiceName IS NOT NULL AND Daily IS NOT NULL AND [Unit] IS NOT NULL
             AND SuggestionDay IS NOT NULL AND SuggestionDay BETWEEN 1 AND 31
             AND PaymentDays IS NOT NULL AND PaymentDays >= 0 AND Continuous IS NOT NULL AND VatCode IS NOT NULL AND GrossPrice IS NULL)
            """));
    }

    public void Configure(EntityTypeBuilder<ServiceRate> b)
    {
        b.HasKey(x => new { x.ServiceId, x.FromMonth });
        b.Property(x => x.Gross).HasPrecision(18, 2);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.ToTable(t => t.HasCheckConstraint("CK_ServiceRate", "DAY(FromMonth) = 1 AND Gross > 0"));
    }

    public void Configure(EntityTypeBuilder<ServicePeriod> b)
    {
        b.HasKey(x => new { x.ServiceId, x.Start });
        b.Property(x => x.RowVersion).IsRowVersion();
        b.ToTable(t => t.HasCheckConstraint("CK_ServicePeriod", "[End] IS NULL OR [End] >= [Start]"));
    }
}
