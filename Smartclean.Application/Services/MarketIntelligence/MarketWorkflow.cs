using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.Application.Services.MarketIntelligence;

public static class MarketWorkflow
{
    private static readonly string[] Categories = ["quality","punctuality","availability","communication","reliability","price","staff_turnover"];
    private static readonly string[] Statuses = ["new","verified","contact_planned","contacted","offer_created","negotiating","won","lost"];
    private static readonly string[] NeedValues = ["confirmed","none","unknown"];
    private static readonly string[] CapacityValues = ["fit","not_fit","unknown"];

    public static MarketEvidenceRequest Validate(MarketEvidenceRequest e)
    {
        if (e is null || e.OrganizationId <= 0 || e.SiteId <= 0 || e.RecordKey == Guid.Empty ||
            e.SourceCode != "synthetic" || !e.ConfirmSourceRights ||
            e.ObservedAt == default || e.ObservedAt > DateTimeOffset.UtcNow ||
            e.ObservedAt < DateTimeOffset.UtcNow.AddYears(-5))
            throw Invalid("Nur ausdrücklich freigegebene synthetische Belege mit gültigem Beobachtungsdatum.");
        return e with { SourceReference = MarketInput.Clean(e.SourceReference,700)!, ObservedAt = e.ObservedAt.ToUniversalTime() };
    }

    public static MarketReviewRequest Validate(MarketReviewRequest r)
    {
        if (r.Stars is < 1 or > 4 || r.Categories is null || r.Categories.Count is < 1 or > 7 ||
            r.Categories.Any(c => !Categories.Contains(c, StringComparer.Ordinal)) ||
            r.Categories.Distinct(StringComparer.Ordinal).Count() != r.Categories.Count)
            throw Invalid("Bewertung: 1–4 Sterne und eindeutige bekannte Kategorien.");
        return r with { Evidence = Validate(r.Evidence), Categories = r.Categories.Order(StringComparer.Ordinal).ToArray() };
    }

    public static MarketOfferRequest Validate(MarketOfferRequest r)
    {
        if (r.Amount is <= 0 or > 100000000 || r.AreaSquareMeters is <= 0 or > 100000000 ||
            r.ContractMonths is < 1 or > 120 || r.Currency is null || r.Currency.Length != 3 ||
            r.Currency.Any(c => c is < 'A' or > 'Z') ||
            r.TaxBasis is not ("net" or "gross" or "unknown") ||
            r.PriceBasis is not ("hour" or "month" or "visit" or "square_meter" or "fixed" or "unknown") ||
            r.Interval is not ("once" or "daily" or "weekly" or "monthly" or "yearly" or "unknown"))
            throw Invalid("Angebotsbetrag, Währung oder Vergleichsbasis ungültig.");
        if (r.Amount is decimal amount && decimal.Round(amount,2) != amount ||
            r.AreaSquareMeters is decimal area && decimal.Round(area,2) != area)
            throw Invalid("Maximal zwei Nachkommastellen.");
        return r with { Evidence=Validate(r.Evidence), Service=MarketInput.Clean(r.Service,250)! };
    }

    public static MarketLeadAssessmentRequest Validate(MarketLeadAssessmentRequest r)
    {
        if (!NeedValues.Contains(r.Need,StringComparer.Ordinal) || !CapacityValues.Contains(r.CapacityFit,StringComparer.Ordinal))
            throw Invalid("Bedarf oder Kapazität unbekannt; erlaubte Werte verwenden.");
        var email=MarketInput.Clean(r.PublicBusinessEmail,254,optional:true);
        // Only fictional contact details while synthetic-only. No contact actions.
        var phone=r.PublicBusinessPhone?.Trim();
        if (string.IsNullOrEmpty(phone)) phone=null;
        if ((email is not null || phone is not null) && !r.ConfirmBusinessContactRights ||
            (email is not null && (!System.Net.Mail.MailAddress.TryCreate(email,out var address) ||
                address is null || address.Address != email || !address.Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase))) ||
            (phone is not null && (phone.Length>25 || !phone.StartsWith("+49 000 ",StringComparison.Ordinal) ||
                phone[8..].Length<1 || !phone[8..].All(char.IsAsciiDigit))))
            throw Invalid("Nur ausdrücklich freigegebene fiktive Geschäftskontakte (.invalid, +49 000 …).");
        return r with { Evidence=Validate(r.Evidence),PublicBusinessEmail=email,PublicBusinessPhone=phone };
    }

    public static MarketLeadStatusRequest Validate(MarketLeadStatusRequest r)
    {
        if (r.Revision < 0 || !Statuses.Contains(r.Status,StringComparer.Ordinal))
            throw Invalid("Ungültiger Akquisestatus.");
        return r with { Reason=MarketInput.Clean(r.Reason,250)! };
    }

    public static void ValidateTransition(string oldStatus, bool blocked, MarketLeadStatusRequest next)
    {
        var oldIndex=Array.IndexOf(Statuses, oldStatus);
        var nextIndex=Array.IndexOf(Statuses, next.Status);
        // Corrections/backwards transitions are documented by an immutable event.
        // No skipping stages, except a documented loss or a backwards correction.
        if (oldIndex < 0 || nextIndex < 0 || (nextIndex > oldIndex+1 && next.Status != "lost"))
            throw new MarketFailure(409,"Akquisestatus darf nicht übersprungen werden.");
        if (blocked && !next.ContactBlocked)
            throw new MarketFailure(409,"Kontaktsperre bleibt bestehen; Freigabe erfordert gesonderte Prüfung.");
        if (next.ContactBlocked && next.Status != oldStatus && next.Status is ("contact_planned" or "contacted" or "offer_created" or "negotiating"))
            throw new MarketFailure(409,"Keine Kontaktaufnahme bei Kontaktsperre.");
    }

    public static string Recommendation(string category) => category switch
    {
        "quality" => "Reinigungs-Checklisten und dokumentierte Qualitätskontrollen anbieten.",
        "punctuality" => "Verlässliche Zeitfenster und gemeldete Abweichungen anbieten.",
        "availability" => "Erreichbarkeit und klare Reaktionszeiten kommunizieren.",
        "communication" => "Feste Ansprechpartner und nachvollziehbare Rückmeldungen anbieten.",
        "reliability" => "Vertretung und Ausfallmanagement nachvollziehbar zusichern.",
        "price" => "Leistungsumfang und Preisbasis transparent vergleichen.",
        "staff_turnover" => "Konstante verantwortliche Mitarbeitende und Vertretung benennen.",
        _ => throw Invalid("Unbekannte Kategorie.")
    };

    public static void ValidateWindow(DateOnly from, DateOnly toExclusive)
    {
        if (from.Year < 2000 || toExclusive.Year > 9998 || toExclusive <= from || toExclusive.DayNumber-from.DayNumber > 366)
            throw Invalid("Zeitraum: höchstens 366 Tage und exklusives Ende.");
    }

    public static DateOnly ReportEnd(string period, DateOnly start)
    {
        if (start.Year is < 2000 or > 9997) throw Invalid("Ungültiger Berichtsbeginn.");
        return period switch
        {
            "week" when start.DayOfWeek == DayOfWeek.Monday => start.AddDays(7),
            "month" when start.Day == 1 => start.AddMonths(1),
            _ => throw Invalid("Wochenbericht beginnt am Montag; Monatsbericht am Monatsersten.")
        };
    }

    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek+6)%7));
    private static MarketFailure Invalid(string message) => new(400,message);
}
