using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;
using Smartclean.Domain.Constants;

namespace Smartclean.API.Controllers;

[ApiController]
[Route("api/market-intelligence")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.SuperAdmin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(131072)]
public sealed partial class MarketIntelligenceController(IMarketIntelligence market) : ControllerBase
{
    private IMarketIntelligence Workflow => market;
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private ObjectResult Failure(MarketFailure e) =>
        StatusCode(e.Status, new { statusCode = e.Status, statusMessage = e.Message });

    /// <summary>Marktgebiete, Branchen und Datenquellen anzeigen</summary>
    /// <remarks>**Deutsch**: Liefert die Suchgebiete (Gifhorn zuerst), zulässige Branchen und den aktuellen Freigabestatus der Datenquellen. Vor einem Import verwenden.</remarks>
    [HttpGet("catalog")]
    [ProducesResponseType<MarketCatalog>(200)]
    public async Task<IActionResult> Catalog(CancellationToken ct) => Ok(await market.GetCatalogAsync(ct));

    /// <summary>Manuelle Datenquelle freigeben oder sperren</summary>
    /// <remarks>**Deutsch**: Erstellt eine neue, zeitlich begrenzte Quellenfreigabe. Nur manual oder synthetic, nur nach Konfigurationsfreigabe. Frühere Nachweise werden bei einer neuen Version nicht mehr angezeigt; es ist eine erneute Prüfung mit neuer Datensatzkennung erforderlich. Keine externe Abfrage.</remarks>
    [HttpPut("sources/{sourceCode}/policy")]
    [ProducesResponseType(204)]
    [ProducesResponseType(403)]
    public async Task<IActionResult> SetPolicy(string sourceCode, MarketPolicyRequest request, CancellationToken ct)
    {
        try { await market.SetPolicyAsync(sourceCode, request, Actor, ct); return NoContent(); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>Wettbewerberdaten manuell importieren</summary>
    /// <remarks>**Deutsch**: Erfasst bis zu 50 bestätigte Geschäftsdaten mit Herkunftsnachweis. organizationKey bleibt für alle Standorte einer Firma gleich, siteKey identifiziert einen Standort und recordKey einen unveränderlichen Importdatensatz. Für korrigierte oder erneut geprüfte Angaben eine neue recordKey verwenden. Keine automatische Zusammenführung und kein Webabruf.</remarks>
    [HttpPost("competitors/import")]
    [ProducesResponseType<MarketImportResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Import(MarketImportRequest request, CancellationToken ct)
    {
        try { return Ok(await market.ImportAsync(request, Actor, ct)); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>CSV-Datei vor dem Import prüfen</summary>
    /// <remarks>**Deutsch**: Prüft die Struktur und höchstens 50 Zeilen einer CSV-Eingabe ohne Speicherung. Kommagetrennte Kopfzeile: organizationKey,siteKey,recordKey,name,sectorCode,regionCode,siteLabel,city,website,services,sourceReference. Die endgültige Rechte- und Dublettenprüfung findet beim tatsächlichen Import statt.</remarks>
    [HttpPost("competitors/csv-preview")]
    [ProducesResponseType<MarketImportRequest>(200)]
    [ProducesResponseType(400)]
    public IActionResult PreviewCsv(MarketCsvRequest request)
    {
        try { return Ok(MarketInput.ParseCsv(request)); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>Bestätigte CSV-Daten importieren</summary>
    /// <remarks>**Deutsch**: Importiert die bestätigten CSV-Zeilen in einer Transaktion. Bei einer fehlerhaften Zeile wird nichts gespeichert. Vorher csv-preview zur Prüfung verwenden.</remarks>
    [HttpPost("competitors/csv-import")]
    [ProducesResponseType<MarketImportResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> ImportCsv(MarketCsvRequest request, CancellationToken ct)
    {
        try { return Ok(await market.ImportAsync(MarketInput.ParseCsv(request), Actor, ct)); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>Wettbewerber auflisten</summary>
    /// <remarks>**Deutsch**: Liefert eindeutige Unternehmen mit Standortanzahl, Herkunft und Ablaufdatum, sortiert nach regionaler Priorität. Optional nach regionCode und aktivem Status filtern. Maximal 50 Unternehmen pro Seite. Abgelaufene oder gesperrte Daten werden ausgeblendet.</remarks>
    [HttpGet("competitors")]
    [ProducesResponseType<MarketPage<MarketCompetitor>>(200)]
    public async Task<IActionResult> Competitors(CancellationToken ct, [FromQuery] string? regionCode = null,
        [FromQuery] bool? active = null, [FromQuery, Range(1,10000)] int pageNumber = 1,
        [FromQuery, Range(1,50)] int pageSize = 20)
    {
        try { return Ok(await market.GetCompetitorsAsync(regionCode, active, pageNumber, pageSize, ct)); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>Standorte eines Wettbewerbers anzeigen</summary>
    /// <remarks>**Deutsch**: Liefert die bestätigten Standorte des ausgewählten Unternehmens mit Region und Quellenbeleg. Maximal 50 Standorte pro Seite.</remarks>
    [HttpGet("competitors/{id:long}/sites")]
    [ProducesResponseType<MarketPage<MarketSite>>(200)]
    [ProducesResponseType(404)]
    public async Task<IActionResult> Sites([Range(typeof(long),"1","9223372036854775807")] long id, CancellationToken ct,
        [FromQuery, Range(1,10000)] int pageNumber = 1, [FromQuery, Range(1,50)] int pageSize = 20)
    {
        var result = await market.GetSitesAsync(id, pageNumber, pageSize, ct);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Wettbewerber aktivieren oder deaktivieren</summary>
    /// <remarks>**Deutsch**: Ändert die interne Markierung active. Die aktuelle revision muss übergeben werden, damit gleichzeitige Änderungen nicht überschrieben werden. Daten und Herkunft bleiben erhalten.</remarks>
    [HttpPut("competitors/{id:long}/active")]
    [ProducesResponseType(204)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> SetActive([Range(typeof(long),"1","9223372036854775807")] long id, MarketCompetitorStatus request, CancellationToken ct)
    {
        try { await market.SetActiveAsync(id, request, ct); return NoContent(); }
        catch (MarketFailure e) { return Failure(e); }
    }

    /// <summary>Synthetische KI-Auswertung testen</summary>
    /// <remarks>**Deutsch**: Testet eine feste fiktive Beobachtung, ohne echte Unternehmensdaten oder externe KI-Anfrage. idempotencyKey verhindert eine doppelte Reservierung. Standardmäßig gesperrt; das konfigurierte Tageslimit wird atomar geprüft.</remarks>
    [HttpPost("ai/synthetic-test")]
    [ProducesResponseType<MarketAiResult>(200)]
    [ProducesResponseType(403)]
    [ProducesResponseType(429)]
    [ProducesResponseType(503)]
    public async Task<IActionResult> Analyze(MarketAiRequest request, CancellationToken ct)
    {
        try { return Ok(await market.AnalyzeFixtureAsync(request.IdempotencyKey, ct)); }
        catch (MarketFailure e) { return Failure(e); }
    }
}
