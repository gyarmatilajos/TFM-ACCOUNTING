using System.IO.Compression;
using System.Xml.Linq;

namespace TFM_ACCOUNTING.Business.Services;

public sealed record InvoiceImportRow(int Row, string Number, string Status)
{
    public string? AgentMessage { get; init; }
    public ImportInvoice? Invoice { get; init; }
    public bool Verified => Invoice != null;
    public string? SkipReason => Status != InvoiceImportPreview.New ? null : Invoice switch
    {
        null => AgentMessage ?? "Még nincs ellenőrizve",
        { Currency: not "HUF" } inv => $"Nem támogatott pénznem ({inv.Currency})",
        { Partner: null, NewPartner: false } inv => inv.Match,
        _ => null
    };
    public bool CanImport => Status == InvoiceImportPreview.New && SkipReason == null;
    public string? ResultText => Verified && SkipReason != null ? SkipReason : AgentMessage;
    public bool NeedsVerification => Status == InvoiceImportPreview.New && !Verified;
}

public static class InvoiceImportPreview
{
    public const string New = "Új", Known = "Már nyilvántartott", Duplicate = "Fájlban ismétlődő";

    public sealed record Preview(List<InvoiceImportRow> Rows, int OtherPrefix, int Invalid);

    public static async Task VerifyNewAsync(IList<InvoiceImportRow> rows,
        Func<string, CancellationToken, Task<Common.Response<ImportInvoice>>> verify,
        Action<int, int, string> report, CancellationToken token)
    {
        var total = rows.Count(row => row.NeedsVerification);
        int current = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!row.NeedsVerification) continue;
            token.ThrowIfCancellationRequested();
            report(++current, total, row.Number);
            var result = await verify(row.Number, token);
            rows[i] = row with
            {
                Invoice = result.Data,
                AgentMessage = result.IsSuccess ? "Ellenőrizve" : result.Message
            };
            // Avoid repeating a connection timeout for every remaining invoice.
            if (result.ErrorCode == Common.ErrorCode.StorageUnavailable) return;
        }
    }

    public static Common.Response<Preview> TryRead(string path, string prefix, IEnumerable<string> existing)
    {
        try
        {
            // Handle file errors on the worker thread, before they cross the Task boundary.
            return Common.Response<Preview>.Success(Read(path, prefix, existing));
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        {
            return Common.Response<Preview>.Failure(Common.ErrorCode.StorageUnavailable,
                "A fájlt egy másik program zárolja. Mentsd el és zárd be a munkafüzetet, majd próbáld újra.");
        }
        catch (UnauthorizedAccessException)
        {
            return Common.Response<Preview>.Failure(Common.ErrorCode.StorageUnavailable,
                "Nincs olvasási jogosultságod az Excel-fájlhoz.");
        }
        catch (IOException)
        {
            return Common.Response<Preview>.Failure(Common.ErrorCode.StorageUnavailable,
                "Az Excel-fájl nem olvasható. Ellenőrizd, hogy elérhető-e, és befejeződött-e a mentés.");
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or FormatException or OverflowException)
        {
            return Common.Response<Preview>.Failure(Common.ErrorCode.Validation,
                "Ellenőrizd, hogy a munkafüzet mentése befejeződött-e, és van-e benne Számlaszám oszlop.\n" + ex.Message);
        }
    }

    public static Preview Read(string path, string prefix, IEnumerable<string> existing)
    {
        prefix = prefix.Trim().TrimEnd('-');
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        int other = 0, invalid = 0;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var modified = File.GetLastWriteTimeUtc(path);
        var length = file.Length;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        static XElement Load(ZipArchiveEntry entry)
        {
            if (entry.Length > 32_000_000) throw new InvalidDataException("Túl nagy Excel-munkalap.");
            using var stream = entry.Open();
            return XElement.Load(stream);
        }
        static string Text(XElement item) => string.Concat(item.Descendants()
            .Where(x => x.Name.LocalName == "t").Select(x => x.Value));
        var strings = zip.GetEntry("xl/sharedStrings.xml") is { } shared
            ? Load(shared).Elements().Select(Text).ToArray() : Array.Empty<string>();
        string Value(XElement cell)
        {
            var raw = cell.Element(cell.Name.Namespace + "v")?.Value ?? "";
            return ((string?)cell.Attribute("t") switch
            {
                "inlineStr" => Text(cell),
                "s" when int.TryParse(raw, out var i) && i >= 0 && i < strings.Length => strings[i],
                "s" or "e" => throw new InvalidDataException($"Hibás Excel-cella ({cell.Attribute("r")?.Value})."),
                _ => raw
            }).Trim();
        }
        var known = new HashSet<string>(existing.Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<InvoiceImportRow>();
        foreach (var sheet in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.Name.EndsWith(".xml")))
        {
            var root = Load(sheet);
            var ns = root.Name.Namespace;
            string? column = null;
            foreach (var row in root.Descendants(ns + "row"))
            {
                foreach (var cell in row.Elements(ns + "c"))
                {
                    var address = (string?)cell.Attribute("r") ?? "";
                    var key = address.TrimEnd("0123456789".ToCharArray());
                    if (column != null && column != key) continue;
                    if (column == null && (string?)cell.Attribute("t") == "e") continue;
                    var value = Value(cell);
                    if (value.Equals("Számlaszám", StringComparison.OrdinalIgnoreCase))
                    {
                        column = key;
                        break;
                    }
                    if (column == null || value.Length == 0) continue;
                    // Parse from the right so a prefix can itself contain a hyphen.
                    var last = value.LastIndexOf('-');
                    var separator = last - 5;
                    if (separator <= 0 || value[separator] != '-' || last == value.Length - 1 ||
                        value.AsSpan(separator + 1, 4).ContainsAnyExceptInRange('0', '9') ||
                        value.AsSpan(last + 1).ContainsAnyExceptInRange('0', '9'))
                    {
                        invalid++;
                        break;
                    }
                    if (!value[..separator].Equals(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        other++;
                        break;
                    }
                    var status = !seen.Add(value) ? Duplicate : known.Contains(value) ? Known : New;
                    result.Add(new((int?)row.Attribute("r") ?? int.Parse(address[key.Length..]), value, status));
                    break;
                }
            }
            if (column != null)
            {
                if (file.Length != length || File.GetLastWriteTimeUtc(path) != modified)
                    throw new IOException("A munkafüzet beolvasás közben megváltozott.");
                return new(result, other, invalid);
            }
        }
        throw new InvalidDataException("Nem található Számlaszám oszlop a munkafüzetben.");
    }
}
