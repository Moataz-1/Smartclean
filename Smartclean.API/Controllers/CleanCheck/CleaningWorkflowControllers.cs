using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using System.Security.Claims;

namespace Smartclean.API.Controllers.CleanCheck;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class CleanCheckControllerBase : ControllerBase
{
    protected const string Administrators = AppRoles.Admin + "," + AppRoles.SuperAdmin;
    protected const string Planners = Administrators + "," + AppRoles.Customer;
    protected const string AllRoles = Planners + "," + AppRoles.Employee;

    protected CleanCheckActor Actor
    {
        get
        {
            var role = new[] { AppRoles.SuperAdmin, AppRoles.Admin, AppRoles.Customer, AppRoles.Employee }
                .FirstOrDefault(User.IsInRole) ?? "";
            return new(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", role);
        }
    }

    protected IActionResult Result(WorkflowResult result) => result.Data is not null
        ? StatusCode(result.StatusCode, result.Data)
        : StatusCode(result.StatusCode, new ResponseAPI(result.StatusCode, result.Message ?? "Anfrage fehlgeschlagen"));
}

[Route("api/cleancheck")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AllRoles)]
public sealed class CleanCheckAccessController(ICleaningWorkflow workflow) : CleanCheckControllerBase
{
    /// <summary>Meine Reinigungsstandorte auflisten</summary>
    /// <remarks>**Deutsch**: Liefert ausschließlich aktive Standorte, für die das angemeldete Konto berechtigt ist. Kunden sehen ihre freigegebenen Standorte; Mitarbeiter sehen aktuelle oder geplante Zuordnungen anhand des Stichtags. Der Stichtag darf heute bis 90 Tage in der Zukunft liegen.</remarks>
    [HttpGet("me/locations")]
    public async Task<IActionResult> GetLocations([FromQuery] CleaningWorkflowPageParams parameters, CancellationToken ct) =>
        Result(await workflow.GetLocationsAsync(Actor, parameters, ct));

    /// <summary>Berechtigten Standort anzeigen</summary>
    /// <remarks>**Deutsch**: Liefert Name, Anschrift und Fläche eines zugänglichen Standorts. Unternehmens- und Standortkennung müssen zusammenpassen. Fremde Standorte werden nicht offengelegt.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}")]
    public async Task<IActionResult> GetLocation(int companyId, int locationId, [FromQuery] DateOnly? onDate, CancellationToken ct) =>
        Result(await workflow.GetLocationAsync(Actor, companyId, locationId, onDate, ct));

    /// <summary>Zugeordnete Mitarbeiter eines Standorts anzeigen</summary>
    /// <remarks>**Deutsch**: Listet Stammkräfte und Vertretungen am gewählten Stichtag für einen berechtigten Kunden oder Administrator auf. Zeigt Namen und Zuordnungszeitraum, aber keine privaten E-Mail-Adressen, Telefonnummern oder Finanzdaten.</remarks>
    [HttpGet("companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/employees")]
    [Authorize(Roles = Planners)]
    public async Task<IActionResult> GetWorkers(int companyId, int locationId, [FromQuery] CleaningWorkflowPageParams parameters, CancellationToken ct) =>
        Result(await workflow.GetWorkersAsync(Actor, companyId, locationId, parameters, ct));
}

[Route("api/cleancheck/companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}/plans")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = Planners)]
public sealed class CleaningPlansController(ICleaningWorkflow workflow) : CleanCheckControllerBase
{
    /// <summary>Reinigungspläne eines Standorts auflisten</summary>
    /// <remarks>**Deutsch**: Liefert Entwurf und genehmigte Versionen des berechtigten Standorts. Ohne Stichtag; die vollständigen Aufgaben sind über die Plandetails verfügbar.</remarks>
    [HttpGet]
    public async Task<IActionResult> GetPlans(int companyId, int locationId, [FromQuery] CleaningWorkflowPageParams parameters, CancellationToken ct) =>
        Result(await workflow.GetPlansAsync(Actor, companyId, locationId, parameters, ct));

