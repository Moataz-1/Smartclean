using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Contracts.DTO.AuftragFinder;

namespace Smartclean.Application.Services.AuftragFinder;

public static class OpportunityRules
{
    public static readonly IReadOnlyList<string> CpvCodes=Array.AsReadOnly(new[]{"90910000","90911200","90919200","90911300","90919300"});
    public static readonly IReadOnlyList<string> TargetSectors=Array.AsReadOnly(new[]{"office","medical_practice","law_office","insurance_office","car_dealer","sme","property_management"});
    private static readonly string[] Regions=["gifhorn","wolfsburg","braunschweig","hannover"];
    private static readonly string[] AllSectors=[..TargetSectors,"restaurant","hotel","large_contract","other"];
    private static readonly string[] Requirements=["liability_insurance","references","certification","security_check","site_visit","electronic_submission","staffing","language","other"];
    private static readonly string[] States=["new","review","shortlisted","submitted","won","lost","ignored"];

    public static string Clean(string? value,int max)
    {
        value=value?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length>max || value.Any(c=>char.IsControl(c)||c is '<' or '>') ||
            value[0] is '=' or '+' or '-' or '@')
            throw Invalid("Ungültiges strukturiertes Feld.");
        return value;
    }
    public static string? Optional(string? value,int max)=>string.IsNullOrWhiteSpace(value)?null:Clean(value,max);
    public static string Normalize(string value)=>string.Join(' ',value.Normalize(NormalizationForm.FormKC).ToUpperInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries));
    public static string Fingerprint(OpportunityInput row)
    {
        // Exact candidate match only; no automatic identity merge.
        var value=JsonSerializer.Serialize(new[]{Normalize(row.Title),Normalize(row.Issuer),row.RegionCode,Normalize(row.City)});
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
    public static OpportunityImportRequest Validate(OpportunityImportRequest request)
    {
        if(request.SourceCode!="synthetic"||!request.ConfirmSourceRights||request.Rows is null||request.Rows.Count is <1 or >50)
            throw Invalid("Nur ausdrücklich freigegebene synthetische Datensätze, maximal 50.");
        var rows=new List<OpportunityInput>(request.Rows.Count);
        foreach(var row in request.Rows)
        {
            if(row is null||row.RecordKey==Guid.Empty||!Regions.Contains(row.RegionCode,StringComparer.Ordinal)||
                !AllSectors.Contains(row.SectorCode,StringComparer.Ordinal)||
                row.Requirements is null||row.Requirements.Count>12||
                row.Requirements.Any(x=>!Requirements.Contains(x,StringComparer.Ordinal))||
                row.Requirements.Distinct(StringComparer.Ordinal).Count()!=row.Requirements.Count||
                (!row.RequirementsKnown&&row.Requirements.Count>0)||
                row.ContractMonths is <1 or >120||row.WeeklyHours is <0.25m or >10000m||
                row.PublishedBudget is <0.01m or >1000000000m||
                row.TaxBasis is not ("net" or "gross" or "unknown")||
                row.BudgetBasis is not ("total" or "month" or "hour" or "unknown"))
                throw Invalid("Ungültige Branche, Region, Anforderung oder Vertragsangabe.");
            var key=Clean(row.ExternalKey,120);
            if(!key.StartsWith("test-",StringComparison.Ordinal)||!key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'))
                throw Invalid("Synthetische Kennung test-… erforderlich.");
            var title=Clean(row.Title,250); var issuer=Clean(row.Issuer,200);
            if(!title.StartsWith("Fiktiv",StringComparison.OrdinalIgnoreCase)||!issuer.StartsWith("Fiktiv",StringComparison.OrdinalIgnoreCase))
                throw Invalid("Nur fiktiv gekennzeichnete Testausschreibungen.");
            if(!Uri.TryCreate(row.SourceUrl,UriKind.Absolute,out var uri)||uri.Scheme!="https"||
                !uri.Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase)||uri.UserInfo.Length!=0||
                uri.Query.Length!=0||uri.Fragment.Length!=0||uri.Port!=443||uri.AbsoluteUri.Length>500)
                throw Invalid("Nur fiktive HTTPS-Quellen (.invalid), kein Abruf.");
            var cpv=Optional(row.CpvCode,8);
            if(cpv is not null&&(cpv.Length!=8||!cpv.All(char.IsAsciiDigit))) throw Invalid("CPV-Code mit 8 Ziffern erforderlich.");
            var currency=Optional(row.Currency,3);
            if(currency is not null&&(currency.Length!=3||currency.Any(c=>c is <'A' or >'Z'))) throw Invalid("Ungültige Währung.");
            if(row.PublishedBudget is not null && currency is null) throw Invalid("Währung zum Budget erforderlich.");
            if(row.PublishedBudget is decimal budget&&decimal.Round(budget,2)!=budget||
                row.WeeklyHours is decimal hours&&decimal.Round(hours,2)!=hours) throw Invalid("Maximal zwei Nachkommastellen.");
            var reference=Optional(row.ProcurementReference,120);
            rows.Add(row with { ExternalKey=key,ProcurementReference=reference is null?null:Clean(Normalize(reference),120),
                Title=title,Issuer=issuer,City=Clean(row.City,100),CpvCode=cpv,Currency=currency,
                SourceUrl=uri.AbsoluteUri,SourceReference=Clean(row.SourceReference,500),
                DeadlineUtc=row.DeadlineUtc?.ToUniversalTime(),Requirements=row.Requirements.Order(StringComparer.Ordinal).ToArray() });
        }
        if(rows.Select(x=>x.RecordKey).Distinct().Count()!=rows.Count||rows.Select(x=>x.ExternalKey).Distinct(StringComparer.Ordinal).Count()!=rows.Count)
            throw Invalid("Keine doppelten Erfassungs- oder Ausschreibungskennungen in einem Import.");
        return request with { Rows=rows };
    }
    public static void ValidateCriteria(OpportunityCriteriaRequest request)
    {
        if(request.MaxContractMonths is <1 or >36||request.MaxWeeklyHours is <0.25m or >1000m||request.MinDeadlineDays is <1 or >30||
            request.Revision<0||request.MaxWeeklyHours is decimal hours&&decimal.Round(hours,2)!=hours)
            throw Invalid("Ungültige Filtergrenzen.");
    }
    public static void ValidatePage(int page,int size)
    {
        if(page is <1 or >10000||size is <1 or >50) throw Invalid("Ungültige Seitengröße oder Seitennummer.");
    }
    public static void ValidateTransition(OpportunityView old,OpportunityStatusRequest next)
    {
        if(!States.Contains(next.Status,StringComparer.Ordinal)) throw Invalid("Unbekannter Status.");
        if(old.ContactBlocked&&!next.ContactBlocked) throw Conflict("Kontaktsperre kann hier nicht aufgehoben werden.");
        if(next.ContactBlocked&&next.Status!=old.Status&&next.Status is ("shortlisted" or "submitted" or "won"))
            throw Conflict("Keine Akquise bei Kontaktsperre.");
        var a=Array.IndexOf(States,old.Status);var b=Array.IndexOf(States,next.Status);
        if(b>a+1&&next.Status is not ("ignored" or "lost")) throw Conflict("Status nicht überspringen.");
        if(next.Status!=old.Status&&next.Status is ("shortlisted" or "submitted")&&old.Score.Eligibility!="eligible")
            throw Conflict("Zuerst Eignung und Voraussetzungen klären.");
    }
    public static string Recommendation(OpportunityView input)=>input.Score.Eligibility switch
    {
        "eligible"=>"shortlist",
        "excluded"=>"exclude",
        _=>"review"
    };
    public static string DraftText(OpportunityView input) =>
        $"Guten Tag,\n\nwir interessieren uns für Ihre Ausschreibung „{input.Title}“ ({input.ProcurementReference??input.ExternalKey}). " +
        "Bitte bestätigen Sie die geltenden Teilnahmebedingungen, den Leistungsumfang und die Vertragslaufzeit. " +
        "Eine verbindliche Kalkulation und Abgabe erfolgen ausschließlich nach eigener Prüfung.\n\nFreundliche Grüße\nSmartclean";
    public static OpportunityAiResult ValidateAiResult(string json,OpportunityView expected)
    {
        if(json.Length>5000)throw new InvalidDataException("Invalid synthetic result.");
        using var document=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=4});
        var root=document.RootElement;
        if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=4||
            !root.TryGetProperty("evidenceId",out var id)||id.ValueKind!=JsonValueKind.Number||!id.TryGetInt64(out var actual)||actual!=expected.EvidenceId||
            !root.TryGetProperty("recommendation",out var rec)||rec.ValueKind!=JsonValueKind.String||rec.GetString()!=Recommendation(expected)||
            !root.TryGetProperty("summary",out var summary)||summary.ValueKind!=JsonValueKind.String||summary.GetString() is not {Length:>0 and <=500} text||
            text.Any(char.IsControl)||!root.TryGetProperty("reasons",out var reasons)||reasons.ValueKind!=JsonValueKind.Array||
            reasons.EnumerateArray().Any(x=>x.ValueKind!=JsonValueKind.String)||
            !reasons.EnumerateArray().Select(x=>x.GetString()).SequenceEqual(expected.Score.Reasons))
            throw new InvalidDataException("Invalid synthetic result.");
        // Only a fixed German template is accepted; no unsupported claims from provider output.
        if(text!=SummaryText(expected))throw new InvalidDataException("Unsupported synthetic claim.");
        return new(expected.EvidenceId,Recommendation(expected),text,expected.Score.Reasons);
    }
    public static string SummaryText(OpportunityView input)=>input.Score.Eligibility switch
    {
        "eligible"=>"Synthetische Ausschreibung erfüllt die hinterlegten Teilnahmefilter. Keine Aussage zur Rentabilität oder Zuschlagswahrscheinlichkeit.",
        "excluded"=>"Synthetische Ausschreibung verletzt mindestens ein Auswahlkriterium. Keine automatische Teilnahme.",
        _=>"Synthetische Ausschreibung erfordert weitere manuelle Prüfung. Fehlende Angaben bleiben unbekannt."
    };
    private static OpportunityFailure Invalid(string message)=>new(400,message);
    private static OpportunityFailure Conflict(string message)=>new(409,message);
}

