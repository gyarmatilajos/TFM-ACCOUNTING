using Microsoft.EntityFrameworkCore;
using TFM_ACCOUNTING.Business.Common;
using TFM_ACCOUNTING.Data;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record PendingLine(int Id, byte[] Version, int Company, int Partner, string Number,
    DateOnly Date, string Name, string? Proposal, string Unit, string Vat, decimal Quantity, decimal Gross, string Action);

public sealed record PendingService(PendingLine[] Lines)
{
    public PendingLine Latest => Lines[0];
    public string Name => Latest.Proposal ?? Latest.Name;
    public decimal UnitPrice => decimal.Round(Latest.Gross / Latest.Quantity, 2);
    public string Invoices => string.Join(", ", Lines.Select(l => l.Number).Distinct());
    public string State => Latest.Action == "Create" ? "Új szolgáltatás" : "Később";
    public bool Daily => Latest.Unit.Trim().Equals("nap", StringComparison.OrdinalIgnoreCase);
    public bool Monthly => Latest.Unit.Trim().ToLowerInvariant() is "hó" or "hónap" or "havi";
    private string? DefaultVat => Latest.Vat.Trim().TrimEnd('%').Trim().ToUpperInvariant() switch
    {
        "27" => "27", "18" => "18", "5" => "5", "0" => "0", "TAM" => "TAM",
        _ => null
    };
    public ServiceItem Template(bool recurring) => new(Name, recurring, Unit: Latest.Unit,
        VatCode: DefaultVat,
        Price: recurring ? null : UnitPrice, InvoiceName: recurring ? Latest.Name : null,
        CompanyId: recurring ? Latest.Company : null, PartnerId: recurring ? Latest.Partner : null,
        Daily: recurring ? Daily : null);

    public static PendingService[] Group(IEnumerable<PendingLine> lines) => lines
        .Where(l => l.Gross > 0 && l.Quantity > 0 && l.Action is "Create" or "Later")
        .GroupBy(l => new { l.Company, l.Partner, l.Action, l.Proposal,
            Name = l.Name.Trim().ToUpperInvariant(), Unit = l.Unit.Trim().ToUpperInvariant() })
        .Select(g => new PendingService(g.OrderByDescending(l => l.Date).ThenByDescending(l => l.Id).ToArray()))
        .OrderBy(x => x.Latest.Action).ThenBy(x => x.Name).ToArray();
}

public sealed partial class ServiceCatalog
{
    private static IQueryable<PendingLine> Pending(AccountingDbContext db, int[]? ids = null) =>
        from invoice in db.InvoiceDrafts
        join line in (ids == null ? db.DraftLines : db.DraftLines.Where(l => ids.Contains(l.Id)))
            on invoice.Id equals line.InvoiceDraftId
        where invoice.ImportedType == "Számla" && invoice.InvoiceNumber != null && invoice.ReversalState == null
        where (line.ImportDecision == "Create" || line.ImportDecision == "Later") &&
            line.ImportedServiceId == null && line.Quantity > 0 && line.Gross > 0
        select new PendingLine(line.Id, line.RowVersion, invoice.OwnCompanyId, invoice.PartnerId,
            invoice.InvoiceNumber!, invoice.IssueDate, line.Name, line.ProposedServiceName,
            line.Unit, line.VatCode, line.Quantity, line.Gross, line.ImportDecision!);

    public Task<Response<PendingService[]>> PendingAsync() => RunAsync<PendingService[]>(async db =>
        Response<PendingService[]>.Success(PendingService.Group(await Pending(db).ToArrayAsync())));

    // Creating the catalog entry and consuming its source lines must succeed together.
    public Task<Response<ServiceItem?>> ResolveAsync(PendingService group, ServiceItem? create = null,
        int? linkId = null, bool skip = false, bool allowOtherCompany = false) =>
        RunAsync<ServiceItem?>(async root => await root.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if ((create != null ? 1 : 0) + (linkId.HasValue ? 1 : 0) + (skip ? 1 : 0) != 1 || group.Lines.Length == 0)
                return Response<ServiceItem?>.Failure(ErrorCode.Validation, "Válassz egy műveletet.");
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var ids = group.Lines.Select(x => x.Id).ToArray();
            var fresh = await Pending(db, ids).ToArrayAsync();
            if (fresh.Length != ids.Length || fresh.Any(x => x.Company != group.Latest.Company ||
                x.Partner != group.Latest.Partner || !group.Lines.Any(l => l.Id == x.Id && l.Version.SequenceEqual(x.Version))))
                return Response<ServiceItem?>.Failure(ErrorCode.ConcurrencyConflict,
                    "A számlatételek megváltoztak vagy már feldolgozták őket. Nyisd meg újra az importot.");
            ServiceItem? saved = null;
            if (create != null)
            {
                if (create.Id != 0 || (create.Recurring && (create.PartnerId != group.Latest.Partner ||
                    create.CompanyId != group.Latest.Company)))
                    return Response<ServiceItem?>.Failure(ErrorCode.Validation, "Ellenőrizd a forrás céget és a partnert.");
                if (await db.BillingServices.AnyAsync(x => x.Name == create.Name.Trim() &&
                    x.Recurring == create.Recurring && x.PartnerId == create.PartnerId && x.OwnCompanyId == create.CompanyId))
                    return Response<ServiceItem?>.Failure(ErrorCode.Duplicate, "Már van ilyen nevű szolgáltatás. Rendeld hozzá a meglévőhöz vagy adj másik belső nevet.");
                var result = await SaveCoreAsync(db, create);
                if (result.Data == null) return Response<ServiceItem?>.Failure(result.ErrorCode!.Value, result.Message!);
                saved = result.Data;
            }
            if (linkId != null)
            {
                var item = await db.BillingServices.SingleOrDefaultAsync(x => x.Id == linkId && x.IsActive);
                if (item == null || item.Recurring && (item.PartnerId != group.Latest.Partner ||
                    item.OwnCompanyId != group.Latest.Company && !allowOtherCompany))
                    return Conflict<ServiceItem?>();
                saved = Map(item);
            }
            foreach (var line in await db.DraftLines.Where(x => ids.Contains(x.Id)).ToArrayAsync())
            {
                line.ImportedServiceId = saved?.Id;
                line.ImportDecision = skip ? "Skip" : "Link";
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Response<ServiceItem?>.Success(saved, skip ? "A csoport kihagyva." : $"Hozzárendelve: {saved!.Name}");
        }));
}

