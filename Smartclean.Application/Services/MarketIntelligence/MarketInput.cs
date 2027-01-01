using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.Application.Services.MarketIntelligence;

public static class MarketInput
{
    private static readonly string[] Header = ["organizationKey", "siteKey", "recordKey", "name", "sectorCode",
        "regionCode", "siteLabel", "city", "website", "services", "sourceReference"];

    public static MarketImportRequest ParseCsv(MarketCsvRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Csv) || request.Csv.Length > 65536)
            throw Invalid();
        using var parser = new TextFieldParser(new StringReader(request.Csv))
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");
        List<MarketImportRow> rows = [];
        try
        {
            if (!(parser.ReadFields() ?? []).SequenceEqual(Header, StringComparer.Ordinal))
                throw Invalid();
            while (!parser.EndOfData)
            {
                var f = parser.ReadFields();
                if (f is null || f.Length != Header.Length || rows.Count == 50 ||
                    !Guid.TryParseExact(f[0], "D", out var org) ||
                    !Guid.TryParseExact(f[1], "D", out var site) ||
                    !Guid.TryParseExact(f[2], "D", out var record))
                    throw Invalid();
                rows.Add(new(org, site, record, f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10]));
            }
        }
        catch (MalformedLineException) { throw Invalid(); }
        return Validate(new(request.SourceCode, request.ConfirmSourceRights, rows));
    }

    public static MarketImportRequest Validate(MarketImportRequest request)
    {
        if (request.SourceCode is not ("manual" or "synthetic") || !request.ConfirmSourceRights ||
            request.Rows is null || request.Rows.Count is < 1 or > 50)
            throw Invalid();
        var rows = new List<MarketImportRow>(request.Rows.Count);
        foreach (var r in request.Rows)
        {
            if (r is null || r.OrganizationKey == Guid.Empty || r.SiteKey == Guid.Empty || r.RecordKey == Guid.Empty)
                throw Invalid();
            var website = Clean(r.Website, 500, optional: true);
            if (website is not null &&
                (!Uri.TryCreate(website, UriKind.Absolute, out var u) || u.Scheme != "https" ||
                 u.UserInfo.Length != 0 || u.Query.Length != 0 || u.Fragment.Length != 0 ||
                 u.HostNameType != UriHostNameType.Dns))
                throw Invalid();
            rows.Add(r with
            {
                Name = Clean(r.Name, 250)!,
                SectorCode = Clean(r.SectorCode, 40)!,
                RegionCode = Clean(r.RegionCode, 40)!,
                SiteLabel = Clean(r.SiteLabel, 200)!,
                City = Clean(r.City, 100)!,
                Website = website,
                Services = Clean(r.Services, 500, optional: true),
                SourceReference = Clean(r.SourceReference, 700)!
            });
        }
        if (rows.Select(r => r.RecordKey).Distinct().Count() != rows.Count)
            throw Invalid();
        return request with { Rows = rows };
    }

    public static string NormalizeName(string value) =>
        string.Join(' ', value.Normalize(NormalizationForm.FormKC).ToUpperInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string? Clean(string? value, int maxLength, bool optional = false)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
            return optional ? null : throw Invalid();
        if (value.Length > maxLength || value.Any(c => char.IsControl(c) || c is '<' or '>') ||
            value[0] is '=' or '+' or '-' or '@')
            throw Invalid();
        return value;
    }

    private static MarketFailure Invalid() => new(400, "Ungültige Eingabe, fehlende Quellenfreigabe oder CSV-Formatfehler.");
}

public sealed class SyntheticMarketAnalysisProvider : IMarketAnalysisProvider
{
    public string Code => "synthetic";
    public string Model => "fixed-fixture-v1";

    public Task<string> AnalyzeSyntheticFixtureAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // No network access, user input, customer records or secrets.
        return Task.FromResult("""
            {"category":"quality","observation":"Synthetisches Testsignal: Reinigungsqualität prüfen.","evidenceKey":"fixture-01"}
            """);
    }

    public static MarketAiFinding ValidateResult(string json)
    {
        if (json.Length > 4000) throw new InvalidDataException("Invalid fixture result.");
        using var d = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
        if (d.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid fixture result.");
        var p = d.RootElement.EnumerateObject().ToArray();
        if (p.Length != 3 || p.Select(x => x.Name).Distinct().Count() != 3 ||
            p.Any(x => x.Value.ValueKind != JsonValueKind.String) ||
            !d.RootElement.TryGetProperty("category", out var category) ||
            !d.RootElement.TryGetProperty("observation", out var observation) ||
            !d.RootElement.TryGetProperty("evidenceKey", out var evidence) ||
            category.GetString() != "quality" || evidence.GetString() != "fixture-01" ||
            observation.GetString() is not { Length: > 0 and <= 500 } text ||
            text.Any(char.IsControl))
            throw new InvalidDataException("Invalid fixture result.");
        return new("quality", text, "fixture-01");
    }
}
