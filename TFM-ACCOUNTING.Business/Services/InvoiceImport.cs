using System.Data;
using System.Globalization;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.OwnCompanies;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record ImportOutcome(bool Stored, string Message, bool Stop = false, bool Complete = false);

public sealed partial class DraftService
{
    private static readonly XNamespace InvoiceNs = "http://www.szamlazz.hu/szamla";

    public async Task<ImportOutcome> ImportAsync(int companyId, string tax, string key, string folder,
        InvoiceImportRow row, ServiceProposal[] decisions, CancellationToken token)
    {
        if (!row.CanImport && row.Status != InvoiceImportPreview.Known)
            return new(false, "Ellenőrzött HUF-számla és azonosított vevő szükséges.");
        var stored = false;
        try
        {
            await using var db = await factory.CreateDbContextAsync(token);
            var prior = await db.InvoiceDrafts.AsNoTracking()
                .Where(x => x.OwnCompanyId == companyId && x.InvoiceNumber == row.Number)
                .Select(x => new { x.Id, x.PdfPath }).SingleOrDefaultAsync(token);
            if (prior == null && !row.CanImport) return new(false, "Frissítsd az előnézetet.");
            stored = prior != null;
            if (prior?.PdfPath is string saved && await Task.Run(() => File.Exists(Destination(folder, saved)), token))
                return new(true, "Már nyilvántartott", Complete: true);
            var result = await AgentVerification.QueryAsync(tax, row.Number, key, token, true);
            if (result.Data is not { } xml)
                return new(stored, result.Message!, result.ErrorCode == Common.ErrorCode.StorageUnavailable);
            var pdf = xml.Element(InvoiceNs + "pdf");
            if (pdf == null) return new(stored, "A válasz nem tartalmaz számlaképet.");
            var bytes = Convert.FromBase64String(pdf.Value);
            if (!bytes.AsSpan().StartsWith("%PDF-"u8)) return new(stored, "Érvénytelen PDF.");
            pdf.Remove();
            if (prior == null && !MatchesPreview(xml, row.Invoice!))
                return new(false, "A számlaadatok eltérnek az előnézettől. Ellenőrizd újra.");
            var relative = prior?.PdfPath ?? PdfName(companyId, row.Number, xml);
            var path = Destination(folder, relative);
            var strategy = db.Database.CreateExecutionStrategy();
            var outcome = await strategy.ExecuteAsync(async () =>
            {
                await using var context = await factory.CreateDbContextAsync(token);
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
                var company = await context.OwnCompanies.SingleAsync(x => x.Id == companyId, token);
                var prefix = (await context.Set<CompanyInvoiceSettings>().Where(x => x.OwnCompanyId == companyId)
                    .Select(x => x.Prefix).SingleOrDefaultAsync(token))?.Trim().TrimEnd('-');
                var parts = row.Number.Split('-');
                if (AgentVerification.NormalizeTaxNumber(company.TaxNumber) != tax || string.IsNullOrEmpty(prefix) ||
                    parts.Length < 3 || !string.Equals(string.Join("-", parts[..^2]), prefix, StringComparison.OrdinalIgnoreCase))
                    return new ImportOutcome(false, "Megváltozott a cég adószáma vagy előtagja.");
                var existing = await context.InvoiceDrafts.SingleOrDefaultAsync(x =>
                    x.OwnCompanyId == companyId && x.InvoiceNumber == row.Number, token);
                if (existing != null)
                {
                    if (existing.PdfPath != null && existing.PdfPath != relative)
                        return new ImportOutcome(false, "Másik kliens módosította a PDF útvonalát. Frissítsd a listát.");
                }
                else
                {
                    if (prior != null) return new ImportOutcome(false, "Frissítsd a számlalistát.");
                    var inv = row.Invoice!;
                    var buyer = await ResolveBuyer(context, inv, xml, token);
                    if (buyer == null) return new ImportOutcome(false, "A partner nem egyértelmű vagy inaktív. Válassz partnert.");
                    var draft = MapImport(companyId, buyer.Id, row, xml, decisions);
                    foreach (var id in draft.Lines.Select(x => x.ImportedServiceId).OfType<int>().Distinct())
                        if (!await context.BillingServices.AnyAsync(x => x.Id == id && x.IsActive &&
                            (!x.Recurring || x.PartnerId == buyer.Id), token))
                            return new ImportOutcome(false, "A szolgáltatás megváltozott. Ellenőrizd a hozzárendelést.");
                    await LinkCorrections(context, draft, token);
                    context.InvoiceDrafts.Add(draft);
                }
                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return new ImportOutcome(true, existing == null ? "Importálva" : "PDF pótolva");
            });
            if (!outcome.Stored) return outcome;
            stored = true;
            // Finish this file even when the user stops the batch after the database commit.
            await Task.Run(() => WritePdf(path, bytes));
            // Publish the path only after the PDF is in place. A retry can reuse identical bytes.
            if (prior?.PdfPath == null)
            {
                var savedInvoice = await db.InvoiceDrafts.SingleAsync(x =>
                    x.OwnCompanyId == companyId && x.InvoiceNumber == row.Number);
                if (savedInvoice.PdfPath != null && savedInvoice.PdfPath != relative)
                    return new(true, "A PDF útvonala időközben változott. Frissítsd a listát.");
                savedInvoice.PdfPath = relative;
                await db.SaveChangesAsync();
            }
            return outcome with { Complete = true };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return new(stored, stored ? "Számla rögzítve, a PDF mentése sikertelen. Próbáld újra." :
                "Hibás számlakép vagy mentési útvonal.");
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException or
            Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException)
        {
            return new(stored, stored ? "Számla rögzítve, a PDF útvonalát nem sikerült menteni. Próbáld újra." :
                "Adatbázishiba. Ellenőrizd az adatokat és a kapcsolatot, majd próbáld újra.");
        }
    }

