namespace TFM_ACCOUNTING.Data.Entities;

public sealed class CompanyVatPeriod : IAuditable
{
    public int Id { get; set; }
    public int OwnCompanyId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public bool IsExempt { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
