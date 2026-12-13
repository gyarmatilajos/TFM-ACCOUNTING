namespace TFM_ACCOUNTING.Data.Entities;

public sealed class InvoiceDraft : IAuditable
{
    public int Id { get; set; }
    public string? ExternalId { get; set; }
    public string? SubmissionXml { get; set; }
    public string? InvoiceNumber { get; set; }
    public decimal? ImportedGross { get; set; }
    public string? ImportedType { get; set; }
    public string? CorrectionOf { get; set; }
    public int? PreviousInvoiceId { get; set; }
    public decimal? CorrectionGross { get; set; }
    public string? OriginalNumber { get; set; }
    public string? ReversalState { get; set; }
    public string? InvoiceXml { get; set; }
    public string? PdfPath { get; set; }
    public int OwnCompanyId { get; set; }
    public int PartnerId { get; set; }
    public int PaymentMethodId { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly PerformanceDate { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public bool Continuous { get; set; }
    public string? Notes { get; set; }
    public List<DraftLine> Lines { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class DraftLine
{
    // Historical links must not occupy the unique slot for a monthly billing suggestion.
    public int? ImportedServiceId { get; set; }
    public string? ImportDecision { get; set; }
    public string? ProposedServiceName { get; set; }
    public int Id { get; set; }
    public int InvoiceDraftId { get; set; }
    public int? ServiceId { get; set; }
    public DateOnly SourceMonth { get; set; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public string? Notes { get; set; }
    public string Intervals { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public string DefaultVat { get; set; } = "";
    public string VatCode { get; set; } = "";
    public decimal Net { get; set; }
    public decimal Gross { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
