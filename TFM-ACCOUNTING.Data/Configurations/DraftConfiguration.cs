using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Data.Configurations;

internal sealed class DraftConfiguration : IEntityTypeConfiguration<InvoiceDraft>, IEntityTypeConfiguration<DraftLine>
{
    public void Configure(EntityTypeBuilder<InvoiceDraft> b)
    {
        b.Property(x => x.ExternalId).HasMaxLength(64);
        b.HasIndex(x => x.ExternalId).IsUnique().HasFilter("[ExternalId] IS NOT NULL");
        b.Property(x => x.CorrectionOf).HasMaxLength(100);
        b.Property(x => x.CorrectionGross).HasPrecision(24, 2);
        b.HasIndex(x => x.PreviousInvoiceId).IsUnique().HasFilter("[PreviousInvoiceId] IS NOT NULL");
        b.HasOne<InvoiceDraft>().WithMany().HasForeignKey(x => x.PreviousInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.OriginalNumber).HasMaxLength(100);
        b.Property(x => x.ReversalState).HasMaxLength(16);
        b.Property(x => x.InvoiceNumber).HasMaxLength(100);
        b.Property(x => x.ImportedGross).HasPrecision(24, 2);
        b.Property(x => x.ImportedType).HasMaxLength(32);
        b.HasIndex(x => new { x.OwnCompanyId, x.InvoiceNumber }).IsUnique().HasFilter("[InvoiceNumber] IS NOT NULL");
        b.Property(x => x.PdfPath).HasMaxLength(1000);
        b.HasOne<OwnCompany>().WithMany().HasForeignKey(x => x.OwnCompanyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PaymentMethod>().WithMany().HasForeignKey(x => x.PaymentMethodId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceDraftId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.ToTable(t => t.HasCheckConstraint("CK_DraftPeriod", "PeriodStart <= PeriodEnd"));
    }

    public void Configure(EntityTypeBuilder<DraftLine> b)
    {
        b.HasOne<BillingServiceItem>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ServiceId, x.SourceMonth }).IsUnique().HasFilter("[ServiceId] IS NOT NULL");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.Unit).HasMaxLength(30);
        b.Property(x => x.DefaultVat).HasMaxLength(15);
        b.Property(x => x.VatCode).HasMaxLength(15);
        b.Property(x => x.Quantity).HasPrecision(18, 6);
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.Property(x => x.Net).HasPrecision(20, 2);
        b.Property(x => x.Gross).HasPrecision(20, 2);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<BillingServiceItem>().WithMany().HasForeignKey(x => x.ImportedServiceId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.ImportDecision).HasMaxLength(16);
        b.Property(x => x.ProposedServiceName).HasMaxLength(200);
        b.ToTable(t => t.HasCheckConstraint("CK_DraftLine",
            "DAY(SourceMonth) = 1 AND ((ImportDecision IS NULL AND Quantity > 0 AND Price > 0 AND Gross > 0) OR " +
            "(ImportDecision IS NOT NULL AND ImportDecision IN ('Later','Skip','Create','Link','Excluded') AND ServiceId IS NULL))"));
    }
}
