using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.API.Helper;

namespace Smartclean.API.Controllers.CleanCheck;

[Route("api/cleancheck")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AllRoles)]
public sealed class EvaluationsController(IEvaluationWorkflow workflow) : CleanCheckControllerBase
{
    /// <summary>Fällige Wochen- und Monatsbewertungen anzeigen</summary>
    /// <remarks>**Deutsch**: Zeigt pro berechtigtem Vertragsstandort, ob der gewählte abgeschlossene Zeitraum bereits bewertet wurde. Ohne periodStart gilt der letzte abgeschlossene Zeitraum. Wochenbewertung (kind=0) freiwillig, in der Folgewoche möglich. Monatsbewertung (kind=1) erforderlich für den späteren Monatsbericht; verspätete Bewertungen bleiben möglich.</remarks>
    [HttpGet("evaluation-schedule")]
    [Authorize(Roles = Planners)]
    public async Task<IActionResult> Schedule([FromQuery] EvaluationScheduleParams parameters, CancellationToken ct) =>
        Result(await workflow.ScheduleAsync(Actor, parameters, ct));

    /// <summary>Bewertungen eines Standorts anzeigen</summary>
    /// <remarks>**Deutsch**: Kunden und Administratoren sehen die Bewertungen des zugänglichen Standorts. Mitarbeiter sehen nur Zeiträume, in denen sie selbst eine abgeschlossene Reinigung bestätigt haben; keine Kundenidentität oder Veröffentlichungsdaten.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/evaluations")]
    public async Task<IActionResult> List(int companyId, int locationId, [FromQuery] EvaluationPageParams parameters, CancellationToken ct) =>
        Result(await workflow.ListAsync(Actor, companyId, locationId, parameters, ct));

    /// <summary>Wochen- oder Monatsbewertung abgeben</summary>
    /// <remarks>**Deutsch**: Nur freigegebene Kunden mit Standortzugriff. Pro Standort und Zeitraum ist eine Bewertung möglich. 1 bis 5 Sterne; monatlich zusätzlich Sauberkeit, Gründlichkeit und Checkliste. Privater Kommentar bleibt intern. Nur monatlich kann mit ausdrücklicher Einwilligung ein separater öffentlicher Kommentar vorgeschlagen werden.</remarks>
    [HttpPost("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/evaluations")]
    [Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Submit(int companyId, int locationId, [FromBody] EvaluationWriteDTO dto, CancellationToken ct) =>
        Result(await workflow.SubmitAsync(Actor, companyId, locationId, dto, ct));

    /// <summary>Öffentliche Bewertung freigeben oder zurückziehen</summary>
    /// <remarks>**Deutsch**: Administratoren prüfen und veröffentlichen ausschließlich Monatsbewertungen mit Einwilligung. Kunden dürfen nur ihre eigene Einwilligung zurückziehen. Ausblenden entfernt den öffentlichen Kommentar, lässt die interne Bewertung aber unverändert. Aktuelle revision erforderlich.</remarks>
    [HttpPut("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/evaluations/{evaluationId:int:min(1)}/publication")]
    [Authorize(Roles = Planners)]
    public async Task<IActionResult> Publication(int companyId, int locationId, int evaluationId, [FromBody] EvaluationPublicationDTO dto, CancellationToken ct) =>
        Result(await workflow.PublicationAsync(Actor, companyId, locationId, evaluationId, dto, ct));
}

[Route("api/cleancheck/public")]
public sealed class PublicReviewsController(IEvaluationWorkflow workflow, PublicReviewQr qr) : CleanCheckControllerBase
{
    /// <summary>Öffentliche Smartclean-Bewertungen anzeigen</summary>
    /// <remarks>**Deutsch**: Ohne Anmeldung lesbar. Gibt ausschließlich freigegebene anonymisierte Monatsbewertungen, Sterne, ausdrücklich zur Veröffentlichung bestimmten Kommentar und Durchschnitt zurück. Hier kann kein Besucher eine Bewertung abgeben.</remarks>
    [HttpGet("reviews")]
    [AllowAnonymous]
    public async Task<IActionResult> Reviews([FromQuery] EvaluationPageParams parameters, CancellationToken ct) =>
        Result(await workflow.PublicAsync(parameters, ct));

    /// <summary>Gemeinsamen QR-Code für die Bewertungsseite herunterladen</summary>
    /// <remarks>**Deutsch**: Liefert einen einzigen QR-Code als PNG für alle Unternehmen. Ziel ist die konfigurierte HTTPS-Frontendseite /bewertungen mit späterer Anmeldung und Registrierung. Keine Kunden-, Vertrags- oder Standortkennungen im QR-Code.</remarks>
    [HttpGet("reviews/qr")]
    [AllowAnonymous]
    [Produces("image/png")]
    [ProducesResponseType(typeof(FileContentResult), 200)]
    [ProducesResponseType(503)]
    public IActionResult QrImage() => qr.Image is { } png
        ? File(png, "image/png", "smartclean-bewertungen.png")
        : StatusCode(503, new ResponseAPI(503, "Bewertungsseite nicht konfiguriert"));
}
