using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;

namespace Smartclean.API.Controllers.CleanCheck;

[Route("api/cleancheck")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=AllRoles)]
public sealed class CleanCheckDashboardController(ICleanCheckDashboard dashboard) : CleanCheckControllerBase
{
    /// <summary>Persönliche CleanCheck-Übersicht anzeigen</summary>
    /// <remarks>**Deutsch**: Übersicht zum heutigen deutschen Kalendertag mit berechtigten Standorten, Reinigungsstand, offenen Reklamationen, letzter Monatsbewertung und ungelesenen Meldungen. Optional nach Unternehmen filtern. Finanzübersicht des letzten abgeschlossenen Kalendermonats ausschließlich für Administratoren, nur aus geschlossenen Finanzperioden. Keine personenbezogenen Daten anderer Nutzer.</remarks>
    [HttpGet("me/dashboard")]
    public async Task<IActionResult> Overview([FromQuery] DashboardParams parameters,CancellationToken ct)=>
        Result(await dashboard.DashboardAsync(Actor,parameters,ct));
}

[Route("api/cleancheck/companies/{companyId:int:min(1)}/audit-history")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=Administrators)]
public sealed class CleanCheckAuditController(ICleanCheckDashboard dashboard) : CleanCheckControllerBase
{
    /// <summary>Dokumentierten Unternehmensverlauf anzeigen</summary>
    /// <remarks>**Deutsch**: Administrator erhält eine chronologische, seitenweise Übersicht dokumentierter fachlicher Ereignisse: Plan erstellt/genehmigt, Reinigung begonnen/abgeschlossen, Mitarbeiterbestätigung, Bewertung, Reklamationsverlauf, Büroprüfung, Finanzmonat geschlossen, Bericht archiviert und Prämie berechnet/genehmigt. Zeitraum höchstens 366 Tage; ohne Zeitraum die letzten 30 Kalendertage. Kein vollständiges technisches Änderungsprotokoll; historische Ereignisse ohne gespeicherte Kennung bleiben anonym.</remarks>
    [HttpGet]
    public async Task<IActionResult> History(int companyId,[FromQuery] AuditHistoryParams parameters,CancellationToken ct)=>
        Result(await dashboard.HistoryAsync(Actor,companyId,parameters,ct));
}
