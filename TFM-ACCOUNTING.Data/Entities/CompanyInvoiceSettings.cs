namespace TFM_ACCOUNTING.Data.Entities;

public sealed class CompanyInvoiceSettings
{
    public int OwnCompanyId { get; set; }
    public string? Prefix { get; set; }
    public string? BankName { get; set; }
    public string? BankAccount { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
