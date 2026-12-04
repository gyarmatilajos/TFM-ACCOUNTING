using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Data.Configurations;

internal sealed class CompanyVatPeriodConfiguration : IEntityTypeConfiguration<CompanyVatPeriod>
{
    public void Configure(EntityTypeBuilder<CompanyVatPeriod> builder)
    {
        builder.HasOne<OwnCompany>().WithMany().HasForeignKey(x => x.OwnCompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.OwnCompanyId, x.EffectiveFrom }).IsUnique();
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
