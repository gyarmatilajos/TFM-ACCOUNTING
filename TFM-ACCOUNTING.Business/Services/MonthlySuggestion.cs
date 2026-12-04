using System.Globalization;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record MonthlySuggestion(ServiceItem Service, Choice Company, Choice Buyer,
    DateOnly Month, DateOnly AvailableFrom, bool Upcoming, int Days, decimal Price, decimal Gross, string Intervals)
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    public int MonthDays => DateTime.DaysInMonth(Month.Year, Month.Month);
    public bool Prorated => Service.Daily == false && Days < MonthDays;
    public string Quantity => Service.Daily == true ? $"{Days} {Service.Unit}" :
        Prorated ? $"{Days}/{MonthDays} {Service.Unit}" : $"1 {Service.Unit}";
    public string Status => Upcoming ? $"Várható: {AvailableFrom:MM.dd.}" :
        Prorated ? "Arányosított" : "Számlázásra vár";
    public string Amount => Gross.ToString("#,0.##", Hu) + " Ft";
    public string Calculation => $"{Price.ToString("#,0.##", Hu)} Ft × {Quantity} = {Amount}";
    public string BuyerName => Buyer.Name.Split(" · ")[0];

    public static MonthlySuggestion[] Build(CatalogData data, DateOnly month, DateOnly today)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var last = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
        var companies = data.Companies.Where(x => x.Active).ToDictionary(x => x.Id);
        var buyers = data.Partners.Where(x => x.Active).ToDictionary(x => x.Id);
        var rows = new List<MonthlySuggestion>();
        foreach (var service in data.Items)
        {
            if (!service.Recurring || !service.IsActive ||
                !companies.TryGetValue(service.CompanyId ?? 0, out var company) ||
                !buyers.TryGetValue(service.PartnerId ?? 0, out var buyer) ||
                service.PriceAt(first) is not decimal price) continue;
            var days = service.ActiveDays(first);
            if (days == 0 || service.MonthlyGross(first) is not decimal gross) continue;
            var intervals = service.Periods!.Where(p => p.Start <= last && (p.End == null || p.End >= first))
                .OrderBy(p => p.Start).Select(p =>
                {
                    var start = p.Start < first ? first : p.Start;
                    var end = p.End is DateOnly stop && stop < last ? stop : last;
                    return $"{start:yyyy.MM.dd.} – {end:MM.dd.}";
                });
            var available = service.SuggestionDate(first);
            rows.Add(new(service, company, buyer, first, available, today < available, days, price, gross,
                string.Join(Environment.NewLine, intervals)));
        }
        return rows.OrderBy(x => x.Upcoming).ThenBy(x => x.Buyer.Name).ThenBy(x => x.Service.Name).ToArray();
    }
}
