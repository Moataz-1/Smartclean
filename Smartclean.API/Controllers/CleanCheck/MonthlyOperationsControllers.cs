using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;

namespace Smartclean.API.Controllers.CleanCheck;

[Route("api/cleancheck/companies/{companyId:int:min(1)}")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=Planners)]
public sealed class MonthlyReportsController(IMonthlyOperations monthly) : CleanCheckControllerBase
{
    /// <summary>Archivierte Monatsberichte eines Unternehmens auflisten</summary>
    /// <remarks>**Deutsch**: Kunden sehen ausschließlich archivierte Berichte ihrer freigegebenen Standorte. Kein Personal- oder Finanzdetail.</remarks>
    [HttpGet("monthly-reports")]
    public async Task<IActionResult> List(int companyId,[FromQuery] EvaluationPageParams p,CancellationToken ct)=>Result(await monthly.ReportsAsync(Actor,companyId,p,ct));

    /// <summary>Archivierten Monatsbericht anzeigen</summary>
    /// <remarks>**Deutsch**: Unveränderlicher Bericht mit Bewertung, Reinigungstagen, Aufgaben, Reklamationen und Büroprüfung.</remarks>
    [HttpGet("monthly-reports/{reportId:int:min(1)}")]
    public async Task<IActionResult> Detail(int companyId,int reportId,CancellationToken ct)=>Result(await monthly.ReportAsync(Actor,companyId,reportId,false,ct));

    /// <summary>Monatsbericht als PDF herunterladen</summary>
    /// <remarks>**Deutsch**: Geschützter Download der archivierten PDF-Datei, nur für berechtigte Kunden und Administratoren.</remarks>
    [HttpGet("monthly-reports/{reportId:int:min(1)}/pdf")]
    public async Task<IActionResult> Pdf(int companyId,int reportId,CancellationToken ct)
    {
        var r=await monthly.ReportAsync(Actor,companyId,reportId,true,ct);
        return r.Data is byte[] bytes?File(bytes,"application/pdf","SmartClean-Monatsbericht.pdf"):Result(r);
    }

    /// <summary>Monatsbericht archivieren</summary>
    /// <remarks>**Deutsch**: Administrator erstellt einmalig den Bericht je Standort und abgeschlossenem Monat. Pflicht-Monatsbewertung muss vorliegen. PDF wird archiviert; E-Mail nur bei Einwilligung.</remarks>
    [HttpPost("locations/{locationId:int:min(1)}/monthly-reports")]
    [Authorize(Roles=Administrators)]
    public async Task<IActionResult> Create(int companyId,int locationId,[FromBody] ReportMonthDTO d,CancellationToken ct)=>Result(await monthly.CreateReportAsync(Actor,companyId,locationId,d,ct));

    /// <summary>Eigene E-Mail-Berichtseinstellung anzeigen</summary>
    /// <remarks>**Deutsch**: Standardmäßig bleiben Berichte im Programm. Kunde kann je Unternehmen den eigenen E-Mail-Versand aktivieren.</remarks>
    [HttpGet("report-email-preference")]
    [Authorize(Roles=AppRoles.Customer)]
    public async Task<IActionResult> Preference(int companyId,CancellationToken ct)=>Result(await monthly.PreferenceAsync(Actor,companyId,null,ct));

    /// <summary>E-Mail-Versand zukünftiger Monatsberichte einstellen</summary>
    /// <remarks>**Deutsch**: Explizite Einwilligung für PDF per E-Mail. Widerruf verhindert noch nicht versandte E-Mails. Berichte bleiben im Programm.</remarks>
    [HttpPut("report-email-preference")]
    [Authorize(Roles=AppRoles.Customer)]
    public async Task<IActionResult> ChangePreference(int companyId,[FromBody] ReportPreferenceDTO d,CancellationToken ct)=>Result(await monthly.PreferenceAsync(Actor,companyId,d.EmailEnabled,ct));
}

