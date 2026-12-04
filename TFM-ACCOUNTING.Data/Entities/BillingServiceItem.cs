namespace TFM_ACCOUNTING.Data.Entities;

public sealed class BillingServiceItem : IAuditable
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int? SuggestionDay { get; set; }
    public int? PaymentDays { get; set; }
    public bool? Continuous { get; set; }
    public bool Recurring { get; set; }
    public string? InvoiceName { get; set; }
    public int? OwnCompanyId { get; set; }
    public OwnCompany? OwnCompany { get; set; }
    public int? PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public bool? Daily { get; set; }
    public string? Unit { get; set; }
    public string? VatCode { get; set; }
    public decimal? GrossPrice { get; set; }
    public List<ServiceRate> Rates { get; } = [];
    public List<ServicePeriod> Periods { get; } = [];
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class ServiceRate
{
    public int ServiceId { get; set; }
    public DateOnly FromMonth { get; set; }
    public decimal Gross { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class ServicePeriod
{
    public int ServiceId { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly? End { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
