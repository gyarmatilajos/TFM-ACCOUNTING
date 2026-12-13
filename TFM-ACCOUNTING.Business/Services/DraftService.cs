using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data;
using TFM_ACCOUNTING.Data.Entities;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record DraftList(InvoiceDraft[] Items, Choice[] Methods, CompanyVatPeriod[] VatPeriods);
public sealed record DraftEdit(int CompanyId, int PaymentId, DateOnly Issue, DateOnly Due, DateOnly Start,
    DateOnly End, bool Continuous, DateOnly Performance, string Notes, DraftEditLine[] Lines, int? BuyerId = null);
public sealed record DraftEditLine(int Id, string Name, decimal Quantity, string Unit, decimal Price, string Vat, string? Notes = null);

public sealed partial class DraftService(IDbContextFactory<AccountingDbContext> factory)
{
    public async Task<ImportPartner[]> ImportPartnersAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.Partners.AsNoTracking().OrderBy(p => p.Name)
            .Select(p => new ImportPartner(p.Id, p.Name, p.TaxNumber, p.IsActive)).ToArrayAsync(token);
    }

    public async Task<(string Prefix, string[] Numbers)> ImportContextAsync(int companyId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var prefix = await db.Set<CompanyInvoiceSettings>().Where(x => x.OwnCompanyId == companyId)
            .Select(x => x.Prefix).SingleOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(prefix?.Trim().TrimEnd('-')))
            throw new InvalidOperationException("Előbb add meg a kiválasztott saját cég számlaelőtagját.");
        var numbers = await db.InvoiceDrafts.Where(x => x.OwnCompanyId == companyId && x.InvoiceNumber != null)
            .Select(x => x.InvoiceNumber!).ToArrayAsync();
        return (prefix.Trim().TrimEnd('-'), numbers);
    }

    public static string AccountingNote(DateOnly start, DateOnly end)
    {
        var hu = System.Globalization.CultureInfo.GetCultureInfo("hu-HU");
        var month = start.ToString("yyyy MMMM", hu);
        if (start.Year != end.Year || start.Month != end.Month)
            month += " – " + end.ToString("yyyy MMMM", hu);
        return "Számviteli teljesítés " + month;
    }

    public static DateOnly Performance(DateOnly issue, DateOnly due, DateOnly end)
    {
        if (due < end && issue < end) return issue;
        if (due <= end) return end;
        return due.DayNumber - end.DayNumber > 60 ? end.AddDays(60) : due;
    }

    public static decimal Net(decimal gross, string vat) => vat switch
    {
        "AAM" or "TAM" or "0" => gross,
        "27" or "18" or "5" => decimal.Round(gross * 100 / (100 + int.Parse(vat)), 2, MidpointRounding.AwayFromZero),
        _ => throw new ArgumentException("Ismeretlen áfakód.")
    };

    public static bool Compatible(IEnumerable<MonthlySuggestion> rows) =>
        rows.Select(x => (x.Company.Id, x.Buyer.Id, x.Month, x.Service.Continuous, x.Service.PaymentDays))
            .Distinct().Count() == 1;

    public static InvoiceDraft CopyInvoice(InvoiceDraft source, DateOnly today)
    {
        if (source.InvoiceNumber == null || source.CorrectionOf != null || source.OriginalNumber != null || source.ReversalState is not (null or "Done" or "Corrected"))
            throw new ArgumentException("Ez a bizonylat nem másolható.", nameof(source));
        var due = today.AddDays(8);
        return new InvoiceDraft
        {
            OwnCompanyId = source.OwnCompanyId, PartnerId = source.PartnerId, PaymentMethodId = source.PaymentMethodId,
            IssueDate = today, DueDate = due, PerformanceDate = source.Continuous ? due : today,
            PeriodStart = source.PeriodStart, PeriodEnd = source.PeriodEnd, Continuous = source.Continuous, Notes = source.Notes,
            Lines = source.Lines.Select(l => new DraftLine
            {
                Name = l.Name, Quantity = l.Quantity, Unit = l.Unit, Price = l.Price,
                DefaultVat = l.DefaultVat, Notes = l.Notes
            }).ToList()
        };
    }

    public Task<Response<DraftList>> LoadAsync() => Run<DraftList>(async db =>
    {
        var drafts = await db.InvoiceDrafts.AsNoTracking().Include(x => x.Lines).OrderByDescending(x => x.Id).ToArrayAsync();
        var methods = await db.PaymentMethods.OrderBy(x => x.Name).Select(x => new Choice(x.Id, x.Name, x.IsActive)).ToArrayAsync();
        return Response<DraftList>.Success(new(drafts, methods, await db.CompanyVatPeriods.AsNoTracking().ToArrayAsync()));
    });

    public Task<Response<int>> CreateAsync(MonthlySuggestion[] rows, bool merge) => Run<int>(async db =>
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (rows.Length == 0 || rows.Any(x => x.AvailableFrom > today))
            return Invalid("Jelölj ki már esedékes ajánlásokat.");
        if (merge && !Compatible(rows)) return Invalid("Az összevonáshoz azonos vevő, cég, hónap, határidő és elszámolás szükséges.");
        var ids = rows.Select(x => x.Service.Id).ToArray();
        var services = await db.BillingServices.Include(x => x.Rates).Include(x => x.Periods).AsSplitQuery()
            .Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var method = await db.PaymentMethods.SingleOrDefaultAsync(x => x.Code == "BANK_TRANSFER" && x.IsActive);
        if (method is null) return Invalid("Az átutalás fizetési módot aktiválni kell a Beállításokban.");
        var groups = merge ? new[] { rows } : rows.Select(x => new[] { x }).ToArray();
        foreach (var group in groups)
        {
            var first = group[0];
            var end = first.Month.AddDays(first.MonthDays - 1);
            var due = today.AddDays(first.Service.PaymentDays!.Value);
            var draft = new InvoiceDraft
            {
                OwnCompanyId = first.Company.Id, PartnerId = first.Buyer.Id, PaymentMethodId = method.Id,
                PeriodStart = first.Month, PeriodEnd = end, IssueDate = today, DueDate = due,
                Continuous = first.Service.Continuous == true,
                PerformanceDate = first.Service.Continuous == true ? due : end,
                Notes = first.Service.Continuous == true ? AccountingNote(first.Month, end) : null
            };
            foreach (var row in group)
            {
                if (!services.TryGetValue(row.Service.Id, out var source) ||
                    !source.RowVersion.SequenceEqual(row.Service.Version ?? []) ||
                    source.OwnCompanyId != draft.OwnCompanyId || source.PartnerId != draft.PartnerId)
                    return Conflict<int>();
                var service = ServiceCatalog.Map(source);
                var fresh = MonthlySuggestion.Build(new([row.Company], [row.Buyer], [service]), row.Month, today).SingleOrDefault();
                if (fresh is null || fresh.Upcoming || fresh.Gross != row.Gross) return Conflict<int>();
                draft.Lines.Add(new DraftLine
                {
                    ServiceId = source.Id, SourceMonth = fresh.Month, Name = service.InvoiceText,
                    Unit = service.Unit!, Intervals = fresh.Intervals, DefaultVat = service.VatCode!,
                    Quantity = service.Daily == true ? fresh.Days : 1,
                    Price = service.Daily == true ? fresh.Price : fresh.Gross, Gross = fresh.Gross
                });
            }
            if (await Calculate(db, draft) is string error) return Invalid(error);
            db.Add(draft);
        }
        await db.SaveChangesAsync();
        return Response<int>.Success(groups.Length);
    });

    private static async Task<string?> Calculate(AccountingDbContext db, InvoiceDraft draft)
    {
        if (!await db.OwnCompanies.AnyAsync(x => x.Id == draft.OwnCompanyId && x.IsActive) ||
            !await db.Partners.AnyAsync(x => x.Id == draft.PartnerId && x.IsActive))
            return "A vevő vagy a saját cég inaktív.";
        var exempt = await db.CompanyVatPeriods.Where(x => x.OwnCompanyId == draft.OwnCompanyId &&
            x.EffectiveFrom <= draft.PerformanceDate).OrderByDescending(x => x.EffectiveFrom)
            .Select(x => (bool?)x.IsExempt).FirstOrDefaultAsync();
        if (exempt is null) return $"A teljesítés napjára ({draft.PerformanceDate:yyyy.MM.dd.}) hiányzik a saját cég áfastátusza.";
        foreach (var line in draft.Lines)
        {
            if (line.DefaultVat is not ("27" or "18" or "5" or "0" or "TAM")) return "Ellenőrizd a tétel áfakódját.";
            line.VatCode = exempt.Value ? "AAM" : line.DefaultVat;
            line.Net = Net(line.Gross, line.VatCode);
        }
        return null;
    }

    public Task<Response<int>> ChangeAsync(InvoiceDraft original, DraftEdit? edit, Action<InvoiceDraft>? onSaved = null) => Run<int>(async db =>
    {
        var draft = original.Id == 0 ? new InvoiceDraft() :
            await db.InvoiceDrafts.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == original.Id);
        if (original.Id == 0 && edit != null) db.Add(draft!);
        if (draft is null || draft.ExternalId != null || (original.Id != 0 && !draft.RowVersion.SequenceEqual(original.RowVersion))) return Conflict<int>();
        InvoiceDraft? previous = null;
        if (original.Id == 0 && original.CorrectionOf != null)
        {
            draft.CorrectionOf = original.CorrectionOf;
            draft.PreviousInvoiceId = original.PreviousInvoiceId;
            draft.OwnCompanyId = original.OwnCompanyId;
        }
        if (draft.CorrectionOf != null)
        {
            var root = await db.InvoiceDrafts.SingleOrDefaultAsync(x => x.OwnCompanyId == draft.OwnCompanyId &&
                x.InvoiceNumber == draft.CorrectionOf);
            previous = await db.InvoiceDrafts.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == draft.PreviousInvoiceId);
            if (root == null || root.OriginalNumber != null || root.CorrectionOf != null || previous == null ||
                previous.InvoiceNumber == null || previous.OwnCompanyId != root.OwnCompanyId ||
                (previous.Id != root.Id && previous.CorrectionOf != root.InvoiceNumber)) return Conflict<int>();
            string? expected = previous.Id == root.Id ? null : "Corrected";
            if (original.Id == 0)
            {
                if (root.ReversalState != expected || await db.InvoiceDrafts.AnyAsync(x => x.PreviousInvoiceId == previous.Id))
                    return Conflict<int>();
                root.ReversalState = "Correcting";
            }
            else if (root.ReversalState != "Correcting") return Conflict<int>();
            if (edit == null) root.ReversalState = expected;
            else if (edit.CompanyId != root.OwnCompanyId || edit.BuyerId != root.PartnerId ||
                edit.Start != root.PeriodStart || edit.End != root.PeriodEnd || edit.Performance != root.PerformanceDate ||
                edit.Continuous != root.Continuous || edit.PaymentId != root.PaymentMethodId)
                return Invalid("A helyesbítés alapadatai nem módosíthatók.");
        }
        if (edit is null)
        {
            db.RemoveRange(draft.Lines);
            db.Remove(draft);
        }
        else
        {
            if (edit.Start > edit.End || edit.Notes.Length > 2000 || (edit.Lines.Length == 0 && previous == null) || edit.Lines.Where(x => x.Id != 0).Select(x => x.Id).Distinct().Count() != edit.Lines.Count(x => x.Id != 0) ||
                !await db.PaymentMethods.AnyAsync(x => x.Id == edit.PaymentId && x.IsActive))
                return Invalid("Ellenőrizd az időszakot, a tételeket és a fizetési módot.");
            if (original.Id == 0)
            {
                if (edit.BuyerId is not > 0) return Invalid("Válassz vevőt.");
                draft.PartnerId = edit.BuyerId.Value;
            }
            if (edit.Lines.Any(x => x.Id != 0 && !draft.Lines.Any(l => l.Id == x.Id)))
                return Invalid("Ismeretlen tételazonosító.");
            var removed = draft.Lines.Where(x => !edit.Lines.Any(l => l.Id == x.Id && l.Id != 0)).ToArray();
            db.RemoveRange(removed);
            foreach (var line in removed) draft.Lines.Remove(line);
            foreach (var input in edit.Lines.Where(x => x.Id == 0))
            {
                draft.Lines.Add(new DraftLine { SourceMonth = new DateOnly(edit.Start.Year, edit.Start.Month, 1) });
            }
            draft.OwnCompanyId = edit.CompanyId;
            draft.PaymentMethodId = edit.PaymentId;
            draft.PeriodStart = edit.Start;
            draft.PeriodEnd = edit.End;
            draft.IssueDate = edit.Issue;
            draft.DueDate = edit.Due;
            draft.Continuous = edit.Continuous;
            draft.PerformanceDate = previous?.PerformanceDate ?? (edit.Continuous ? edit.Due : edit.Performance);
            draft.Notes = edit.Notes;
            var newInputs = new Queue<DraftEditLine>(edit.Lines.Where(x => x.Id == 0));
            foreach (var line in draft.Lines)
            {
                var input = line.Id == 0 ? newInputs.Dequeue() : edit.Lines.FirstOrDefault(x => x.Id == line.Id);
                if (input is null || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 ||
                    string.IsNullOrWhiteSpace(input.Unit) || input.Unit.Length > 30 ||
                    input.Quantity is <= 0 or >= 1000000000000m || input.Price is <= 0 or >= 10000000000000000m ||
                    decimal.Round(input.Price, 2) != input.Price || decimal.Round(input.Quantity, 6) != input.Quantity)
                    return Invalid("Ellenőrizd a nevet, egységet, mennyiséget (6 tizedes) és bruttó árat (2 tizedes).");
                if (input.Notes?.Length > 2000) return Invalid("A tételmegjegyzés legfeljebb 2000 karakter lehet.");
                line.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
                line.Name = input.Name;
                line.Unit = input.Unit;
                line.Quantity = input.Quantity;
                line.Price = input.Price;
                line.DefaultVat = input.Vat;
                line.Gross = decimal.Round(line.Quantity * line.Price, 2, MidpointRounding.AwayFromZero);
                if (line.Gross is <= 0 or >= 1000000000000000000m) return Invalid("Érvénytelen sorösszeg.");
            }
            if (await Calculate(db, draft) is string error) return Invalid(error);
            if (previous != null)
            {
                var changes = InvoiceCorrection.Difference(previous, draft);
                if (changes.Count == 0) return Invalid("Nem változott egyetlen számlatétel sem.");
                draft.CorrectionGross = changes.Sum(x => x.Gross);
            }
            db.Entry(draft).Property(x => x.UpdatedAtUtc).IsModified = true;
        }
        await db.SaveChangesAsync();
        if (edit != null) onSaved?.Invoke(draft);
        return Response<int>.Success(draft.Id);
    });

    private static Response<int> Invalid(string message) => Response<int>.Failure(ErrorCode.Validation, message);
    private static Response<T> Conflict<T>() => Response<T>.Failure(ErrorCode.ConcurrencyConflict,
        "A szolgáltatás vagy a piszkozat időközben módosult, illetve már foglalt. Frissítsd a listát.");

    private async Task<Response<T>> Run<T>(Func<AccountingDbContext, Task<Response<T>>> action)
    {
        try
        {
            await using var root = await factory.CreateDbContextAsync();
            return await root.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var db = await factory.CreateDbContextAsync();
                await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var result = await action(db);
                if (result.IsSuccess) await transaction.CommitAsync();
                return result;
            });
        }
        catch (DbUpdateConcurrencyException) { return Conflict<T>(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 }) { return Conflict<T>(); }
        catch (SqlException ex) when (ex.Number == 1205) { return Conflict<T>(); }
        catch (SqlException ex) when (ex.Number == 207)
        {
            return Response<T>.Failure(ErrorCode.DatabaseUnavailable,
                "Hiányzó adatbázisoszlop. Ellenőrizd, hogy az InvoiceImport migráció telepítve van-e.");
        }
        catch (Exception ex) when (ex is SqlException or DbUpdateException or TimeoutException or InvalidOperationException)
        {
            return Response<T>.Failure(ErrorCode.DatabaseUnavailable, "A piszkozatok nem érhetők el. Ellenőrizd az adatbázist és az OutgoingDrafts migrációt.");
        }
    }
}