[Route("api/cleancheck")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=AllRoles)]
public sealed class MonthlyBonusesController(IMonthlyOperations monthly) : CleanCheckControllerBase
{
    /// <summary>Prämie aus abgeschlossenem Standort-Finanzmonat berechnen</summary>
    /// <remarks>**Deutsch**: Administrator berechnet einmalig die Prämie. Maximal 20 Prozent des positiven Gewinns vor Ertragsteuern und Prämie. Finanzmonat muss abgeschlossen sein, Monatsbericht vorhanden. Aufteilung nach tatsächlichen unterschriebenen Reinigungen.</remarks>
    [HttpPost("companies/{companyId:int:min(1)}/finances/{financeId:int:min(1)}/bonus")]
    [Authorize(Roles=Administrators)]
    public async Task<IActionResult> Create(int companyId,int financeId,CancellationToken ct)=>Result(await monthly.CreateBonusAsync(Actor,companyId,financeId,ct));

    /// <summary>Prämienberechnung und Tagesanteile anzeigen</summary>
    /// <remarks>**Deutsch**: Ausschließlich Administrator sieht Berechnungsgrundlage und Aufteilung. Beträge in Eurocent.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/bonuses/{bonusId:int:min(1)}")]
    [Authorize(Roles=Administrators)]
    public async Task<IActionResult> Detail(int companyId,int bonusId,CancellationToken ct)=>Result(await monthly.BonusAsync(Actor,companyId,bonusId,ct));

    /// <summary>Prämie verbindlich genehmigen</summary>
    /// <remarks>**Deutsch**: Administrator genehmigt genau einmal. Beteiligte Mitarbeiter mit positivem Anteil erhalten erst jetzt eine Benachrichtigung; keine automatische Auszahlung.</remarks>
    [HttpPut("companies/{companyId:int:min(1)}/bonuses/{bonusId:int:min(1)}/approve")]
    [Authorize(Roles=Administrators)]
    public async Task<IActionResult> Approve(int companyId,int bonusId,CancellationToken ct)=>Result(await monthly.ApproveBonusAsync(Actor,companyId,bonusId,ct));

    /// <summary>Eigene genehmigte Prämien auflisten</summary>
    /// <remarks>**Deutsch**: Mitarbeiter sieht nur eigene genehmigte Beträge in Eurocent. Keine Gewinnzahlen oder Anteile anderer Mitarbeiter.</remarks>
    [HttpGet("me/bonuses")]
    [Authorize(Roles=AppRoles.Employee)]
    public async Task<IActionResult> Mine([FromQuery] EvaluationPageParams p,CancellationToken ct)=>Result(await monthly.MyBonusesAsync(Actor,p,ct));
}

[Route("api/cleancheck/me/notifications")]
[Authorize(AuthenticationSchemes=JwtBearerDefaults.AuthenticationScheme,Roles=AllRoles)]
public sealed class CleanCheckNotificationsController(IMonthlyOperations monthly) : CleanCheckControllerBase
{
    /// <summary>Eigene Benachrichtigungen anzeigen</summary>
    /// <remarks>**Deutsch**: Nur eigene, noch berechtigte Meldungen. Kunden bekommen den aktuellen Monatsbewertungsstatus. Mitarbeiter erhalten ausschließlich Meldungen zur genehmigten Prämie.</remarks>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] EvaluationPageParams p,CancellationToken ct)=>Result(await monthly.NotificationsAsync(Actor,p,ct));

    /// <summary>Eigene Benachrichtigung als gelesen markieren</summary>
    /// <remarks>**Deutsch**: Markiert nur eine Meldung des angemeldeten Kontos, wiederholte Aufrufe ändern den Zeitpunkt nicht.</remarks>
    [HttpPut("{notificationId:int:min(1)}/read")]
    public async Task<IActionResult> Read(int notificationId,CancellationToken ct)=>Result(await monthly.MarkReadAsync(Actor,notificationId,ct));
}
