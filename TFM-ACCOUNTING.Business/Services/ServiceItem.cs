namespace TFM_ACCOUNTING.Business.Services;

public sealed record Choice(int Id, string Name, bool Active = true);
public sealed record Rate(DateOnly From, decimal Gross);
public sealed record Period(DateOnly Start, DateOnly? End);
public sealed record CatalogData(Choice[] Companies, Choice[] Partners, ServiceItem[] Items);
public sealed record ServiceItem(string Name, bool Recurring = false, int Id = 0, byte[]? Version = null,
    string? Unit = null, string? VatCode = null, decimal? Price = null, bool IsActive = true,
    string? InvoiceName = null, int? CompanyId = null, int? PartnerId = null, bool? Daily = null,
    int? SuggestionDay = null, int? PaymentDays = null, bool? Continuous = null,
    Rate[]? Rates = null, Period[]? Periods = null)
{
    public string InvoiceText => Recurring ? InvoiceName! : Name;
    public string Frequency => Recurring ? "Rendszeres" : "Eseti";
    public string Basis => Recurring ? Daily == true ? "Napidíj" : "Havidíj" : "Kézi mennyiség";
    public decimal? PriceAt(DateOnly day) => Recurring
        ? Rates?.Where(x => x.From <= day).MaxBy(x => x.From)?.Gross : Price;
    public string PriceLabel => PriceAt(DateOnly.FromDateTime(DateTime.Today)) is decimal price
        ? $"{price:#,0.##} Ft" + (Unit is null ? "" : $" / {Unit}") : "–";

    public int ActiveDays(DateOnly month)
    {
        if (!Recurring || !IsActive || Periods is null) return 0;
        var first = new DateOnly(month.Year, month.Month, 1);
        return Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month))
            .Select(first.AddDays).Count(day => Periods.Any(p => p.Start <= day && (p.End is null || day <= p.End)));
    }

    public decimal? MonthlyGross(DateOnly month)
    {
        if (!Recurring || PriceAt(month) is not decimal price) return null;
        var days = ActiveDays(month);
        return Daily == true ? price * days :
            decimal.Round(price * days / DateTime.DaysInMonth(month.Year, month.Month), 2, MidpointRounding.AwayFromZero);
    }

    public DateOnly SuggestionDate(DateOnly month) => new(month.Year, month.Month,
        Math.Min(SuggestionDay ?? 25, DateTime.DaysInMonth(month.Year, month.Month)));

    public bool DueForSuggestion(DateOnly today) => Recurring && IsActive &&
        today >= SuggestionDate(today) &&
        ActiveDays(today) > 0 && PriceAt(today) is not null;

    public string? ValidationError()
    {
        static bool ValidPrice(decimal value) => value > 0 && value < 10000000000000000m && decimal.Round(value, 2) == value;
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 200) return "Adj meg legfeljebb 200 karakteres megnevezést.";
        if (Unit?.Length > 30 || VatCode?.Length > 15) return "Túl hosszú egység vagy áfakód.";
        if (!Recurring)
        {
            if (CompanyId != null || PartnerId != null || InvoiceName != null || Daily != null ||
                SuggestionDay != null || PaymentDays != null || Continuous != null ||
                Rates?.Length > 0 || Periods?.Length > 0) return "Az eseti sablonhoz csak név, díj, egység és áfakód tartozhat.";
            return Price.HasValue && !ValidPrice(Price.Value) ? "Adj meg pozitív díjat legfeljebb két tizedessel." : null;
        }
        if (string.IsNullOrWhiteSpace(InvoiceName) || InvoiceName.Length > 200 || CompanyId is not > 0 || PartnerId is not > 0)
            return "Add meg a számlán szereplő nevet, a vevőt és a saját céget.";
        if (Daily is null || Continuous is null || Price != null || string.IsNullOrWhiteSpace(Unit) || string.IsNullOrWhiteSpace(VatCode))
            return "Válassz elszámolást, mennyiségi egységet és áfakulcsot.";
        if (SuggestionDay is null or < 1 or > 31 || PaymentDays is null or < 0)
            return "Az ajánlás napja 1–31 lehet, a határidő legalább 0 nap.";
        if (Rates is not { Length: > 0 } || Rates.Any(r => r.From.Day != 1 || !ValidPrice(r.Gross)) ||
            Rates.DistinctBy(r => r.From).Count() != Rates.Length)
            return "A Díjtörténet fülön adj meg kezdőhónaponként egy pozitív díjat, legfeljebb két tizedessel.";
        if (Periods is not { Length: > 0 }) return "Adj meg legalább egy aktív időszakot.";
        var ordered = Periods.OrderBy(x => x.Start).ToArray();
        if (ordered[0].Start < Rates.Min(x => x.From)) return "Az első aktív hónapra is szükséges díj.";
        for (var i = 0; i < ordered.Length; i++)
        {
            if (ordered[i].End < ordered[i].Start) return "A zárónap korábbi a kezdőnapnál.";
            if (i > 0 && (ordered[i-1].End is null || ordered[i-1].End >= ordered[i].Start))
                return "Az aktív időszakok átfedik egymást.";
        }
        return null;
    }
}
