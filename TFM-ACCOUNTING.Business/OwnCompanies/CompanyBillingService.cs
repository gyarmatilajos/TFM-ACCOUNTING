using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.OwnCompanies;

public sealed record VatChange(DateOnly EffectiveFrom, bool IsExempt, byte[] RowVersion)
{
    public string Label => IsExempt ? "Alanyi adómentes (AAM)" : "Áfás";
}

public sealed record VatHistory(IReadOnlyList<VatChange> Changes)
{
    public VatChange? At(DateOnly date) => Changes.Where(x => x.EffectiveFrom <= date)
        .MaxBy(x => x.EffectiveFrom);
}

public sealed class CompanyBillingService(IDbContextFactory<AccountingDbContext> factory)
{
    public async Task<Response<CompanyInvoiceSettings>> InvoiceSettingsAsync(OwnCompanyDetails company,
        CompanyInvoiceSettings? input = null)
    {
        if (input != null && (input.Prefix?.Length > 50 || input.BankName?.Length > 100 ||
            input.BankAccount?.Length > 50))
            return Response<CompanyInvoiceSettings>.Failure(ErrorCode.Validation, "Túl hosszú előtag vagy bankadat.");
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var valid = await db.OwnCompanies.AnyAsync(x => x.Id == company.Id && x.TaxNumber == company.TaxNumber);
            if (!valid) return Response<CompanyInvoiceSettings>.Failure(ErrorCode.ConcurrencyConflict, "Nyisd meg újra a céget.");
            var row = await db.Set<CompanyInvoiceSettings>().SingleOrDefaultAsync(x => x.OwnCompanyId == company.Id);
            if (input == null) return Response<CompanyInvoiceSettings>.Success(row ?? new() { OwnCompanyId = company.Id });
            if (row == null)
            {
                if (input.RowVersion.Length != 0) return SettingsConflict();
                row = new() { OwnCompanyId = company.Id };
                db.Add(row);
            }
            else if (!row.RowVersion.SequenceEqual(input.RowVersion)) return SettingsConflict();
            row.Prefix = string.IsNullOrWhiteSpace(input.Prefix) ? null : input.Prefix.Trim();
            row.BankName = string.IsNullOrWhiteSpace(input.BankName) ? null : input.BankName.Trim();
            row.BankAccount = string.IsNullOrWhiteSpace(input.BankAccount) ? null : input.BankAccount.Trim();
            await db.SaveChangesAsync();
            return Response<CompanyInvoiceSettings>.Success(row);
        }
        catch (DbUpdateConcurrencyException) { return SettingsConflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        { return SettingsConflict(); }
        catch (Exception ex) when (ex is SqlException or DbUpdateException or TimeoutException)
        {
            return Response<CompanyInvoiceSettings>.Failure(ErrorCode.DatabaseUnavailable,
                "A számlázási beállítások nem érhetők el. Ellenőrizd a migrációt.");
        }
    }

    private static Response<CompanyInvoiceSettings> SettingsConflict() =>
        Response<CompanyInvoiceSettings>.Failure(ErrorCode.ConcurrencyConflict,
            "A beállításokat másik kliens módosította. Nyisd meg újra az ablakot.");
    public Task<Response<VatHistory>> LoadAsync(OwnCompanyDetails company) => ExecuteAsync(company, null, null);

    public Task<Response<VatHistory>> SaveAsync(OwnCompanyDetails company, VatHistory original,
        DateOnly from, bool exempt) => ExecuteAsync(company, original, new VatChange(from, exempt, []));

    public Task<Response<VatHistory>> RemoveAsync(OwnCompanyDetails company, VatHistory original,
        VatChange removed) => ExecuteAsync(company, original, removed, true);

    private async Task<Response<VatHistory>> ExecuteAsync(OwnCompanyDetails company, VatHistory? original,
        VatChange? change, bool remove = false)
    {
        try
        {
            await using var root = await factory.CreateDbContextAsync();
            return await root.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var db = await factory.CreateDbContextAsync();
                await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var version = await db.OwnCompanies.Where(x => x.Id == company.Id)
                    .Select(x => x.RowVersion).SingleOrDefaultAsync();
                if (version is null || !version.SequenceEqual(company.RowVersion)) return Conflict();

                var rows = await db.CompanyVatPeriods.Where(x => x.OwnCompanyId == company.Id)
                    .OrderByDescending(x => x.EffectiveFrom).ToListAsync();
                if (change is not null)
                {
                    if (original is null || original.Changes.Count != rows.Count ||
                        rows.Zip(original.Changes).Any(pair => !pair.First.RowVersion.SequenceEqual(pair.Second.RowVersion)))
                        return Conflict();

                    var row = rows.SingleOrDefault(x => x.EffectiveFrom == change.EffectiveFrom);
                    if (remove)
                    {
                        if (row is null || !row.RowVersion.SequenceEqual(change.RowVersion)) return Conflict();
                        db.Remove(row);
                        rows.Remove(row);
                    }
                    else
                    {
                        if (row is null)
                        {
                            row = new CompanyVatPeriod { OwnCompanyId = company.Id, EffectiveFrom = change.EffectiveFrom };
                            db.Add(row);
                            rows.Add(row);
                        }
                        row.IsExempt = change.IsExempt;
                    }
                    await db.SaveChangesAsync();
                }
                await transaction.CommitAsync();
                return Response<VatHistory>.Success(new VatHistory(rows.OrderByDescending(x => x.EffectiveFrom)
                    .Select(x => new VatChange(x.EffectiveFrom, x.IsExempt, x.RowVersion)).ToArray()));
            });
        }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (SqlException ex) when (ex.Number == 1205) { return Conflict(); }
        catch (Exception ex) when (ex is SqlException or DbUpdateException or TimeoutException or InvalidOperationException)
        {
            return Response<VatHistory>.Failure(ErrorCode.DatabaseUnavailable,
                "Az áfaelőzmény nem érhető el. Ellenőrizd az adatbázist és a migrációt.");
        }
    }

    private static Response<VatHistory> Conflict() => Response<VatHistory>.Failure(ErrorCode.ConcurrencyConflict,
        "A cég vagy az áfaelőzmény megváltozott. Nyisd meg újra a céget.");
}
