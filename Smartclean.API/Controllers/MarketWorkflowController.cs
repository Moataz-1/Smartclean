using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.API.Controllers;

public sealed partial class MarketIntelligenceController
{
    private async Task<IActionResult> MarketResult<T>(Func<Task<T>> work)
    {
        try { return Ok(await work()); }
        catch(MarketFailure e) { return Failure(e); }
    }

    private async Task<IActionResult> MarketWrite(Func<Task> work)
    {
        try { await work(); return NoContent(); }
        catch(MarketFailure e) { return Failure(e); }
    }

    /// <summary>Strukturierte negative Bewertung erfassen</summary>
    /// <remarks>**Deutsch**: Erfasst ein fiktives schriftliches Signal mit 1–4 Sternen und geprüften Kategorien; keine Autorenprofile oder Rohbewertung. Nur synthetische Quellen mit Ableitungsfreigabe.</remarks>
    [HttpPost("reviews")]
    [ProducesResponseType<MarketRecordedEvidence>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(409)]
    public Task<IActionResult> RecordReview(MarketReviewRequest request,CancellationToken ct) =>
        MarketResult(()=>Workflow.RecordReviewAsync(request,Actor,ct));

    /// <summary>Geprüfte negative Signale anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt nur aktuell freigegebene synthetische Signale mit Quelle und Ablaufdatum, maximal 50 pro Seite. Keine Rückschlüsse auf anonyme Bewertende.</remarks>
    [HttpGet("reviews")]
    [ProducesResponseType<MarketPage<MarketReviewSignal>>(200)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Reviews(CancellationToken ct,[FromQuery] string? regionCode=null,
        [FromQuery,Range(1,10000)] int pageNumber=1,[FromQuery,Range(1,50)] int pageSize=20) =>
        MarketResult(()=>Workflow.ReviewsAsync(regionCode,pageNumber,pageSize,ct));

    /// <summary>Marktbeobachtungen und Handlungsempfehlungen berechnen</summary>
    /// <remarks>**Deutsch**: Zählt belegte Kategorien und eindeutige Wettbewerber im angegebenen Zeitraum (toExclusive ist exklusiv). Die Stichprobe ist nicht repräsentativ; Empfehlungen sind keine bestätigten Tatsachen.</remarks>
    [HttpGet("analysis")]
    [ProducesResponseType<MarketAnalysis>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Analysis([FromQuery] DateOnly from,[FromQuery] DateOnly toExclusive,
        CancellationToken ct,[FromQuery] string? regionCode=null) =>
        MarketResult(()=>Workflow.AnalyzeMarketAsync(regionCode,from,toExclusive,ct));

    /// <summary>Geprüfte Akquise-Kandidaten importieren</summary>
    /// <remarks>**Deutsch**: Importiert ausschließlich synthetische Geschäftsdaten mit bestätigter Herkunft, UUIDs und maximal 50 Datensätzen. Restaurants, Hotels und ungeeignete Großaufträge sind ausgeschlossen. Keine Kontaktaufnahme oder automatische Kundenanlage.</remarks>
    [HttpPost("leads/import")]
    [ProducesResponseType<MarketImportResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(409)]
    public Task<IActionResult> ImportLeads(MarketImportRequest request,CancellationToken ct) =>
        MarketResult(()=>Workflow.ImportLeadsAsync(request,Actor,ct));

    /// <summary>Akquise-Kandidaten mit nachvollziehbarer Priorisierung auflisten</summary>
    /// <remarks>**Deutsch**: Liefert Standort-Leads und die Anzahl eindeutiger Unternehmen. Der Score v1 von 0 bis 100 besteht aus fünf belegten Komponenten; kein Abschlusswahrscheinlichkeitswert. Gesperrte Kontakte werden nicht empfohlen.</remarks>
    [HttpGet("leads")]
    [ProducesResponseType<MarketLeadPage>(200)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Leads(CancellationToken ct,[FromQuery] string? regionCode=null,
        [FromQuery,Range(1,10000)] int pageNumber=1,[FromQuery,Range(1,50)] int pageSize=20) =>
        MarketResult(()=>Workflow.LeadsAsync(regionCode,pageNumber,pageSize,ct));

    /// <summary>Bedarf und Kapazität eines Kandidaten belegen</summary>
    /// <remarks>**Deutsch**: Erfasst überprüfte synthetische Bedarf- und Kapazitätsmerkmale mit eindeutiger Belegkennung; unbekannte Merkmale bleiben unbekannt. Optional nur ausdrücklich bestätigte fiktive Geschäftskontakte (.invalid und +49 000 …).</remarks>
    [HttpPost("leads/{leadId:long}/assessments")]
    [ProducesResponseType<MarketRecordedEvidence>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public Task<IActionResult> AssessLead(long leadId,MarketLeadAssessmentRequest request,CancellationToken ct) =>
        MarketResult(()=>Workflow.RecordAssessmentAsync(leadId,request,Actor,ct));

    /// <summary>Akquise-Status manuell ändern</summary>
    /// <remarks>**Deutsch**: Aktualisiert Status und Kontaktsperre mit aktueller Revision und dokumentiertem Grund. Kein Anruf oder E-Mail-Versand; Widersprüche bleiben gesperrt.</remarks>
    [HttpPut("leads/{leadId:long}/status")]
    [ProducesResponseType(204)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public Task<IActionResult> SetLeadStatus(long leadId,MarketLeadStatusRequest request,CancellationToken ct) =>
        MarketWrite(()=>Workflow.ChangeLeadStatusAsync(leadId,request,Actor,ct));

    /// <summary>Akquise-Statushistorie anzeigen</summary>
    /// <remarks>**Deutsch**: Liefert die dokumentierten Änderungen einschließlich Korrekturen und Sperren. Maximal 50 Einträge pro Seite.</remarks>
    [HttpGet("leads/{leadId:long}/history")]
    [ProducesResponseType<MarketPage<MarketLeadEvent>>(200)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    public Task<IActionResult> LeadHistory(long leadId,CancellationToken ct,
        [FromQuery,Range(1,10000)] int pageNumber=1,[FromQuery,Range(1,50)] int pageSize=20) =>
        MarketResult(()=>Workflow.LeadHistoryAsync(leadId,pageNumber,pageSize,ct));

    /// <summary>Freigegebenes synthetisches Vergleichsangebot erfassen</summary>
    /// <remarks>**Deutsch**: Erfasst strukturierte Angebotsdaten mit Preisbasis, Währung, Netto/Brutto, Fläche, Intervall und Vertragsdauer. Unbekannte Beträge sind null. Keine Rohdokumente oder automatischen Abrufe.</remarks>
    [HttpPost("offers")]
    [ProducesResponseType<MarketRecordedEvidence>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(409)]
    public Task<IActionResult> RecordOffer(MarketOfferRequest request,CancellationToken ct) =>
        MarketResult(()=>Workflow.RecordOfferAsync(request,Actor,ct));

    /// <summary>Vergleichsangebote anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt freigegebene strukturierte synthetische Angebote und Herkunft; maximal 50 pro Seite. Keine Vermischung von Netto und Brutto.</remarks>
    [HttpGet("offers")]
    [ProducesResponseType<MarketPage<MarketOfferObservation>>(200)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Offers(CancellationToken ct,[FromQuery] string? regionCode=null,
        [FromQuery,Range(1,10000)] int pageNumber=1,[FromQuery,Range(1,50)] int pageSize=20) =>
        MarketResult(()=>Workflow.OffersAsync(regionCode,pageNumber,pageSize,ct));

    /// <summary>Wochen- oder Monatsbericht aus gültigen Belegen erstellen</summary>
    /// <remarks>**Deutsch**: period=week beginnt am Montag; period=month am Monatsersten. Enthält eindeutige Akquise-Unternehmen, Stichprobe, Empfehlungen und vergleichbare Preisgruppen. Aktueller Datenstand; abgelaufene Belege werden nicht wieder angezeigt.</remarks>
    [HttpGet("reports")]
    [ProducesResponseType<MarketReport>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Reports([FromQuery] string period,[FromQuery] DateOnly start,CancellationToken ct,
        [FromQuery] string? regionCode=null) =>
        MarketResult(()=>Workflow.ReportAsync(period,start,regionCode,ct));

    /// <summary>Aufbewahrung abgelaufener Testbelege bereinigen</summary>
    /// <remarks>**Deutsch**: Löscht nicht mehr zulässige synthetische Belege und verwaiste Daten in einer Transaktion ohne Rückfall auf alte Daten. Keine produktiven Daten.</remarks>
    [HttpPost("retention")]
    [ProducesResponseType<MarketRetentionResult>(200)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Retention(CancellationToken ct) => MarketResult(()=>Workflow.RetainAsync(ct));

    /// <summary>Lokalen Wochenplan anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt den standardmäßig deaktivierten lokalen Testplan in Europe/Berlin. Kein externer Abruf.</remarks>
    [HttpGet("schedule")]
    [ProducesResponseType<MarketSchedule>(200)]
    [ProducesResponseType(403)]
    public Task<IActionResult> Schedule(CancellationToken ct) => MarketResult(()=>Workflow.GetScheduleAsync(ct));

    /// <summary>Lokalen Wochenplan einstellen</summary>
    /// <remarks>**Deutsch**: Wochentag 0=Sonntag, 1=Montag bis 6=Samstag; Stunde 0–23. Lokale Datenprüfung und Bereinigung, keine externe API oder Abrechnung.</remarks>
    [HttpPut("schedule")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    public Task<IActionResult> SetSchedule(MarketScheduleRequest request,CancellationToken ct) =>
        MarketWrite(()=>Workflow.SetScheduleAsync(request,ct));

    /// <summary>Fällige lokale Wochenprüfung ausführen</summary>
    /// <remarks>**Deutsch**: Führt den fälligen Wochenlauf idempotent aus. Gibt 204 zurück, wenn deaktiviert oder nicht fällig. Kein äußerer Datenabruf, keine automatische Werbung.</remarks>
    [HttpPost("schedule/run")]
    [ProducesResponseType<MarketCollectionRun>(200)]
    [ProducesResponseType(204)]
    [ProducesResponseType(403)]
    public async Task<IActionResult> RunSchedule(CancellationToken ct)
    {
        try
        {
            var result=await Workflow.RunWeeklyAsync(DateTime.UtcNow,ct);
            return result is null ? NoContent() : Ok(result);
        }
        catch(MarketFailure e) { return Failure(e); }
    }
}