    internal static bool MatchesPreview(XElement xml, ImportInvoice inv)
    {
        var fresh = ImportInvoice.Parse(xml, []).Data;
        return fresh != null && fresh.Lines.SequenceEqual(inv.Lines) &&
            (fresh with { Lines = inv.Lines, Partner = inv.Partner, Match = inv.Match, NewPartner = inv.NewPartner }) == inv;
    }

    private static async Task<Partner?> ResolveBuyer(AccountingDbContext db, ImportInvoice inv, XElement xml, CancellationToken token)
    {
        var tax = AgentVerification.NormalizeTaxNumber(inv.Tax);
        if (inv.Partner is { } selected)
        {
            var match = await db.Partners.SingleOrDefaultAsync(p => p.Id == selected.Id && p.IsActive, token);
            return match?.TaxNumber == selected.Tax ? match : null;
        }
        if (!inv.NewPartner || tax.Length != 11 || !tax.All(char.IsAsciiDigit)) return null;
        var matches = await db.Partners.Where(p => p.TaxNumber.Replace("-", "").Replace(" ", "") == tax)
            .Take(2).ToListAsync(token);
        if (matches.Count > 0) return matches is [{ IsActive: true } one] ? one : null;
        if (await db.Partners.AnyAsync(p => p.Name == inv.Buyer, token)) return null;
        var address = xml.Element(InvoiceNs + "vevo")?.Element(InvoiceNs + "cim");
        var buyer = new Partner
        {
            Name = inv.Buyer, TaxNumber = $"{tax[..8]}-{tax[8]}-{tax[9..]}", PartnerTypeId = 1,
            PostalCode = address?.Element(InvoiceNs + "irsz")?.Value,
            City = address?.Element(InvoiceNs + "telepules")?.Value,
            AddressLine = address?.Element(InvoiceNs + "cim")?.Value
        };
        db.Partners.Add(buyer);
        await db.SaveChangesAsync(token);
        return buyer;
    }

