using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public sealed partial class ServiceCatalog(IDbContextFactory<AccountingDbContext> factory)
{
    public Task<Response<CatalogData>> LoadAsync() => RunAsync(async db =>
    {
        var companies = await db.OwnCompanies.OrderBy(x => x.Name)
            .Select(x => new Choice(x.Id, x.Name, x.IsActive)).ToArrayAsync();
        var partners = await db.Partners.OrderBy(x => x.Name)
            .Select(x => new Choice(x.Id, x.Name + " · " + x.TaxNumber, x.IsActive)).ToArrayAsync();
        var items = await db.BillingServices.AsNoTracking().Include(x => x.Rates).Include(x => x.Periods)
            .AsSplitQuery().OrderBy(x => x.Name).ThenBy(x => x.Id).ToArrayAsync();
        return Response<CatalogData>.Success(new(companies, partners, items.Select(Map).ToArray()));
    });

    internal static ServiceItem Map(BillingServiceItem x) => new(x.Name, x.Recurring, x.Id, x.RowVersion,
        x.Unit, x.VatCode, x.GrossPrice, x.IsActive, x.InvoiceName, x.OwnCompanyId, x.PartnerId, x.Daily,
        x.SuggestionDay, x.PaymentDays, x.Continuous,
        x.Rates.OrderByDescending(r => r.FromMonth).Select(r => new Rate(r.FromMonth, r.Gross)).ToArray(),
        x.Periods.OrderBy(p => p.Start).Select(p => new Period(p.Start, p.End)).ToArray());

    public Task<Response<ServiceItem>> SaveAsync(ServiceItem item) =>
        RunAsync(db => SaveCoreAsync(db, item));

    private static async Task<Response<ServiceItem>> SaveCoreAsync(AccountingDbContext db, ServiceItem item)
    {
        if (item.ValidationError() is string error) return Response<ServiceItem>.Failure(ErrorCode.Validation, error);
        BillingServiceItem row;
        if (item.Id == 0)
        {
            row = new BillingServiceItem { Recurring = item.Recurring };
            db.Add(row);
        }
        else
        {
            var existing = await db.BillingServices.Include(x => x.Rates).Include(x => x.Periods)
                .AsSplitQuery().SingleOrDefaultAsync(x => x.Id == item.Id);
            if (existing is null || item.Version is null || !existing.RowVersion.SequenceEqual(item.Version))
                return Conflict<ServiceItem>();
            if (existing.Recurring != item.Recurring)
                return Response<ServiceItem>.Failure(ErrorCode.Validation, "A mentett szolgáltatás jellege nem módosítható.");
            row = existing;
            // History-only edits must advance the version of the whole service.
            db.Entry(row).Property(x => x.UpdatedAtUtc).IsModified = true;
        }
        if (item.Recurring)
        {
            if (!await db.OwnCompanies.AnyAsync(c => c.Id == item.CompanyId && (c.IsActive || c.Id == row.OwnCompanyId)) ||
                !await db.Partners.AnyAsync(p => p.Id == item.PartnerId && (p.IsActive || p.Id == row.PartnerId)))
                return Response<ServiceItem>.Failure(ErrorCode.Validation, "Válassz elérhető céget és vevőt.");
        }
        row.Name = item.Name.Trim();
        row.InvoiceName = item.InvoiceName?.Trim();
        row.OwnCompanyId = item.CompanyId;
        row.PartnerId = item.PartnerId;
        row.Daily = item.Daily;
        row.IsActive = item.IsActive;
        row.Unit = item.Unit?.Trim();
        row.VatCode = item.VatCode?.Trim();
        row.GrossPrice = item.Price;
        row.SuggestionDay = item.SuggestionDay;
        row.PaymentDays = item.PaymentDays;
        row.Continuous = item.Continuous;

        var rates = item.Rates ?? [];
        var periods = item.Periods ?? [];
        db.RemoveRange(row.Rates.Where(r => !rates.Any(v => v.From == r.FromMonth)).ToArray());
        db.RemoveRange(row.Periods.Where(p => !periods.Any(v => v.Start == p.Start)).ToArray());
        row.Rates.RemoveAll(r => !rates.Any(v => v.From == r.FromMonth));
        row.Periods.RemoveAll(p => !periods.Any(v => v.Start == p.Start));
        foreach (var rate in rates)
        {
            var match = row.Rates.SingleOrDefault(r => r.FromMonth == rate.From);
            if (match is null) row.Rates.Add(new ServiceRate { FromMonth = rate.From, Gross = rate.Gross });
            else match.Gross = rate.Gross;
        }
        foreach (var period in periods)
        {
            var match = row.Periods.SingleOrDefault(p => p.Start == period.Start);
            if (match is null) row.Periods.Add(new ServicePeriod { Start = period.Start, End = period.End });
            else match.End = period.End;
        }
        await db.SaveChangesAsync();
        return Response<ServiceItem>.Success(Map(row));
    }

    private static Response<T> Conflict<T>() => Response<T>.Failure(ErrorCode.ConcurrencyConflict,
        "Időközben módosult a szolgáltatás. Frissítsd a listát.");

    private async Task<Response<T>> RunAsync<T>(Func<AccountingDbContext, Task<Response<T>>> action)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            return await action(db);
        }
        catch (DbUpdateConcurrencyException) { return Conflict<T>(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        { return Conflict<T>(); }
        catch (Exception ex) when (ex is SqlException or DbUpdateException or TimeoutException or InvalidOperationException)
        {
            return Response<T>.Failure(ErrorCode.DatabaseUnavailable,
                "A szolgáltatásokat nem sikerült elérni. Ellenőrizd a kapcsolatot és a ServiceCatalog migrációt.");
        }
    }
}