    /// <summary>Reinigungsplan mit Checkliste abrufen</summary>
    /// <remarks>**Deutsch**: Liefert Arbeitstage, optionale Endzeit, Aufgaben, Version und Revision. Eine genehmigte Liste bleibt für historische Reinigungen unveränderlich.</remarks>
    [HttpGet("{planId:int:min(1)}")]
    public async Task<IActionResult> GetPlan(int companyId, int locationId, int planId, CancellationToken ct) =>
        Result(await workflow.GetPlanAsync(Actor, companyId, locationId, planId, ct));

    /// <summary>Reinigungsplan oder Änderungsanfrage erstellen</summary>
    /// <remarks>**Deutsch**: Kunde oder Administrator erstellt einen Entwurf für seinen Standort. workdays enthält ISO-Wochentage (1 Montag bis 7 Sonntag). frequency: 0 täglich an Arbeitstagen, 1 wöchentlich (day = Wochentag), 2 monatlich (day = 1 bis 28, nächster Arbeitstag im Monat, sonst letzter). Der erste Entwurf hat kein basedOnPlanId; ein Änderungsentwurf verweist auf die zuletzt genehmigte planId. Es ist nur ein offener Entwurf möglich.</remarks>
    [HttpPost]
    public async Task<IActionResult> CreatePlan(int companyId, int locationId, [FromBody] CleaningPlanWriteDTO dto, CancellationToken ct)
    {
        var result = await workflow.CreatePlanAsync(Actor, companyId, locationId, dto, ct);
        return result.StatusCode == 201 && result.Data is CleaningPlanDTO plan
            ? CreatedAtAction(nameof(GetPlan), new { companyId, locationId, planId = plan.Id }, plan)
            : Result(result);
    }

    /// <summary>Entwurf der Checkliste bearbeiten</summary>
    /// <remarks>**Deutsch**: Ersetzt die Aufgaben und Arbeitstage des Entwurfs. Die aktuelle revision ist erforderlich. Genehmigte Versionen können nicht verändert werden; stattdessen eine Änderungsanfrage erstellen.</remarks>
    [HttpPut("{planId:int:min(1)}")]
    public async Task<IActionResult> UpdatePlan(int companyId, int locationId, int planId, [FromBody] CleaningPlanWriteDTO dto, CancellationToken ct) =>
        Result(await workflow.UpdatePlanAsync(Actor, companyId, locationId, planId, dto, ct));

    /// <summary>Reinigungsplan genehmigen</summary>
    /// <remarks>**Deutsch**: Nur Administratoren dürfen einen Entwurf mit seiner aktuellen Revision genehmigen. effectiveFrom gilt einschließlich, frühestens ab heute und nach der letzten genehmigten Version. Eine bereits gestartete Reinigung behält immer ihre ursprüngliche Version.</remarks>
    [HttpPut("{planId:int:min(1)}/approve")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> ApprovePlan(int companyId, int locationId, int planId, [FromBody] CleaningPlanApprovalDTO dto, CancellationToken ct) =>
        Result(await workflow.ApprovePlanAsync(Actor, companyId, locationId, planId, dto, ct));
}

[Route("api/cleancheck/companies/{companyId:int:min(1)}/locations/{locationId:int:min(1)}")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AllRoles)]
public sealed class CleaningExecutionsController(ICleaningWorkflow workflow) : CleanCheckControllerBase
{
    /// <summary>Tagescheckliste und Reinigungsstatus anzeigen</summary>
    /// <remarks>**Deutsch**: Ermittelt die am Stichtag gültige genehmigte Checkliste und gegebenenfalls die tatsächliche Reinigung. Kunden sehen nur berechtigte Standorte. Mitarbeiter sehen heutige und maximal 90 Tage im Voraus zugeordnete Standorte. Ist executionId leer, wurde noch keine Reinigung gestartet. Vergangene Tage können berechtigte Kunden und Administratoren einsehen.</remarks>
    [HttpGet("daily-checklist")]
    public async Task<IActionResult> GetDaily(int companyId, int locationId, [FromQuery] DateOnly? onDate, CancellationToken ct) =>
        Result(await workflow.GetDailyAsync(Actor, companyId, locationId, onDate, ct));

