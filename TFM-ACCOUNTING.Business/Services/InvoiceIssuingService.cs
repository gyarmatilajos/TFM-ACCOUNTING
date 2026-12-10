using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public sealed partial class InvoiceIssuingService(IDbContextFactory<AccountingDbContext> factory)
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly XNamespace InvoiceNs = "http://www.szamlazz.hu/szamla";

    public async Task<Response<InvoiceDraft>> IssueAsync(InvoiceDraft original, string key, string folder, Action<bool>? waiting = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(key) || !Directory.Exists(folder))
                return Fail("Hiányzik az Agent-kulcs vagy a csatolmányok mappája.");
            await using var db = await factory.CreateDbContextAsync();
            var draft = await db.InvoiceDrafts.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == original.Id);
            if (draft is null) return Fail("A piszkozat már nem található.");
            var company = await db.OwnCompanies.SingleAsync(x => x.Id == draft.OwnCompanyId);
            var buyer = await db.Partners.SingleAsync(x => x.Id == draft.PartnerId);
            var initial = draft.ExternalId == null;
            InvoiceDraft? root = null;
            if (draft.CorrectionOf != null && draft.InvoiceXml == null)
            {
                root = await db.InvoiceDrafts.SingleOrDefaultAsync(x => x.OwnCompanyId == draft.OwnCompanyId &&
                    x.InvoiceNumber == draft.CorrectionOf);
                if (root?.ReversalState != "Correcting" || root.PartnerId != draft.PartnerId ||
                    root.PerformanceDate != draft.PerformanceDate || root.SubmissionXml == null)
                    return Fail("A helyesbítés alapadatai megváltoztak.");
            }
            if (initial)
            {
                if (!draft.RowVersion.SequenceEqual(original.RowVersion)) return Fail("A piszkozat módosult. Frissítsd a listát.");
                if (!company.IsActive || !buyer.IsActive || string.IsNullOrWhiteSpace(buyer.PostalCode) ||
                    string.IsNullOrWhiteSpace(buyer.City) || string.IsNullOrWhiteSpace(buyer.AddressLine))
                    return Fail("Ellenőrizd a cég és a vevő aktív állapotát, valamint a vevő teljes címét.");
                var settings = await db.Set<CompanyInvoiceSettings>().SingleOrDefaultAsync(x => x.OwnCompanyId == company.Id);
                if (settings is null || string.IsNullOrWhiteSpace(settings.Prefix) || string.IsNullOrWhiteSpace(settings.BankName) ||
                    string.IsNullOrWhiteSpace(settings.BankAccount))
                    return Fail("Add meg a saját cég számlaelőtagját és banki adatait.");
                if (draft.IssueDate != DateOnly.FromDateTime(DateTime.Today))
                    return Fail("A számla keltét állítsd a mai napra.");
                var exempt = await db.CompanyVatPeriods.Where(x => x.OwnCompanyId == company.Id &&
                    x.EffectiveFrom <= draft.PerformanceDate).OrderByDescending(x => x.EffectiveFrom)
                    .Select(x => (bool?)x.IsExempt).FirstOrDefaultAsync();
                if (exempt == null || (root == null && draft.Lines.Count == 0)) return Fail("Hiányzik az áfastátusz vagy a tételsor.");
                foreach (var line in draft.Lines)
                {
                    if (line.Quantity <= 0 || line.Gross <= 0 ||
                        line.DefaultVat is not ("27" or "18" or "5" or "0" or "TAM") ||
                        line.VatCode != (exempt.Value ? "AAM" : line.DefaultVat) ||
                        line.Net != DraftService.Net(line.Gross, line.VatCode))
                        return Fail("Az áfastátusz vagy a tételösszegek módosultak. Nyisd meg és mentsd újra a piszkozatot.");
                }
                List<DraftLine>? changes = null;
                if (root != null)
                {
                    var previous = await db.InvoiceDrafts.Include(x => x.Lines).SingleAsync(x => x.Id == draft.PreviousInvoiceId);
                    changes = InvoiceCorrection.Difference(previous, draft);
                    if (changes.Count == 0 || changes.Sum(x => x.Gross) != draft.CorrectionGross)
                        return Fail("Ellenőrizd a helyesbítés összegét.");
                }
                var xml = BuildXml(draft, buyer, settings, await db.PaymentMethods.Where(x => x.Id == draft.PaymentMethodId)
                    .Select(x => x.Name).SingleAsync(), "TFM-" + Guid.NewGuid().ToString("N"), changes);
                if (root != null)
                {
                    XNamespace ns = xml.Name.Namespace;
                    var customer = XElement.Parse(root.SubmissionXml!).Element(ns + "vevo");
                    if (customer == null) return Fail("Az eredeti vevőadatok hiányoznak.");
                    xml.Element(ns + "vevo")!.ReplaceWith(customer);
                    // Keep the buyer snapshot from the original submission.
                }
                draft.ExternalId = xml.Descendants().Single(x => x.Name.LocalName == "szamlaKulsoAzon").Value;
                draft.SubmissionXml = xml.ToString();
                // Commit before the HTTP request. A resumed operation only queries its external ID.
                await db.SaveChangesAsync();
            }

            XElement invoice;
            if (draft.InvoiceXml is null)
            {
                if (initial)
                {
                    var request = XElement.Parse(draft.SubmissionXml!);
                    XNamespace ns = request.Name.Namespace;
                    request.Element(ns + "beallitasok")!.AddFirst(new XElement(ns + "szamlaagentkulcs", key));
                    var issued = await Post(request, "action-xmlagentxmlfile", waiting);
                    if (issued.Descendants().Any(x => x.Name.LocalName == "sikeres" && x.Value == "false"))
                    {
                        // Explicit rejection permits correction. Ambiguous responses keep the external ID.
                        draft.ExternalId = null;
                        draft.SubmissionXml = null;
                        await db.SaveChangesAsync();
                        return Fail("A Számla Agent elutasította a kérést. " + SafeError(issued));
                    }
                }
                XNamespace queryNs = "http://www.szamlazz.hu/xmlszamlaxml";
                invoice = await Post(new XElement(queryNs + "xmlszamlaxml",
                    new XElement(queryNs + "szamlaagentkulcs", key), new XElement(queryNs + "pdf", true),
                    new XElement(queryNs + "szamlaKulsoAzon", draft.ExternalId)), "action-szamla_agent_xml", waiting);
                var issuer = invoice.Element(InvoiceNs + "szallito")?.Element(InvoiceNs + "adoszam")?.Value;
                var number = invoice.Element(InvoiceNs + "alap")?.Element(InvoiceNs + "szamlaszam")?.Value;
                if (invoice.Name != InvoiceNs + "szamla" || string.IsNullOrWhiteSpace(number) ||
                    OwnCompanies.AgentVerification.NormalizeTaxNumber(issuer ?? "") !=
                    OwnCompanies.AgentVerification.NormalizeTaxNumber(company.TaxNumber))
                    return Fail("A kiállítás eredménye még nem igazolható. Használd az Eredmény ellenőrzése műveletet. " + SafeError(invoice));
                draft.InvoiceNumber = number;
                draft.InvoiceXml = invoice.ToString();
                if (root != null) root.ReversalState = "Corrected";
                await db.SaveChangesAsync();
            }
            else invoice = XElement.Parse(draft.InvoiceXml);

            var pdf = invoice.Element(invoice.Name.Namespace + "pdf")?.Value;
            if (string.IsNullOrWhiteSpace(pdf)) return Fail("A számla kiállítva, de a PDF hiányzik. Próbáld újra a PDF mentését.");
            var bytes = Convert.FromBase64String(pdf);
            if (bytes.Length < 5 || Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-")
                return Fail("A visszakapott számlakép érvénytelen.");
            if (draft.PdfPath == null)
            {
                var partnerName = invoice.Element(InvoiceNs + "vevo")?.Element(InvoiceNs + "nev")?.Value ?? buyer.Name;
                draft.PdfPath = Path.Combine("Kimeno-szamlak", company.Id.ToString(CultureInfo.InvariantCulture),
                    draft.PerformanceDate.Year.ToString(CultureInfo.InvariantCulture),
                    FilePart(partnerName, 100) + " - " + FilePart(draft.InvoiceNumber!, 70) + " - " +
                    draft.PerformanceDate.ToString("yyyy MMMM", CultureInfo.GetCultureInfo("hu-HU")) + ".pdf");
                await db.SaveChangesAsync();
            }
            var destination = Path.GetFullPath(Path.Combine(folder, draft.PdfPath));
            if (!destination.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) return Fail("Érvénytelen PDF-útvonal.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, bytes);
                File.Move(temporary, destination, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return Response<InvoiceDraft>.Success(draft, "A számla és a PDF mentése sikerült.");
        }
        catch (DbUpdateConcurrencyException) { return Fail("A műveletet másik kliens végzi. Frissítsd a listát."); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or XmlException or FormatException or
            IOException or UnauthorizedAccessException or Microsoft.Data.SqlClient.SqlException or DbUpdateException)
        {
            return Fail("A művelet megszakadt. Frissítés után ellenőrizd az eredményt. A program a mentett külső azonosítóval folytatja.");
        }
    }

    private static string SafeError(XElement xml) =>
        xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "hibakod") is { } code ? $"Agent hibakód: {code.Value}." : "";

    private static Response<InvoiceDraft> Fail(string message) => Response<InvoiceDraft>.Failure(ErrorCode.Validation, message);

    public static string FilePart(string value, int limit) =>
        new string(value.Select(c => c < 32 || "<>:\"/\\|?*".Contains(c) ? '_' : c).ToArray())
            .Substring(0, Math.Min(value.Length, limit)).Trim().TrimEnd(' ', '.');

    private static async Task<XElement> Post(XElement xml, string action, Action<bool>? waiting)
    {
        waiting?.Invoke(true);
        try { return await SendRequest(xml, action); }
        finally { waiting?.Invoke(false); }
    }

    private static async Task<XElement> SendRequest(XElement xml, string action)
    {
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(xml.ToString(), Encoding.UTF8, "application/xml"), action, "request.xml");
        using var response = await Client.PostAsync("https://www.szamlazz.hu/szamla/", body);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { MaxCharactersInDocument = 50000000 });
        return XElement.Load(reader);
    }

    public static XElement BuildXml(InvoiceDraft draft, Partner buyer, CompanyInvoiceSettings settings, string payment, string externalId, List<DraftLine>? changes = null)
    {
        XNamespace ns = "http://www.szamlazz.hu/xmlszamla";
        XElement E(string name, object? value) => new(ns + name, value);
        string D(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var customer = E("vevo", new object[] { E("nev", buyer.Name), E("irsz", buyer.PostalCode),
            E("telepules", buyer.City), E("cim", buyer.AddressLine), E("email", ""), E("sendEmail", false),
            E("adoszam", buyer.TaxNumber.StartsWith("BELSO", StringComparison.OrdinalIgnoreCase) ? "" : buyer.TaxNumber) });
        customer.Add(E("vevoFokonyv", new object[] { E("folyamatosTelj", draft.Continuous),
            E("elszDatumTol", D(draft.PeriodStart)), E("elszDatumIg", D(draft.PeriodEnd)) }));
        return new XElement(ns + "xmlszamla",
            E("beallitasok", new object[] { E("eszamla", false), E("szamlaLetoltes", true), E("valaszVerzio", 2),
                E("szamlaKulsoAzon", externalId) }),
            E("fejlec", new object[] { E("keltDatum", D(draft.IssueDate)), E("teljesitesDatum", D(draft.PerformanceDate)),
                E("fizetesiHataridoDatum", D(draft.DueDate)), E("fizmod", payment), E("penznem", "HUF"),
                E("szamlaNyelve", "hu"), E("megjegyzes", draft.Notes), E("arfolyamBank", ""), E("arfolyam", 0),
                E("rendelesSzam", ""), E("elolegszamla", false), E("vegszamla", false), E("helyesbitoszamla", draft.CorrectionOf != null),
                E("helyesbitettSzamlaszam", draft.CorrectionOf ?? ""), E("dijbekero", false), E("szallitolevel", false),
                E("szamlaszamElotag", settings.Prefix) }),
            E("elado", new object[] { E("bank", settings.BankName), E("bankszamlaszam", settings.BankAccount),
                E("emailReplyto", ""), E("emailTargy", ""), E("emailSzoveg", "") }), customer,
            BuildLines(draft.CorrectionOf == null ? draft.Lines :
                changes is { Count: > 0 } ? changes : throw new InvalidOperationException("Hiányzó helyesbítő tételek.")));
    }

    private static XElement BuildLines(IEnumerable<DraftLine> lines)
    {
        XNamespace ns = "http://www.szamlazz.hu/xmlszamla";
        XElement E(string name, object? value) => new(ns + name, value);
        return E("tetelek", lines.Select(line => E("tetel", new object[] { E("megnevezes", line.Name),
                E("mennyiseg", line.Quantity), E("mennyisegiEgyseg", line.Unit),
                E("nettoEgysegar", decimal.Round(line.Net / line.Quantity, 6, MidpointRounding.AwayFromZero)),
                E("afakulcs", line.VatCode), E("nettoErtek", line.Net), E("afaErtek", line.Gross-line.Net),
                E("bruttoErtek", line.Gross), E("megjegyzes", line.Notes) })));
    }
}
