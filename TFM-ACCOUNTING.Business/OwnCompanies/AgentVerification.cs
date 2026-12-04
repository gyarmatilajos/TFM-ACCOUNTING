using System.Text;
using System.Xml;
using System.Xml.Linq;
using TFM_ACCOUNTING.Business.Common;

namespace TFM_ACCOUNTING.Business.OwnCompanies;

public static class AgentVerification
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    public static string NormalizeTaxNumber(string value) => value.Replace("-", "").Replace(" ", "").Trim();

    public static async Task<Response<Unit>> VerifyAsync(string taxNumber, string number, string key)
    {
        var tax = NormalizeTaxNumber(taxNumber);
        if (tax.Length != 11 || !tax.All(char.IsAsciiDigit))
            return Failure("A céghez előbb adj meg teljes magyar adószámot.");
        if (string.IsNullOrWhiteSpace(number) || string.IsNullOrWhiteSpace(key))
            return Failure("Adj meg egy ismert számlaszámot és Számla Agent-kulcsot.");

        XNamespace ns = "http://www.szamlazz.hu/xmlszamlaxml";
        var query = new XElement(ns + "xmlszamlaxml", new XElement(ns + "szamlaagentkulcs", key),
            new XElement(ns + "szamlaszam", number.Trim()), new XElement(ns + "pdf", false));
        try
        {
            using var body = new MultipartFormDataContent();
            body.Add(new StringContent(query.ToString(), Encoding.UTF8, "application/xml"),
                "action-szamla_agent_xml", "query.xml");
            using var response = await Client.PostAsync("https://www.szamlazz.hu/szamla/", body);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { MaxCharactersInDocument = 8000000 });
            return CheckInvoice(XElement.Load(reader), tax, number.Trim());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or XmlException or IOException or ArgumentException)
        {
            return Response<Unit>.Failure(ErrorCode.StorageUnavailable, "A Számla Agent válaszát nem sikerült lekérni vagy feldolgozni.");
        }
    }

    public static Response<Unit> CheckInvoice(XElement invoice, string taxNumber, string number)
    {
        XNamespace ns = "http://www.szamlazz.hu/szamla";
        var header = invoice.Element(ns + "alap");
        if (invoice.Name != ns + "szamla" || header?.Element(ns + "szamlaszam")?.Value.Trim() != number ||
            header?.Element(ns + "tipus")?.Value is not ("SZ" or "ES" or "VS" or "HS" or "SS" or "JS"))
            return Failure("A számla nem azonosítható. Ellenőrizd a kulcsot és a számlaszámot.");
        var issuer = invoice.Element(ns + "szallito")?.Element(ns + "adoszam")?.Value ?? "";
        if (NormalizeTaxNumber(issuer) != NormalizeTaxNumber(taxNumber) || string.IsNullOrWhiteSpace(issuer))
            return Failure("A számla kibocsátójának adószáma eltér a kiválasztott cégétől.");
        return Response<Unit>.Success(Unit.Value);
    }

    private static Response<Unit> Failure(string message) => Response<Unit>.Failure(ErrorCode.Validation, message);
}
