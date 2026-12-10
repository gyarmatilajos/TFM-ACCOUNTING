using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public static class InvoiceCorrection
{
    public static InvoiceDraft Start(InvoiceDraft root, IEnumerable<InvoiceDraft> all, DateOnly today)
    {
        if (root.InvoiceNumber == null || root.OriginalNumber != null || root.CorrectionOf != null ||
            root.ReversalState is not (null or "Corrected"))
            throw new InvalidOperationException("A számla nem helyesbíthető.");
        var previous = all.Where(d => d.OwnCompanyId == root.OwnCompanyId && d.CorrectionOf == root.InvoiceNumber &&
            d.InvoiceNumber != null).MaxBy(d => d.Id) ?? root;
        return new InvoiceDraft
        {
            CorrectionOf = root.InvoiceNumber, PreviousInvoiceId = previous.Id,
            OwnCompanyId = root.OwnCompanyId, PartnerId = root.PartnerId, PaymentMethodId = root.PaymentMethodId,
            IssueDate = today, DueDate = today.AddDays(8), PerformanceDate = root.PerformanceDate,
            Continuous = root.Continuous, PeriodStart = root.PeriodStart, PeriodEnd = root.PeriodEnd,
            Notes = previous.Notes, Lines = previous.Lines.Select(l => new DraftLine {
                Name = l.Name, Unit = l.Unit, Quantity = l.Quantity, Price = l.Price, DefaultVat = l.DefaultVat,
                Notes = l.Notes, SourceMonth = l.SourceMonth, VatCode = l.VatCode, Gross = l.Gross, Net = l.Net
            }).ToList()
        };
    }

    // Only the signed differences go to the Agent. Saved rows remain the complete final state.
    public static List<DraftLine> Difference(InvoiceDraft before, InvoiceDraft after)
    {
        static bool Same(DraftLine a, DraftLine b) => a.Name == b.Name && a.Unit == b.Unit &&
            a.Price == b.Price && a.VatCode == b.VatCode && (a.Notes ?? "") == (b.Notes ?? "");
        static DraftLine Delta(DraftLine line, decimal quantity, decimal gross, decimal net) => new()
        {
            Name = line.Name, Unit = line.Unit, Notes = line.Notes, Quantity = quantity, Price = line.Price,
            VatCode = line.VatCode, DefaultVat = line.DefaultVat, Gross = gross, Net = net
        };
        var old = before.Lines.ToList();
        var current = after.Lines.ToList();
        var result = new List<DraftLine>();
        foreach (var line in current.ToArray())
        {
            var match = old.FirstOrDefault(x => Same(x, line) && x.Quantity == line.Quantity);
            if (match == null) continue;
            old.Remove(match);
            current.Remove(line);
        }
        foreach (var line in old)
        {
            var next = current.FirstOrDefault(x => Same(x, line));
            if (next != null && next.Net != line.Net && next.Gross != line.Gross &&
                decimal.Round((next.Quantity - line.Quantity) * line.Price, 2, MidpointRounding.AwayFromZero) == next.Gross - line.Gross &&
                DraftService.Net(next.Gross - line.Gross, line.VatCode) == next.Net - line.Net)
            {
                result.Add(Delta(line, next.Quantity - line.Quantity, next.Gross - line.Gross, next.Net - line.Net));
                current.Remove(next);
            }
            else result.Add(Delta(line, -line.Quantity, -line.Gross, -line.Net));
        }
        result.AddRange(current);
        return result;
    }
}
