using TFM_ACCOUNTING.Business.OwnCompanies;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record ServiceSource(string Number, DateOnly Issue, string Type, ImportLine Line, string Exclusion)
{
    public string Date => Issue.ToString("yyyy.MM.dd.");
    public string Amount => $"{Line.Gross:N2}";
}

public sealed record ServiceOption(string Label, int? ServiceId = null, bool OtherCompany = false);
public sealed record ServiceHistory(int PartnerId, int CompanyId, string Name);

// WPF tracks selected rows by identity. Editing a decision must not change the row's hash code.
public sealed class ServiceProposal : System.ComponentModel.INotifyPropertyChanged
{
    public required string Buyer { get; init; }
    public required string Name { get; init; }
    public required string Currency { get; init; }
    public required ServiceSource[] Sources { get; init; }
    public required ServiceOption[] Options { get; init; }
    public required string Hint { get; init; }
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public required ServiceOption Decision
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new(nameof(Decision))); }
    }
    public required string ProposedName { get; set; }
    public ServiceSource[] Eligible => Sources.Where(x => x.Exclusion.Length == 0).ToArray();
    public int Count => Eligible.DistinctBy(x => x.Number).Count();
    public string Range => Eligible is [var first, ..] ? $"{first.Date} – {Eligible[^1].Date}" : "—";
    public string Price => Eligible.LastOrDefault()?.Line is { Quantity: > 0 } line
        ? $"{line.Gross / line.Quantity:N2} {Currency} / {line.Unit} • áfakód: {line.VatCode}" : "—";
    public string Frequency
    {
        get
        {
            var months = Eligible.Select(x => x.Issue.Year * 12 + x.Issue.Month).Distinct().ToArray();
            return months.Length >= 3 && months[^1] - months[0] + 1 == months.Length && Count == months.Length
                ? "Havonta számlázott" : "Nem megállapítható";
        }
    }
}

public static class ServiceRecognition
{
    public const string Later = "Később", Skip = "Kihagyás", Create = "Új szolgáltatás előkészítése";
    private static string Key(string value) =>
        string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    public static ServiceProposal[] Build(int company, IEnumerable<InvoiceImportRow> input, CatalogData catalog,
        IEnumerable<string> adjustedNumbers, IEnumerable<ServiceHistory>? history = null)
    {
        var previous = (history ?? []).Where(h => h.CompanyId != company)
            .ToLookup(h => (h.PartnerId, Key(h.Name)), h => h.CompanyId);
        var rows = input.Where(r => r.Verified && r.Status == InvoiceImportPreview.New)
            .DistinctBy(r => r.Number, StringComparer.OrdinalIgnoreCase).ToArray();
        var adjusted = adjustedNumbers.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
            if (row.Invoice is { Type: "Sztornó" or "Helyesbítő" or "Jóváíró", Reference.Length: > 0 } inv)
                adjusted.Add(inv.Reference);

        var groups = from row in rows
                     let inv = row.Invoice!
                     let buyer = inv.Partner != null ? $"id:{inv.Partner.Id}" :
                         inv.NewPartner
                         ? "tax:" + AgentVerification.NormalizeTaxNumber(inv.Tax) : "invoice:" + row.Number
                     from line in inv.Lines
                     group new { row.Number, Invoice = inv, Line = line } by
                         (buyer, Name: Key(line.Name), Unit: Key(line.Unit), Currency: Key(inv.Currency));
        var result = new List<ServiceProposal>();
        foreach (var group in groups)
        {
            var first = group.First();
            var partner = first.Invoice.Partner;
            var sources = group.Select(x => new ServiceSource(x.Number, x.Invoice.Issue, x.Invoice.Type, x.Line,
                x.Invoice.Type is "Sztornó" or "Helyesbítő" or "Jóváíró"
                    ? "Korrekció • " + (x.Invoice.Reference.Length == 0 ? "hiányzó hivatkozás" : x.Invoice.Reference) :
                adjusted.Contains(x.Number) ? "Korrigált eredeti – ellenőrizendő" :
                x.Invoice.Type is "Előlegszámla" or "Végszámla" ? "Külön ellenőrizendő" :
                x.Line.Quantity <= 0 || x.Line.Gross <= 0 ? "Nem pozitív tétel" : ""))
                .OrderBy(x => x.Issue).ThenBy(x => x.Number).ToArray();
            var options = new List<ServiceOption> { new(Later), new(Skip) };
            var hint = "Nincs névegyezés";
            if (sources.All(s => s.Exclusion.Length > 0)) hint = "Csak ellenőrzésre";
            else if (group.Key.buyer.StartsWith("invoice:")) hint = "Válassz partnert a számlán";
            else
            {
                options.Add(new(Create));
                var candidates = catalog.Items.Where(s => s.IsActive &&
                    (!s.Recurring || (partner != null && s.PartnerId == partner.Id)))
                    .Select(s => new { Item = s, Exact = Key(s.InvoiceText) == group.Key.Name || Key(s.Name) == group.Key.Name,
                        Other = s.Recurring && s.CompanyId != company })
                    .OrderByDescending(x => x.Exact).ThenBy(x => x.Other).ToArray();
                var matches = candidates.Where(c => c.Exact).ToArray();
                if (matches.Length > 0) hint = $"{matches.Length} névegyezés" +
                    (matches.Any(c => c.Other) ? " • másik cég is érintett" : "");
                foreach (var c in candidates)
                {
                    var item = c.Item;
                    var owner = item.Recurring ? catalog.Companies.FirstOrDefault(x => x.Id == item.CompanyId)?.Name : "Eseti";
                    options.Add(new($"{(c.Exact ? "✓ " : "")}{item.Name} • {owner} (#{item.Id})", item.Id, c.Other));
                }
            }
            if (partner != null)
            {
                var issuers = previous[(partner.Id, group.Key.Name)].Distinct()
                    .Select(id => catalog.Companies.FirstOrDefault(c => c.Id == id)?.Name ?? $"#{id}").ToArray();
                if (issuers.Length > 0) hint += " • Korábbi kibocsátó: " + string.Join(", ", issuers);
            }
            result.Add(new ServiceProposal
            {
                Buyer = partner?.Label ?? $"{first.Invoice.Buyer} {first.Invoice.Tax}",
                Name = first.Line.Name, ProposedName = first.Line.Name, Currency = group.Key.Currency,
                Sources = sources, Hint = hint, Options = options.ToArray(), Decision = options[0]
            });
        }
        return result.OrderBy(p => p.Buyer).ThenBy(p => p.Name).ToArray();
    }
}
