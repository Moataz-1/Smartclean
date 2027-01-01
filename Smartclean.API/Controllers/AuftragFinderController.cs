using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Contracts.DTO.AuftragFinder;
using Smartclean.Domain.Constants;

namespace Smartclean.API.Controllers;

[ApiController]
[Route("api/auftrag-finder")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=AppRoles.SuperAdmin)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[RequestSizeLimit(131072)]
public sealed class AuftragFinderController(IOpportunityFinder finder) : ControllerBase
{
    private string Actor=>User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
    private ObjectResult Failure(OpportunityFailure e)=>StatusCode(e.Status,new {statusCode=e.Status,statusMessage=e.Message});

    /// <summary>Katalog der Auftragssuche anzeigen</summary>
    /// <remarks>**Deutsch**: Nur synthetische Quellen; echte Plattformen sind deaktiviert.</remarks>
    [HttpGet("catalog")]
    [ProducesResponseType<OpportunityCatalog>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Catalog(CancellationToken ct)
    {
        try {return Ok(await finder.CatalogAsync(ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Auswahlkriterien anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt Vertragsdauer, Kapazität und Mindestfrist.</remarks>
    [HttpGet("criteria")]
    [ProducesResponseType<OpportunityCriteria>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Criteria(CancellationToken ct)
    {
        try {return Ok(await finder.CriteriaAsync(ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Auswahlkriterien ändern</summary>
    /// <remarks>**Deutsch**: Revision schützt vor konkurrierenden Änderungen; Kapazität darf unbekannt bleiben.</remarks>
    [HttpPut("criteria")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> ChangeCriteria(CancellationToken ct, OpportunityCriteriaRequest request)
    {
        try {await finder.SetCriteriaAsync(request,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Quellenfreigabe festlegen</summary>
    /// <remarks>**Deutsch**: Nur synthetische Quellen. Keine externe Abfrage.</remarks>
    [HttpPut("sources/{sourceCode}/policy")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Policy(CancellationToken ct, string sourceCode, OpportunityPolicyRequest request)
    {
        try {await finder.SetPolicyAsync(sourceCode,request,Actor,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Synthetische Ausschreibungen importieren</summary>
    /// <remarks>**Deutsch**: Bis zu 50 Testdatensätze; unveränderliche Erfassungskennung und Dublettenprüfung.</remarks>
    [HttpPost("opportunities/import")]
    [ProducesResponseType<OpportunityImportResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Import(CancellationToken ct, OpportunityImportRequest request)
    {
        try {return Ok(await finder.ImportAsync(request,Actor,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Ausschreibungen auflisten</summary>
    /// <remarks>**Deutsch**: Sortiert nach Eignung und regionaler Priorität; keine Preisberechnung.</remarks>
    [HttpGet("opportunities")]
    [ProducesResponseType<OpportunityPage<OpportunityView>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> List(CancellationToken ct, [FromQuery] string? region = null, [FromQuery] string? eligibility = null, [FromQuery] string? status = null, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        try {return Ok(await finder.ListAsync(region,eligibility,status,pageNumber,pageSize,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Ausschreibung anzeigen</summary>
    /// <remarks>**Deutsch**: Nur aktuelle, freigegebene Belege.</remarks>
    [HttpGet("opportunities/{id:long}")]
    [ProducesResponseType<OpportunityView>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Get(CancellationToken ct, long id)
    {
        try {return Ok(await finder.GetAsync(id,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Teilnahmevoraussetzungen prüfen</summary>
    /// <remarks>**Deutsch**: Manuelle Prüfung mit Beleg und Revision.</remarks>
    [HttpPut("opportunities/{id:long}/qualification")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Qualify(CancellationToken ct, long id, OpportunityQualificationRequest request)
    {
        try {await finder.QualifyAsync(id,request,Actor,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Bearbeitungsstatus ändern</summary>
    /// <remarks>**Deutsch**: Manueller Statuswechsel; keine Kontaktaufnahme oder Angebotsabgabe.</remarks>
    [HttpPut("opportunities/{id:long}/status")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> ChangeStatus(CancellationToken ct, long id, OpportunityStatusRequest request)
    {
        try {await finder.SetStatusAsync(id,request,Actor,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Bearbeitungsverlauf anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt Ereignisse freigegebener Belege.</remarks>
    [HttpGet("opportunities/{id:long}/history")]
    [ProducesResponseType<OpportunityPage<OpportunityEvent>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> History(CancellationToken ct, long id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        try {return Ok(await finder.HistoryAsync(id,pageNumber,pageSize,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Auftragsübersicht anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt Eignung und offene Fristen.</remarks>
    [HttpGet("summary")]
    [ProducesResponseType<OpportunitySummary>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        try {return Ok(await finder.SummaryAsync(ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Hinweise anzeigen</summary>
    /// <remarks>**Deutsch**: Nur aktuelle, nicht ausgeschlossene Ausschreibungen.</remarks>
    [HttpGet("alerts")]
    [ProducesResponseType<OpportunityPage<OpportunityAlert>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Alerts(CancellationToken ct, [FromQuery] bool? seen = null, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        try {return Ok(await finder.AlertsAsync(seen,pageNumber,pageSize,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Hinweis als gelesen markieren</summary>
    /// <remarks>**Deutsch**: Nur ein aktuell sichtbarer Hinweis.</remarks>
    [HttpPut("alerts/{id:long}/seen")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Acknowledge(CancellationToken ct, long id)
    {
        try {await finder.AcknowledgeAsync(id,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Anfrageentwurf vorbereiten</summary>
    /// <remarks>**Deutsch**: Nur geeignete vorgemerkte Ausschreibungen; kein Versand.</remarks>
    [HttpPost("opportunities/{id:long}/drafts")]
    [ProducesResponseType<OpportunityDraft>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> PrepareDraft(CancellationToken ct, long id, OpportunityDraftRequest request)
    {
        try {return Ok(await finder.PrepareDraftAsync(id,request,Actor,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Entwurf manuell entscheiden</summary>
    /// <remarks>**Deutsch**: Freigabe ist keine Übermittlung.</remarks>
    [HttpPut("drafts/{id:long}/decision")]
    [ProducesResponseType<OpportunityDraft>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> DecideDraft(CancellationToken ct, long id, OpportunityDraftDecisionRequest request)
    {
        try {return Ok(await finder.DecideDraftAsync(id,request,Actor,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Aktuelle Entwürfe anzeigen</summary>
    /// <remarks>**Deutsch**: Veraltete Beleg- und Filterrevisionen werden ausgeblendet.</remarks>
    [HttpGet("opportunities/{id:long}/drafts")]
    [ProducesResponseType<OpportunityPage<OpportunityDraft>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Drafts(CancellationToken ct, long id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        try {return Ok(await finder.DraftsAsync(id,pageNumber,pageSize,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Synthetische Analyse erzeugen</summary>
    /// <remarks>**Deutsch**: Deterministische Testanalyse mit Tageslimit; keine KI-Kosten oder Preiskalkulation.</remarks>
    [HttpPost("opportunities/{id:long}/analysis")]
    [ProducesResponseType<OpportunityAiResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(429)]
    [ProducesResponseType(502)]
    public async Task<IActionResult> Analyze(CancellationToken ct, long id, OpportunityAiRequest request)
    {
        try {return Ok(await finder.AnalyzeAsync(id,request,ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Zeitplan anzeigen</summary>
    /// <remarks>**Deutsch**: Täglicher Testlauf nach deutscher Ortszeit; standardmäßig deaktiviert.</remarks>
    [HttpGet("schedule")]
    [ProducesResponseType<OpportunitySchedule>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Schedule(CancellationToken ct)
    {
        try {return Ok(await finder.ScheduleAsync(ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Zeitplan ändern</summary>
    /// <remarks>**Deutsch**: Nur in der freigegebenen Entwicklungsumgebung.</remarks>
    [HttpPut("schedule")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> SetSchedule(CancellationToken ct, OpportunityScheduleRequest request)
    {
        try {await finder.SetScheduleAsync(request,ct);return NoContent();}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Fälligen Testlauf ausführen</summary>
    /// <remarks>**Deutsch**: Maximal ein abgeschlossener Lauf pro deutschem Kalendertag; kein externer Zugriff.</remarks>
    [HttpPost("runs/daily")]
    [ProducesResponseType<OpportunityRun>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(204)]
    public async Task<IActionResult> RunDaily(CancellationToken ct)
    {
        try {var result=await finder.RunDailyAsync(DateTime.UtcNow,ct); return result is null?NoContent():Ok(result);}
        catch(OpportunityFailure e){return Failure(e);}
    }

    /// <summary>Abgelaufene Belege bereinigen</summary>
    /// <remarks>**Deutsch**: Entfernt nicht mehr zulässige synthetische Belege mitsamt abhängigen Daten.</remarks>
    [HttpPost("retention")]
    [ProducesResponseType<OpportunityRetentionResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Retain(CancellationToken ct)
    {
        try {return Ok(await finder.RetainAsync(ct));}
        catch(OpportunityFailure e){return Failure(e);}
    }
}