    internal static InvoiceDraft MapImport(int companyId, int buyerId, InvoiceImportRow row, XElement xml,
        ServiceProposal[] decisions)
    {
        var inv = row.Invoice!;
        var month = new DateOnly(inv.Performance.Year, inv.Performance.Month, 1);
        var reference = string.IsNullOrWhiteSpace(inv.Reference) ? null : inv.Reference;
        var draft = new InvoiceDraft
        {
            OwnCompanyId = companyId, PartnerId = buyerId, InvoiceNumber = row.Number, ImportedType = inv.Type,
            ImportedGross = inv.Gross, IssueDate = inv.Issue, PerformanceDate = inv.Performance, DueDate = inv.Due,
            PeriodStart = inv.Performance, PeriodEnd = inv.Performance, Notes = inv.Note,
            PaymentMethodId = inv.Payment.ToLowerInvariant() switch
            {
                "átutalás" or "transfer" or "bank_transfer" => 1, "készpénz" or "cash" => 2,
                "bankkártya" or "credit_card" or "card" => 3, "csoportos beszedés" or "direct_debit" => 4, _ => 5
            },
            OriginalNumber = inv.Type == "Sztornó" ? reference : null,
            CorrectionOf = inv.Type is "Helyesbítő" or "Jóváíró" ? reference : null,
            InvoiceXml = xml.ToString(SaveOptions.DisableFormatting)
        };
        foreach (var line in inv.Lines)
        {
            var proposal = decisions.FirstOrDefault(p => p.Sources.Any(s =>
                s.Number == row.Number && ReferenceEquals(s.Line, line)));
            var decision = proposal?.Decision;
            var excluded = proposal?.Sources.Any(s => ReferenceEquals(s.Line, line) && s.Exclusion.Length > 0) == true;
            var action = excluded ? "Excluded" : decision?.ServiceId != null ? "Link" : decision?.Label switch
            {
                ServiceRecognition.Create => "Create", ServiceRecognition.Skip => "Skip", _ => "Later"
            };
            draft.Lines.Add(new DraftLine
            {
                SourceMonth = month, Name = line.Name, Unit = line.Unit, Quantity = line.Quantity, Net = line.Net,
                Gross = line.Gross, Price = line.Quantity == 0 ? 0 : decimal.Round(line.Gross / line.Quantity, 2),
                DefaultVat = line.VatCode, VatCode = line.VatCode, Notes = line.Note, ImportDecision = action,
                ImportedServiceId = action == "Link" ? decision!.ServiceId : null,
                ProposedServiceName = action == "Create" ? proposal!.ProposedName : null
            });
        }
        return draft;
    }

    private static async Task LinkCorrections(AccountingDbContext db, InvoiceDraft draft, CancellationToken token)
    {
        var invoices = db.InvoiceDrafts.Where(x => x.OwnCompanyId == draft.OwnCompanyId && x.InvoiceNumber != null);
        if ((draft.OriginalNumber ?? draft.CorrectionOf) is string number)
        {
            var original = await invoices.SingleOrDefaultAsync(x => x.InvoiceNumber == number, token);
            if (original != null && original.ReversalState is null or "Corrected")
                original.ReversalState = draft.OriginalNumber != null ? "Done" : "Corrected";
        }
        if (await invoices.AnyAsync(x => x.OriginalNumber == draft.InvoiceNumber, token)) draft.ReversalState = "Done";
        else if (await invoices.AnyAsync(x => x.CorrectionOf == draft.InvoiceNumber, token)) draft.ReversalState = "Corrected";
    }

    private static string PdfName(int id, string number, XElement xml)
    {
        var name = xml.Element(InvoiceNs + "vevo")?.Element(InvoiceNs + "nev")?.Value ?? "";
        var date = DateOnly.ParseExact(xml.Element(InvoiceNs + "alap")!.Element(InvoiceNs + "telj")?.Value ?? "",
            "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Path.Combine("Kimeno-szamlak", id.ToString(), date.Year.ToString(),
            InvoiceIssuingService.FilePart(name,100) + " - " + InvoiceIssuingService.FilePart(number,70) + " - " +
            date.ToString("yyyy MMMM", CultureInfo.GetCultureInfo("hu-HU")) + ".pdf");
    }

    private static string Destination(string folder, string relative)
    {
        var path = Path.GetFullPath(Path.Combine(folder, relative));
        var local = Path.GetRelativePath(folder, path);
        if (Path.IsPathRooted(relative) || Path.IsPathRooted(local) || local is "." or ".." ||
            local.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new IOException();
        return path;
    }

    internal static async Task WritePdf(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
        {
            if (!(await File.ReadAllBytesAsync(path)).SequenceEqual(bytes)) throw new IOException();
            return;
        }
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes);
            File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
