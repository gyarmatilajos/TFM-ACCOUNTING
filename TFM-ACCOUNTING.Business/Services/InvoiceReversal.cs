using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public sealed partial class InvoiceIssuingService
{
    public async Task<Response<InvoiceDraft>> ReverseAsync(InvoiceDraft selected, string key, string folder,
        string reason, bool release, Action<bool>? waiting = null)
    {
        const string uncertain = "A sztornó eredménye bizonytalan. Ellenőrizd a Számlázz.hu felületén. Újraküldés zárolva.";
        try
        {
            if (string.IsNullOrWhiteSpace(key) || !Directory.Exists(folder) || reason.Length > 2000)
                return Fail("Ellenőrizd a kulcsot, a mentési mappát és az indokot.");
            await using var db = await factory.CreateDbContextAsync();
            var d = await db.InvoiceDrafts.Include(x => x.Lines).SingleAsync(x => x.Id == selected.Id);
            if (d.CorrectionOf != null || d.OriginalNumber != null || d.ReversalState != null || d.InvoiceNumber == null ||
                d.ExternalId == null || !d.RowVersion.SequenceEqual(selected.RowVersion))
                return Fail("A számla nem sztornózható. Frissítsd a listát.");

            var seller = await db.OwnCompanies.SingleAsync(x => x.Id == d.OwnCompanyId);
            XNamespace q = "http://www.szamlazz.hu/xmlszamlaxml";
            var check = await Post(new XElement(q + "xmlszamlaxml", new XElement(q + "szamlaagentkulcs", key),
                new XElement(q + "pdf", false), new XElement(q + "szamlaKulsoAzon", d.ExternalId)), "action-szamla_agent_xml", waiting);
            var tax = check.Element(InvoiceNs + "szallito")?.Element(InvoiceNs + "adoszam")?.Value;
            if (string.IsNullOrWhiteSpace(tax) || OwnCompanies.AgentVerification.NormalizeTaxNumber(tax) !=
                OwnCompanies.AgentVerification.NormalizeTaxNumber(seller.TaxNumber) ||
                check.Element(InvoiceNs + "alap")?.Element(InvoiceNs + "szamlaszam")?.Value != d.InvoiceNumber)
                return Fail("A számla és a kiállító egyezése nem igazolható. Nem indult sztornózás.");

            XNamespace n = "http://www.szamlazz.hu/xmlszamlast";
            var today = DateTime.Today;
            var request = new XElement(n + "xmlszamlast",
                new XElement(n + "beallitasok", new XElement(n + "eszamla", false),
                    new XElement(n + "szamlaLetoltes", true), new XElement(n + "valaszVerzio", 2)),
                new XElement(n + "fejlec", new XElement(n + "szamlaszam", d.InvoiceNumber),
                    new XElement(n + "keltDatum", today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
                    string.IsNullOrWhiteSpace(reason) ? null : new XElement(n + "megjegyzes", reason.Trim()),
                    new XElement(n + "tipus", "SS")));
            var submission = request.ToString();
            request.Element(n + "beallitasok")!.AddFirst(new XElement(n + "szamlaagentkulcs", key));
            d.ReversalState = release ? "PendingRelease" : "Pending";
            await db.SaveChangesAsync();

            var reply = await Post(request, "action-szamla_agent_st", waiting);
            XNamespace r = "http://www.szamlazz.hu/xmlszamlavalasz";
            if (reply.Name != r + "xmlszamlavalasz") return Fail(uncertain);
            var success = reply.Element(r + "sikeres")?.Value;
            if (success == "false")
            {
                d.ReversalState = null;
                await db.SaveChangesAsync();
                return Fail("Az Agent elutasította a sztornózást. " + SafeError(reply));
            }
            var number = reply.Element(r + "szamlaszam")?.Value;
            if (success != "true" || string.IsNullOrWhiteSpace(number) || number == d.InvoiceNumber) return Fail(uncertain);

            // DraftLine stores positive magnitudes. Reversal direction belongs to the document.
            var reversal = new InvoiceDraft
            {
                InvoiceNumber = number, OriginalNumber = d.InvoiceNumber, ExternalId = "ST-" + Guid.NewGuid().ToString("N"),
                SubmissionXml = submission, InvoiceXml = reply.ToString(), Notes = reason.Trim(),
                OwnCompanyId = d.OwnCompanyId, PartnerId = d.PartnerId, PaymentMethodId = d.PaymentMethodId,
                IssueDate = DateOnly.FromDateTime(today), PerformanceDate = d.PerformanceDate, DueDate = d.DueDate,
                PeriodStart = d.PeriodStart, PeriodEnd = d.PeriodEnd, Continuous = d.Continuous,
                Lines = d.Lines.Select(l => new DraftLine { SourceMonth = l.SourceMonth, Name = l.Name,
                    Unit = l.Unit, Quantity = l.Quantity, Price = l.Price, Net = l.Net, Gross = l.Gross,
                    Notes = l.Notes, Intervals = l.Intervals, DefaultVat = l.DefaultVat, VatCode = l.VatCode }).ToList()
            };
            if (release) foreach (var line in d.Lines) line.ServiceId = null;
            d.ReversalState = "Done";
            db.InvoiceDrafts.Add(reversal);
            await db.SaveChangesAsync();
            var pdf = await IssueAsync(reversal, key, folder);
            return Response<InvoiceDraft>.Success(reversal, $"Sztornószámla elkészült ({number}). " +
                (pdf.IsSuccess ? "PDF mentve." : "PDF mentése sikertelen. Használd a PDF pótlása gombot."));
        }
        catch (DbUpdateConcurrencyException) { return Fail("A számla módosult. Frissítsd a listát."); }
        catch (Exception) { return Fail("A művelet megszakadt. Frissítsd a listát és ellenőrizd a Számlázz.hu felületét."); }
    }
}
