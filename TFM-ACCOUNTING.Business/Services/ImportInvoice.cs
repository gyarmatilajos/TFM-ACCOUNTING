using System.Globalization;
using System.Xml.Linq;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Business.OwnCompanies;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record ImportPartner(int Id, string Name, string Tax, bool Active)
{
    public string Label => Tax.StartsWith("BELSO-") ? $"{Name} (#{Id})" : $"{Name} • {Tax}";
}

public sealed record ImportLine(string Name, decimal Quantity, string Unit, decimal UnitPrice,
    string VatCode, decimal Net, decimal Vat, decimal Gross, string Note);

public sealed record ImportInvoice(string Type, string Reference, string Buyer, string Tax, string Address,
    string Payment, DateOnly Issue, DateOnly Performance, DateOnly Due, string Currency,
    decimal Net, decimal Vat, decimal Gross, string Note, ImportLine[] Lines,
    ImportPartner? Partner, string Match)
{
    public string Amount => $"{Gross:N2} {(Currency == "HUF" ? "Ft" : Currency)}";
    public bool NewPartner { get; init; }
    public string PartnerStatus => Partner?.Name ?? Match;

    public static async Task<Response<ImportInvoice>> FetchAsync(string tax, string number, string key,
        ImportPartner[] partners, CancellationToken token)
    {
        var result = await AgentVerification.QueryAsync(tax, number, key, token);
        return result.Data is { } xml ? Parse(xml, partners)
            : Response<ImportInvoice>.Failure(result.ErrorCode!.Value, result.Message!);
    }

    public static Response<ImportInvoice> Parse(XElement xml, ImportPartner[] partners)
    {
        XNamespace ns = "http://www.szamlazz.hu/szamla";
        string Read(XElement? node, string key) => node?.Element(ns + key)?.Value.Trim() ?? "";
        var h = xml.Element(ns + "alap");
        var buyer = xml.Element(ns + "vevo");
        var address = buyer?.Element(ns + "cim");
        var totals = xml.Element(ns + "osszegek")?.Element(ns + "totalossz");
        var invalid = new HashSet<string>();
        decimal Money(XElement? node, string key)
        {
            if (decimal.TryParse(Read(node,key), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var value)) return value;
            invalid.Add(key);
            return 0;
        }
        DateOnly Date(string key)
        {
            if (DateOnly.TryParseExact(Read(h,key), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
            invalid.Add(key);
            return default;
        }
        var lines = xml.Element(ns + "tetelek")?.Elements(ns + "tetel").Select(t =>
            new ImportLine(Read(t,"nev"), Money(t,"mennyiseg"), Read(t,"mennyisegiegyseg"),
                Money(t,"nettoegysegar"), Read(t,"afakulcs"), Money(t,"netto"), Money(t,"afa"),
                Money(t,"brutto"), Read(t,"megjegyzes"))).ToArray() ?? [];
        if (lines.Length == 0 || lines.Any(l => l.Name.Length == 0)) invalid.Add("tételek");
        var currency = Read(h, "devizanem").ToUpperInvariant() switch
        {
            "FT" or "FT." or "HUF" => "HUF",
            var other => other
        };
        if (currency.Length == 0) invalid.Add("pénznem");
        var name = Read(buyer,"nev");
        if (name.Length == 0) invalid.Add("vevő");
        var tax = Read(buyer,"adoszam");
        var normalized = AgentVerification.NormalizeTaxNumber(tax);
        var full = normalized.Length == 11 && normalized.All(char.IsAsciiDigit);
        var matches = full ? partners.Where(p => AgentVerification.NormalizeTaxNumber(p.Tax) == normalized).ToArray() : [];
        var partner = matches is [{ Active: true } single] ? single : null;
        var match = partner != null ? "Adószám alapján azonosítva" :
            !full ? "Partner kiválasztása szükséges" :
            matches.Length == 0 ? "Új partner – importkor létrehozandó" :
            matches.Length > 1 ? "Több egyezés – válassz partnert" : "Inaktív partner – ellenőrizendő";
        var type = Read(h,"tipus") switch
        {
            "SZ" => "Számla", "ES" => "Előlegszámla", "VS" => "Végszámla",
            "HS" => "Helyesbítő", "SS" => "Sztornó", "JS" => "Jóváíró", _ => ""
        };
        if (type.Length == 0) invalid.Add("típus");
        var invoice = new ImportInvoice(type, Read(h,"hivszamlaszam"), name, tax,
            $"{Read(address,"irsz")} {Read(address,"telepules")} {Read(address,"cim")}".Trim(),
            Read(h,"fizmod"), Date("kelt"), Date("telj"), Date("fizh"), currency,
            Money(totals,"netto"), Money(totals,"afa"), Money(totals,"brutto"), Read(h,"megjegyzes"),
            lines, partner, match) { NewPartner = full && matches.Length == 0 };
        return invalid.Count == 0 ? Response<ImportInvoice>.Success(invoice)
            : Response<ImportInvoice>.Failure(ErrorCode.Validation, "Hiányzó vagy hibás adat: " + string.Join(", ", invalid));
    }
}
