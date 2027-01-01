using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.Contracts.DTO.PricingAgent;

namespace Smartclean.Application.Services.PricingAgent;

public static class PricingRules
{
    public const string Version="pricing-v1";
    public const int MinimumSampleSize=3;
    private static readonly string[] Regions=["gifhorn","wolfsburg","braunschweig","hannover"];
    private static readonly string[] Services=["office","practice","maintenance","stairs","glass","deep_cleaning","garden","other"];
    private static readonly string[] Units=["sqm","hour","visit","item","month"];
    private static readonly string[] IssueCategories=["quality","reliability","communication","staffing","billing","other"];
    public static PricingProfile EmptyProfile => new(0,null,null,null,null,null,null,null,null,null,null);
    public static decimal Money(decimal amount)=>decimal.Round(amount,2,MidpointRounding.AwayFromZero);
    public static decimal CeilingMoney(decimal amount)=>decimal.Ceiling(amount*100m)/100m;
    public static string Clean(string? value,int max)
    {
        if(string.IsNullOrWhiteSpace(value))throw Invalid("Pflichtfeld fehlt.");
        var result=value.Trim();
        if(result.Length>max||result.Any(c=>char.IsControl(c)||c is '<' or '>'))throw Invalid("Ungültiges Textfeld.");
        return result;
    }
    private static string Key(string? value)
    {
        var key=Clean(value,100).ToLowerInvariant();
        if(!key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'))throw Invalid("Ungültiger Schlüssel.");
        return key;
    }
    private static void Range(decimal? value,decimal min,decimal max,string field)
    {
        if(value is decimal number&&(number<min||number>max||decimal.Round(number,4)!=number))throw Invalid("Ungültiger Wert: "+field);
    }
    private static void Member(string value,string[] options,string field)
    {if(!options.Contains(value,StringComparer.Ordinal))throw Invalid("Unbekannter Wert: "+field);}
    public static void ValidatePage(int page,int size)
    {if(page is <1 or >10000||size is <1 or >50)throw Invalid("Ungültige Seitengröße.");}
    public static PricingProfile ValidateProfile(PricingProfileRequest input,DateOnly today)
    {
        if(input.Revision<0)throw Invalid("Ungültige Revision.");
        Range(input.GrossHourlyWage,0.01m,1000,"grossHourlyWage");
        Range(input.EmployerCostPercent,0,200,"employerCostPercent");
        Range(input.ProductiveTimePercent,1,100,"productiveTimePercent");
        Range(input.ReservePercent,0,100,"reservePercent");
        Range(input.MinimumMarginPercent,0,80,"minimumMarginPercent");
        Range(input.TargetMarginPercent,0,80,"targetMarginPercent");
        Range(input.IntroductionHourlyNet,0.01m,10000,"introductionHourlyNet");
        Range(input.StandardHourlyNet,0.01m,10000,"standardHourlyNet");
        if(input.MinimumMarginPercent>input.TargetMarginPercent)throw Invalid("Zielmarge liegt unter Mindestmarge.");
        if(input.WageVerifiedOn>today)throw Invalid("Lohnnachweis liegt in der Zukunft.");
        var evidence=input.WageEvidenceReference is null?null:Clean(input.WageEvidenceReference,250);
        if((input.WageVerifiedOn is null)!=(evidence is null))throw Invalid("Datum und Referenz des Lohnnachweises gemeinsam angeben.");
        return new(input.Revision,input.GrossHourlyWage,input.EmployerCostPercent,input.ProductiveTimePercent,input.ReservePercent,
            input.MinimumMarginPercent,input.TargetMarginPercent,input.IntroductionHourlyNet,input.StandardHourlyNet,input.WageVerifiedOn,evidence);
    }
    public static PricingScenario ValidateScenario(PricingScenario input,bool synthetic)
    {
        if(input.RecordKey==Guid.Empty||input.ProfileRevision<0)throw Invalid("Kennung oder Revision fehlt.");
        var title=Clean(input.Title,200);
        if(synthetic&&!title.StartsWith("Fiktiv",StringComparison.OrdinalIgnoreCase))throw Invalid("Nur fiktive Testdaten erlaubt.");
        Member(input.RateMode,["intro","standard","cost_plus","manual"],"rateMode");
        Member(input.Region,Regions,"region");Member(input.Service,Services,"service");
        Range(input.ManualHourlyNet,0.01m,10000,"manualHourlyNet");
        if(input.RateMode!="manual"&&input.ManualHourlyNet is not null)throw Invalid("Manueller Satz nur im manuellen Modus.");
        Range(input.MonthlyTravelCost,0,10000000,"travelCost");Range(input.MonthlyEquipmentCost,0,10000000,"equipmentCost");
        Range(input.MonthlyAdministrationCost,0,10000000,"administrationCost");Range(input.MonthlyOtherCost,0,10000000,"otherCost");
        if(input.Tasks is null||input.Tasks.Count is <1 or >50)throw Invalid("1 bis 50 Leistungspositionen erforderlich.");
        var tasks=new List<PricingTask>();
        foreach(var task in input.Tasks)
        {
            if(task is null)throw Invalid("Ungültige Leistungsposition.");
            Member(task.Unit,Units,"unit");
            Range(task.QuantityPerVisit,0.0001m,100000,"quantity");Range(task.VisitsPerMonth,0.0001m,1000,"visits");
            Range(task.MinutesPerUnit,0,100000,"minutes");Range(task.DirectCostNetPerUnit,0,1000000,"directCost");
            Range(task.ExtraPriceNetPerUnit,0,1000000,"extraPrice");
            if(!task.IsExtra&&task.ExtraPriceNetPerUnit is not null)throw Invalid("Basispositionen werden über den Stundensatz berechnet.");
            if(task.QuantityPerVisit*task.VisitsPerMonth>10000000m||
                task.QuantityPerVisit*task.VisitsPerMonth*(task.MinutesPerUnit??0)/60m>100000m)throw Invalid("Leistungsumfang zu groß.");
            tasks.Add(task with {Code=Key(task.Code),Label=Clean(task.Label,150)});
        }
        if(tasks.Select(x=>x.Code).Distinct(StringComparer.Ordinal).Count()!=tasks.Count||!tasks.Any(t=>!t.IsExtra))
            throw Invalid("Eindeutige Positionen und mindestens eine Basisleistung erforderlich.");
        if(tasks.Where(x=>!x.IsExtra).All(x=>x.MinutesPerUnit.HasValue)&&tasks.Where(x=>!x.IsExtra).Sum(x=>x.QuantityPerVisit*x.VisitsPerMonth*x.MinutesPerUnit!.Value)==0)
            throw Invalid("Basisleistung muss produktive Arbeitszeit enthalten.");
        return input with {Title=title,ScopeKey=Key(input.ScopeKey),Tasks=tasks.ToArray()};
    }
    public static PricingResult Calculate(PricingProfile profile,PricingScenario input,DateOnly today)
    {
        var missing=new List<string>();var warnings=new List<string>();
        void Need(decimal? value,string field){if(value is null)missing.Add(field);}
        Need(profile.GrossHourlyWage,"grossHourlyWage");Need(profile.EmployerCostPercent,"employerCostPercent");
        Need(profile.ProductiveTimePercent,"productiveTimePercent");Need(profile.ReservePercent,"reservePercent");
        Need(profile.MinimumMarginPercent,"minimumMarginPercent");Need(profile.TargetMarginPercent,"targetMarginPercent");
        Need(input.MonthlyTravelCost,"monthlyTravelCost");Need(input.MonthlyEquipmentCost,"monthlyEquipmentCost");
        Need(input.MonthlyAdministrationCost,"monthlyAdministrationCost");Need(input.MonthlyOtherCost,"monthlyOtherCost");
        foreach(var t in input.Tasks)
        {Need(t.MinutesPerUnit,t.Code+".minutesPerUnit");Need(t.DirectCostNetPerUnit,t.Code+".directCostNetPerUnit");}
        var baseHours=input.Tasks.Where(t=>!t.IsExtra).Sum(t=>t.QuantityPerVisit*t.VisitsPerMonth*(t.MinutesPerUnit??0)/60m);
        var extraHours=input.Tasks.Where(t=>t.IsExtra).Sum(t=>t.QuantityPerVisit*t.VisitsPerMonth*(t.MinutesPerUnit??0)/60m);
        if(baseHours+extraHours>100000m)throw Invalid("Monatlicher Arbeitsumfang zu groß.");
        if(profile.WageVerifiedOn is null||profile.WageEvidenceReference is null)warnings.Add("wage_evidence_missing");
        else if(profile.WageVerifiedOn<today.AddDays(-90))warnings.Add("wage_evidence_stale");
        if(!input.InputsConfirmed)warnings.Add("inputs_not_confirmed");
        if(missing.Count>0)
            return new(Version,profile.Revision,"incomplete",missing,warnings,baseHours,extraHours,null,null,null,null,null,null,null,null,null,[]);
        var effective=profile.GrossHourlyWage!.Value*(1+profile.EmployerCostPercent!.Value/100m)/(profile.ProductiveTimePercent!.Value/100m);
        var shared=input.MonthlyTravelCost!.Value+input.MonthlyEquipmentCost!.Value+input.MonthlyAdministrationCost!.Value+input.MonthlyOtherCost!.Value;
        var lines=new List<PricingLine>();
        var billableHours=baseHours+extraHours;
        var baseCost=0m;var totalCost=0m;var minNet=0m;var targetNet=0m;
        var totalShared=CeilingMoney(shared);
        // Allocate monthly fixed cost to productive hours; the last line absorbs rounding residue.
        var remainingShared=totalShared;
        for(var i=0;i<input.Tasks.Count;i++)
        {
            var t=input.Tasks[i];var units=t.QuantityPerVisit*t.VisitsPerMonth;var hours=units*t.MinutesPerUnit!.Value/60m;
            var labor=CeilingMoney(hours*effective);var direct=CeilingMoney(units*t.DirectCostNetPerUnit!.Value);
            var fixedCost=i==input.Tasks.Count-1?remainingShared:Math.Min(remainingShared,Money(totalShared*(hours/billableHours)));
            remainingShared-=fixedCost;
            var reserve=CeilingMoney((labor+direct+fixedCost)*profile.ReservePercent!.Value/100m);
            var cost=labor+direct+fixedCost+reserve;
            var minimum=CeilingMoney(cost/(1-profile.MinimumMarginPercent!.Value/100m));
            var target=CeilingMoney(cost/(1-profile.TargetMarginPercent!.Value/100m));
            totalCost+=cost;minNet+=minimum;targetNet+=target;if(!t.IsExtra)baseCost+=cost;
            lines.Add(new(t.Code,t.Label,t.Unit,t.IsExtra,units,hours,labor,direct,fixedCost+reserve,cost,cost,minimum,null,null));
        }
        var rate=input.RateMode switch
        {
            "intro"=>profile.IntroductionHourlyNet,"standard"=>profile.StandardHourlyNet,"manual"=>input.ManualHourlyNet,
            _=>CeilingMoney(baseCost/(1-profile.TargetMarginPercent!.Value/100m)/baseHours)
        };
        Need(rate,"hourlyNet");
        var proposed=0m;
        for(var i=0;i<lines.Count;i++)
        {
            var line=lines[i];var task=input.Tasks[i];
            decimal? price=task.IsExtra?task.ExtraPriceNetPerUnit is decimal extra?Money(extra*line.MonthlyQuantity):null:
                rate is decimal r?Money(r*line.PersonHours):null;
            if(task.IsExtra&&price is null)missing.Add(task.Code+".extraPriceNetPerUnit");
            if(price is decimal p)
            {
                proposed+=p;
                // Base is one bundle; its floor is checked after aggregation. Extras are individually protected.
                if(task.IsExtra&&p<line.MinimumPrice)warnings.Add(task.Code+".below_minimum");
            }
            lines[i]=line with {ProposedPrice=price,Contribution=price-line.TotalCost};
        }
        if(missing.Count>0)return new(Version,profile.Revision,"incomplete",missing,warnings,baseHours,extraHours,Money(effective),
            totalCost,totalCost,minNet,targetNet,null,null,null,rate,lines);
        var basePrice=lines.Where(x=>!x.IsExtra).Sum(x=>x.ProposedPrice!.Value);
        var baseMinimum=lines.Where(x=>!x.IsExtra).Sum(x=>x.MinimumPrice!.Value);
        if(basePrice<baseMinimum)warnings.Add("base_below_minimum");
        if(proposed<minNet)warnings.Add("total_below_minimum");
        if(proposed==0)warnings.Add("zero_price");
        var contribution=proposed-totalCost;
        var state=warnings.Any(x=>x.EndsWith("below_minimum",StringComparison.Ordinal)||x=="zero_price")?"below_minimum":
            warnings.Count>0?"review":"ready";
        return new(Version,profile.Revision,state,missing,warnings,baseHours,extraHours,Money(effective),totalCost,totalCost,minNet,targetNet,
            proposed,contribution,proposed==0?null:Money(contribution/proposed*100m),rate,lines);
    }
    public static CompetitorOffer ValidateOffer(CompetitorOffer offer,bool synthetic,DateOnly today)
    {
        if(offer.RecordKey==Guid.Empty)throw Invalid("Belegkennung erforderlich.");
        var company=Clean(offer.CompanyName,200);var reference=Clean(offer.SourceReference,500);
        if(synthetic&&(!company.StartsWith("Fiktiv",StringComparison.OrdinalIgnoreCase)||!reference.StartsWith("test-",StringComparison.Ordinal)))
            throw Invalid("Nur fiktive, gekennzeichnete Angebote erlaubt.");
        Member(offer.Region,Regions,"region");Member(offer.Service,Services,"service");Member(offer.Basis,Units,"basis");
        if(offer.Currency!="EUR")throw Invalid("Nur EUR; keine automatische Währungsumrechnung.");
        Range(offer.Amount,0.01m,10000000,"amount");ValidateTax(offer.TaxBasis,offer.VatPercent);
        Range(offer.MonthlyPersonHours,0.0001m,100000,"monthlyPersonHours");Range(offer.MonthlyVisits,0.0001m,1000,"monthlyVisits");
        Range(offer.MonthlyUnits,0.0001m,10000000,"monthlyUnits");Range(offer.MinimumHoursPerVisit,0,1000,"minimumHours");
        Range(offer.ExtraTravelNetPerVisit,0,100000,"travel");Range(offer.ExtraMaterialsNetPerMonth,0,100000,"materials");
        if(offer.MaterialsIncluded==true&&offer.ExtraMaterialsNetPerMonth>0||offer.TravelIncluded==true&&offer.ExtraTravelNetPerVisit>0)throw Invalid("Inklusive Leistungen dürfen nicht zugleich als separate Gebühren angesetzt werden.");
        if(offer.ObservedOn==default||offer.ObservedOn>today||offer.ValidUntil<offer.ObservedOn)throw Invalid("Ungültiges Angebotsdatum.");
        Range(offer.RatingStars,1,5,"stars");
        if(offer.RatingStars is not null&&(offer.RatingCount is null or <1||offer.RatingObservedOn is null||offer.RatingObservedOn>today||string.IsNullOrWhiteSpace(offer.RatingSourceReference)))
            throw Invalid("Bewertung benötigt Anzahl, Datum und Herkunft.");
        if(offer.RatingStars is null&&(offer.RatingCount is not null||offer.RatingObservedOn is not null||offer.RatingSourceReference is not null))
            throw Invalid("Unvollständige Bewertungsangaben.");
        if(synthetic&&(offer.RatingSourceReference is string ratingRef&&!ratingRef.StartsWith("test-",StringComparison.Ordinal)))throw Invalid("Nur synthetische Bewertungsquellen.");
        if(offer.Extras is null||offer.Extras.Count>30||offer.Issues is null||offer.Issues.Count>30)throw Invalid("Maximal 30 Zusatzleistungen und Hinweise.");
        var extras=offer.Extras.Select(x=>{
            if(x is null)throw Invalid("Ungültige Zusatzleistung.");
            Member(x.Unit,Units,"unit");Range(x.Amount,0,10000000,"extraAmount");ValidateTax(x.TaxBasis,x.VatPercent);
            return x with {Label=Clean(x.Label,150)};
        }).ToArray();
        var issues=offer.Issues.Select(x=>{
            if(x is null||x.ObservedOn==default||x.ObservedOn>today)throw Invalid("Ungültiger Bewertungshinweis.");
            Member(x.Category,IssueCategories,"issueCategory");
            if(synthetic&&!(x.EvidenceReference?.StartsWith("test-",StringComparison.Ordinal)??false))throw Invalid("Nur synthetische Bewertungshinweise.");
            return x with {EvidenceReference=Clean(x.EvidenceReference,500)};
        }).ToArray();
        return offer with {CompanyKey=Key(offer.CompanyKey),CompanyName=company,ScopeKey=Key(offer.ScopeKey),SourceReference=reference,
            RatingSourceReference=offer.RatingSourceReference is null?null:Clean(offer.RatingSourceReference,500),Extras=extras,Issues=issues};
    }
    private static void ValidateTax(string basis,decimal? vat)
    {
        Member(basis,["net","gross","unknown"],"taxBasis");
        Range(vat,0,100,"vatPercent");
        if(basis!="gross"&&vat is not null)throw Invalid("Steuersatz nur bei Bruttobetrag.");
    }
    public static MarketComparisonRequest ValidateComparison(MarketComparisonRequest request)
    {
        Member(request.Region,Regions,"region");Member(request.Service,Services,"service");
        if(request.MaxAgeDays is <1 or >365)throw Invalid("Maximales Angebotsalter 1–365 Tage.");
        return request with {ScopeKey=Key(request.ScopeKey)};
    }
    private static (decimal? Hourly,decimal? Monthly,string? Reason) Normalize(CompetitorOffer o,MarketComparisonRequest q,DateOnly asOf)
    {
        if(o.ObservedOn<asOf.AddDays(-q.MaxAgeDays)||o.ObservedOn>asOf||o.ValidUntil<asOf)return(null,null,"expired_or_old");
        if(o.MaterialsIncluded is null||o.TravelIncluded is null)return(null,null,"scope_unknown");
        if(o.MaterialsIncluded!=q.MaterialsIncluded||o.TravelIncluded!=q.TravelIncluded)return(null,null,"scope_mismatch");
        if(o.TaxBasis=="unknown"||o.TaxBasis=="gross"&&o.VatPercent is null)return(null,null,"tax_unknown");
        if(o.MonthlyPersonHours is not decimal hours)return(null,null,"hours_unknown");
        var amount=o.TaxBasis=="gross"?o.Amount/(1+o.VatPercent!.Value/100m):o.Amount;
        decimal total;
        switch(o.Basis)
        {
            case "hour":
                if(o.MinimumHoursPerVisit is null)return(null,null,"minimum_hours_unknown");
                if(o.MinimumHoursPerVisit>0&&o.MonthlyVisits is null)return(null,null,"visits_unknown");
                total=amount*Math.Max(hours,(o.MonthlyVisits??0)*o.MinimumHoursPerVisit.Value);break;
            case "month":total=amount;break;
            case "visit":
                if(o.MonthlyVisits is null)return(null,null,"visits_unknown");
                total=amount*o.MonthlyVisits.Value;break;
            default:
                if(o.MonthlyUnits is null)return(null,null,"quantity_unknown");
                total=amount*o.MonthlyUnits.Value;break;
        }
        // Scope flags describe the comparable BASE package. Explicit separate fees are disclosed below, not silently included.
        return(Money(total/hours),Money(total),null);
    }
    public static MarketComparison Compare(IReadOnlyList<CompetitorOfferView> offers,MarketComparisonRequest q,DateOnly today)
    {
        q=ValidateComparison(q);
        var rows=offers.Where(v=>v.Offer.Region==q.Region&&v.Offer.Service==q.Service&&v.Offer.ScopeKey==q.ScopeKey)
            .GroupBy(v=>v.Offer.CompanyKey,StringComparer.Ordinal)
            .Select(g=>g.OrderByDescending(x=>x.Offer.ObservedOn).ThenByDescending(x=>x.CreatedAtUtc).ThenBy(x=>x.Offer.RecordKey).First())
            .Where(v=>!v.Withdrawn)
            .Select(v=>{
                var o=v.Offer;var (hourly,monthly,reason)=Normalize(o,q,today);
                return new ComparedOffer(o.RecordKey,o.CompanyName,o.ObservedOn,hourly,monthly,o.ExtraTravelNetPerVisit,o.ExtraMaterialsNetPerMonth,o.RatingStars,o.RatingCount,o.RatingObservedOn,o.RatingSourceReference,o.Extras,o.Issues,reason);
            }).OrderBy(x=>x.EffectiveHourlyNet is null).ThenBy(x=>x.EffectiveHourlyNet).ThenBy(x=>x.CompanyName,StringComparer.Ordinal).ToArray();
        var prices=rows.Where(x=>x.EffectiveHourlyNet.HasValue).Select(x=>x.EffectiveHourlyNet!.Value).Order().ToArray();
        var warnings=new List<string>();decimal? median=null;
        if(prices.Length<MinimumSampleSize)warnings.Add("insufficient_independent_comparable_offers");
        else median=prices.Length%2==1?prices[prices.Length/2]:Money((prices[prices.Length/2-1]+prices[prices.Length/2])/2m);
        warnings.Add("ratings_and_issues_are_context_not_price_multipliers");
        warnings.Add("base_scope_only_additional_charges_require_separate_review");
        return new(Version,today,prices.Length,MinimumSampleSize,prices.Length>0?prices[0]:null,median,prices.Length>0?prices[^1]:null,rows,warnings);
    }
    public static PricingRecommendation Recommend(PricingCalculation calc,MarketComparison market,int currentRevision)
    {
        var reasons=new List<string>(calc.Result.Warnings);
        var rate=calc.Result.BaseHourlyNet;
        var median=market.MedianHourlyNet;
        var status=calc.Result.State switch {"below_minimum"=>"raise_or_reduce_scope","incomplete"=>"complete_inputs","review"=>"manual_review",_=>"manual_review"};
        if(calc.Result.ProfileRevision!=currentRevision){status="recalculate";reasons.Add("profile_revision_changed");}
        else if(median is null)reasons.Add("market_sample_insufficient");
        else if(rate>median)reasons.Add("above_comparable_market_median");
        else if(rate<median)reasons.Add("below_comparable_market_median");
        reasons.Add("no_automatic_price_change");
        return new(calc.Id,calc.Result.ProfileRevision,calc.Result.ProposedNet,calc.Result.MinimumNet,rate,median,rate-median,status,reasons);
    }
    private static PricingFailure Invalid(string message)=>new(400,message);
}