public sealed class SyntheticOpportunitySource : IOpportunityDataSource
{
    public string Code=>"synthetic";
    public Task<OpportunityImportRequest> CollectSyntheticDayAsync(DateOnly day,long policyId,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var week=day.AddDays(-(((int)day.DayOfWeek+6)%7));
        string epoch=week.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        string[] regions=["gifhorn","wolfsburg","braunschweig","hannover"];
        var rows=regions.Select((region,i)=>{
            var key=$"test-{epoch}-{region}";
            var record=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"smartclean-af-v1:{key}:{day:yyyyMMdd}:{policyId}")).AsSpan(0,16));
            return new OpportunityInput(record,key,$"TEST-{epoch}-{region}","Fiktive Büroreinigung "+region,
                "Fiktiver Auftraggeber",region,"Fiktiver Standort","office","90919200",
                new DateTimeOffset(week.AddDays(14).ToDateTime(new TimeOnly(12,0)),TimeSpan.Zero),
                i==3?12:6,i==2?null:10m,true,[],null,null,"unknown","unknown",
                $"https://{region}.example.invalid/{key}","Synthetisches Tagesfixture");
        }).ToArray();
        return Task.FromResult(new OpportunityImportRequest(Code,true,rows));
    }
}

public sealed class SyntheticOpportunityAnalysisProvider : IOpportunityAnalysisProvider
{
    public string Code=>"synthetic";
    public Task<string> AnalyzeSyntheticAsync(OpportunityView input,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(JsonSerializer.Serialize(new { evidenceId=input.EvidenceId,
            recommendation=OpportunityRules.Recommendation(input),summary=OpportunityRules.SummaryText(input),reasons=input.Score.Reasons }));
    }
}
