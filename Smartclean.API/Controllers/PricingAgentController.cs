using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.Contracts.DTO.PricingAgent;
using Smartclean.Domain.Constants;

namespace Smartclean.API.Controllers;

[ApiController]
[Route("api/pricing-agent")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=AppRoles.SuperAdmin)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[RequestSizeLimit(131072)]
public sealed class PricingAgentController(IPricingAgent agent):ControllerBase
{
    private string Actor=>User.FindFirstValue(ClaimTypes.NameIdentifier)??"";
    private ObjectResult Failure(PricingFailure e)=>StatusCode(e.Status,new {statusCode=e.Status,statusMessage=e.Message});

    /// <summary>Kalkulationsprofil anzeigen</summary>
    /// <remarks>**Deutsch**: Nicht konfigurierte Werte bleiben null; keine vorgegebenen Geschäftspreise.</remarks>
    [HttpGet("profile")]
    [ProducesResponseType<PricingProfile>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        try {return Ok(await agent.ProfileAsync(ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulationsprofil versionieren</summary>
    /// <remarks>**Deutsch**: Explizite Kosten, Margen und Einführungspreise; aktuelle Revision erforderlich.</remarks>
    [HttpPut("profile")]
    [ProducesResponseType<PricingProfile>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> SetProfile(CancellationToken ct, PricingProfileRequest request)
    {
        try {return Ok(await agent.SetProfileAsync(request,Actor,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulation ohne Speicherung prüfen</summary>
    /// <remarks>**Deutsch**: Deterministische Monatskalkulation mit Basis- und Zusatzleistungen; fehlende Werte bleiben offen.</remarks>
    [HttpPost("calculations/preview")]
    [ProducesResponseType<PricingResult>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Preview(CancellationToken ct, PricingScenario request)
    {
        try {return Ok(await agent.PreviewAsync(request,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulationsentwurf speichern</summary>
    /// <remarks>**Deutsch**: Unveränderlicher Entwurf mit Profilrevision, Kosten und Preis; keine Angebotsübermittlung.</remarks>
    [HttpPost("calculations")]
    [ProducesResponseType<PricingCalculation>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Save(CancellationToken ct, PricingScenario request)
    {
        try {return Ok(await agent.SaveAsync(request,Actor,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulationsentwurf anzeigen</summary>
    /// <remarks>**Deutsch**: Gespeicherte Eingaben, Berechnung und Entscheidung.</remarks>
    [HttpGet("calculations/{id:guid}")]
    [ProducesResponseType<PricingCalculation>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Get(CancellationToken ct, Guid id)
    {
        try {return Ok(await agent.GetAsync(id,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulationen auflisten</summary>
    /// <remarks>**Deutsch**: Seitenweise historische Entwürfe.</remarks>
    [HttpGet("calculations")]
    [ProducesResponseType<PricingPage<PricingCalculation>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> List(CancellationToken ct, [FromQuery] int pageNumber=1,[FromQuery] int pageSize=20)
    {
        try {return Ok(await agent.ListAsync(pageNumber,pageSize,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Kalkulation manuell entscheiden</summary>
    /// <remarks>**Deutsch**: Freigabe nur bei aktuellem Profil, vollständigen Angaben und eingehaltenen Mindestmargen; kein Versand.</remarks>
    [HttpPut("calculations/{id:guid}/decision")]
    [ProducesResponseType<PricingCalculation>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Decide(CancellationToken ct, Guid id,PricingDecisionRequest request)
    {
        try {return Ok(await agent.DecideAsync(id,request,Actor,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Fiktives Vergleichsangebot erfassen</summary>
    /// <remarks>**Deutsch**: Strukturierte, manuell überprüfte Daten mit Netto- oder Bruttobasis, Gültigkeit, Zusatzleistungen und belegten Bewertungshinweisen.</remarks>
    [HttpPost("offers")]
    [ProducesResponseType<CompetitorOfferView>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> StoreOffer(CancellationToken ct, CompetitorOffer request)
    {
        try {return Ok(await agent.StoreOfferAsync(request,Actor,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Vergleichsangebot anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt Originalangaben und Rückzugsstatus.</remarks>
    [HttpGet("offers/{id:guid}")]
    [ProducesResponseType<CompetitorOfferView>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> GetOffer(CancellationToken ct, Guid id)
    {
        try {return Ok(await agent.GetOfferAsync(id,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Vergleichsangebote auflisten</summary>
    /// <remarks>**Deutsch**: Seitenweise private Testangebote; keine externe Abfrage.</remarks>
    [HttpGet("offers")]
    [ProducesResponseType<PricingPage<CompetitorOfferView>>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Offers(CancellationToken ct, [FromQuery] int pageNumber=1,[FromQuery] int pageSize=20)
    {
        try {return Ok(await agent.OffersAsync(pageNumber,pageSize,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Vergleichsangebot zurückziehen</summary>
    /// <remarks>**Deutsch**: Aus dem Vergleich entfernen; kein Wiederaufleben älterer Angebote.</remarks>
    [HttpPut("offers/{id:guid}/withdraw")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Withdraw(CancellationToken ct, Guid id)
    {
        try {await agent.WithdrawOfferAsync(id,Actor,ct);return NoContent();}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Vergleichbare Marktangebote auswerten</summary>
    /// <remarks>**Deutsch**: Gleiche Region, Leistung und Umfang; Netto-Stundenäquivalent, Median erst ab drei unabhängigen vergleichbaren Firmen.</remarks>
    [HttpPost("market/compare")]
    [ProducesResponseType<MarketComparison>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Compare(CancellationToken ct, MarketComparisonRequest request)
    {
        try {return Ok(await agent.CompareAsync(request,ct));}
        catch(PricingFailure e){return Failure(e);}
    }

    /// <summary>Preisempfehlung mit Marktvergleich</summary>
    /// <remarks>**Deutsch**: Erklärbare Hinweise aus Kalkulation und Marktangeboten; Sterne ändern keine Preise, keine automatische Freigabe.</remarks>
    [HttpGet("calculations/{id:guid}/recommendation")]
    [ProducesResponseType<PricingRecommendation>(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Recommend(CancellationToken ct, Guid id,[FromQuery] int maxAgeDays=90)
    {
        try {return Ok(await agent.RecommendAsync(id,maxAgeDays,ct));}
        catch(PricingFailure e){return Failure(e);}
    }
}