    /// <summary>Heutige Reinigung starten oder beitreten</summary>
    /// <remarks>**Deutsch**: Ein aktuell zugeordneter Mitarbeiter startet die heutige Reinigung (deutsche Ortszeit) oder tritt der vorhandenen Reinigung bei. Ein aktiver Vertrag und eine genehmigte Checkliste mit fälligen Aufgaben sind erforderlich. Mehrere Mitarbeiter können derselben Reinigung beitreten, bevor die erste Bestätigung erfolgt. Wiederholung durch denselben Teilnehmer erzeugt keinen weiteren Datensatz.</remarks>
    [HttpPost("executions")]
    [Authorize(Roles = AppRoles.Employee)]
    public async Task<IActionResult> Start(int companyId, int locationId, CancellationToken ct)
    {
        var result = await workflow.StartAsync(Actor, companyId, locationId, ct);
        return result.StatusCode == 201 && result.Data is DailyCleaningDTO day
            ? CreatedAtAction(nameof(GetDaily), new { companyId, locationId, onDate = day.WorkDate.ToString("yyyy-MM-dd") }, day)
            : Result(result);
    }

    /// <summary>Reinigungsaufgabe abhaken oder korrigieren</summary>
    /// <remarks>**Deutsch**: Ein beigetretener Mitarbeiter bestätigt eine fällige Aufgabe mit isDone. checkId stammt aus der gestarteten Tagescheckliste. Nur die eigene Bestätigung kann vor der ersten Unterschrift korrigiert werden. Fremde und bereits bestätigte Reinigungen können nicht manipuliert werden.</remarks>
    [HttpPut("executions/{executionId:int:min(1)}/checks/{checkId:int:min(1)}")]
    [Authorize(Roles = AppRoles.Employee)]
    public async Task<IActionResult> Check(int companyId, int locationId, int executionId, int checkId,
        [FromBody] CleaningCheckWriteDTO dto, CancellationToken ct) =>
        Result(await workflow.CheckAsync(Actor, companyId, locationId, executionId, checkId, dto, ct));

    /// <summary>Reinigung persönlich bestätigen</summary>
    /// <remarks>**Deutsch**: Nach Erledigung aller Aufgaben bestätigt jeder tatsächlich beigetretene Mitarbeiter persönlich mit confirmed=true. Benutzerkennung und Uhrzeit stammen vom Server. Die Reinigung endet nach allen persönlichen Bestätigungen oder begründeter administrativer Entschuldigung fehlender Teilnehmer. Nachträgliche persönliche Bestätigung ist vor Archivierung bei weiterhin berechtigtem Standort möglich. Bei vereinbarter Endzeit wird die Pünktlichkeit ermittelt; ohne Endzeit bleibt completedOnTime leer. Keine qualifizierte elektronische Signatur.</remarks>
    [HttpPut("executions/{executionId:int:min(1)}/signature")]
    [Authorize(Roles = AppRoles.Employee)]
    public async Task<IActionResult> Sign(int companyId, int locationId, int executionId, [FromBody] CleaningSignatureDTO dto, CancellationToken ct) =>
        Result(await workflow.SignAsync(Actor, companyId, locationId, executionId, dto, ct));

    /// <summary>Fehlende Mitarbeiterbestätigung begründet entschuldigen</summary>
    /// <remarks>**Deutsch**: Administratoren dokumentieren eine fehlende Bestätigung mit Begründung. Es wird keine Unterschrift erzeugt und keine Prämie für den entschuldigten Teilnehmer berechnet. Mindestens ein Teilnehmer muss verbleiben. Archivierte Monate sind unveränderlich.</remarks>
    [HttpPut("executions/{executionId:int:min(1)}/participants/{participantId:int:min(1)}/excuse")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> Excuse(int companyId, int locationId, int executionId, int participantId,
        [FromBody] CleaningExcuseDTO dto, CancellationToken ct) =>
        Result(await workflow.ExcuseAsync(Actor, companyId, locationId, executionId, participantId, dto, ct));
}
