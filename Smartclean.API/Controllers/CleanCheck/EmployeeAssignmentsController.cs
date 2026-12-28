using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.API.Controllers.CleanCheck;

[ApiController]
[Route("api/companies/{companyId:int}/locations/{locationId:int}/employee-assignments")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
    Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmployeeAssignmentsController(IEmployeeAssignmentService service) : ControllerBase
{
    /// <summary>Zuordnungsfähige Mitarbeiter auflisten</summary>
    /// <remarks>
    /// **Deutsch**: Liefert freigegebene Mitarbeiter mit bestätigter E-Mail-Adresse und eingerichtetem Passwort. Für die Mitarbeiterauswahl bei der Standortzuordnung verwenden. Optional nach Name oder E-Mail suchen.
    /// </remarks>
    [HttpGet("/api/employees")]
    public async Task<IActionResult> GetEligibleEmployees([FromQuery] EmployeeLookupParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await service.GetEligibleEmployeesAsync(parameters, cancellationToken);
        return Ok(new Pagination<EmployeeLookupDTO>(parameters.PageNumber, parameters.PageSize,
            result.TotalCount, result.Items));
    }

    /// <summary>Mitarbeiterzuordnungen eines Standorts auflisten</summary>
    /// <remarks>
    /// **Deutsch**: Liefert die paginierten Zuordnungen eines Standorts. Optional nach Stichtag (onDate) und Zuordnungsart filtern. Ohne Stichtag werden auch historische und geplante Zuordnungen angezeigt.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> GetForLocation([Range(1, int.MaxValue)] int companyId,
        [Range(1, int.MaxValue)] int locationId, [FromQuery] EmployeeAssignmentParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await service.GetForLocationAsync(companyId, locationId, parameters, cancellationToken);
        return result is null ? NotFound(new ResponseAPI(404, "Standort nicht gefunden")) :
            Ok(new Pagination<EmployeeAssignmentDTO>(parameters.PageNumber, parameters.PageSize,
                result.TotalCount, result.Items));
    }

    /// <summary>Standorte eines Mitarbeiters auflisten</summary>
    /// <remarks>
    /// **Deutsch**: Liefert alle Standortzuordnungen eines Benutzerkontos über mehrere Unternehmen hinweg. Für die administrative Mitarbeiterübersicht verwenden. Optional nach Stichtag und Zuordnungsart filtern.
    /// </remarks>
    [HttpGet("/api/employees/{employeeUserId}/location-assignments")]
    public async Task<IActionResult> GetForEmployee([StringLength(450), Required] string employeeUserId,
        [FromQuery] EmployeeAssignmentParams parameters, CancellationToken cancellationToken)
    {
        var result = await service.GetForEmployeeAsync(employeeUserId, parameters, cancellationToken);
        return result is null ? NotFound(new ResponseAPI(404, "Mitarbeiterkonto nicht gefunden")) :
            Ok(new Pagination<EmployeeAssignmentDTO>(parameters.PageNumber, parameters.PageSize,
                result.TotalCount, result.Items));
    }

    /// <summary>Mitarbeiterzuordnung abrufen</summary>
    /// <remarks>
    /// **Deutsch**: Liefert eine bestimmte Standortzuordnung mit Mitarbeiter, Unternehmen, Zuordnungsart und Zeitraum. Alle drei numerischen IDs müssen zusammengehören.
    /// </remarks>
    [HttpGet("{assignmentId:int}")]
    public async Task<IActionResult> GetById([Range(1, int.MaxValue)] int companyId,
        [Range(1, int.MaxValue)] int locationId, [Range(1, int.MaxValue)] int assignmentId,
        CancellationToken cancellationToken)
    {
        var assignment = await service.GetByIdAsync(companyId, locationId, assignmentId, cancellationToken);
        return assignment is null ? NotFound(new ResponseAPI(404, "Zuordnung nicht gefunden")) : Ok(assignment);
    }

    /// <summary>Mitarbeiter einem Reinigungsstandort zuordnen</summary>
    /// <remarks>
    /// **Deutsch**: Weist einem aktiven Standort einen freigegebenen Mitarbeiter als Stammkraft (0) oder Vertretung (1) zu. Start- und optionales Enddatum gelten einschließlich. Mehrere verschiedene Mitarbeiter sind möglich; überlappende Zeiträume desselben Mitarbeiters am selben Standort werden abgelehnt. Die Zuordnung allein ist kein Nachweis geleisteter Reinigung.
    /// </remarks>
    [HttpPost]
    public async Task<IActionResult> Create([Range(1, int.MaxValue)] int companyId,
        [Range(1, int.MaxValue)] int locationId, [FromBody] EmployeeAssignmentCreateDTO dto,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(companyId, locationId, dto, cancellationToken);
        if (result.Status == EmployeeAssignmentStatus.Success)
        {
            if (result.Id is not int assignmentId) return StatusCode(500, new ResponseAPI(500));
            return CreatedAtAction(nameof(GetById), new { companyId, locationId, assignmentId },
                new { id = assignmentId, statusCode = 201, statusMessage = "Mitarbeiter erfolgreich zugeordnet" });
        }
        return MapResult(result.Status);
    }

    /// <summary>Mitarbeiterzuordnung beenden</summary>
    /// <remarks>
    /// **Deutsch**: Setzt das letzte zugeordnete Kalenderdatum einschließlich. Der bisherige Zeitraum bleibt gespeichert. Bei einem Standortwechsel die alte Zuordnung beenden und eine neue Zuordnung am Zielstandort erstellen. Ein bereits festgelegtes Enddatum kann verkürzt, aber nicht mit dieser Funktion verlängert werden.
    /// </remarks>
    [HttpPut("{assignmentId:int}/end")]
    public async Task<IActionResult> End([Range(1, int.MaxValue)] int companyId,
        [Range(1, int.MaxValue)] int locationId, [Range(1, int.MaxValue)] int assignmentId,
        [FromBody] EndEmployeeAssignmentDTO dto, CancellationToken cancellationToken)
    {
        var result = await service.EndAsync(companyId, locationId, assignmentId, dto.EndDate, cancellationToken);
        return MapResult(result.Status);
    }

    private IActionResult MapResult(EmployeeAssignmentStatus status) => status switch
    {
        EmployeeAssignmentStatus.Success => Ok(new ResponseAPI(200, "Zuordnung erfolgreich beendet")),
        EmployeeAssignmentStatus.InvalidData => BadRequest(new ResponseAPI(400, "Ungültige Zuordnungsdaten")),
        EmployeeAssignmentStatus.LocationNotFound => NotFound(new ResponseAPI(404, "Standort nicht gefunden")),
        EmployeeAssignmentStatus.EmployeeNotFound => NotFound(new ResponseAPI(404, "Mitarbeiterkonto nicht gefunden")),
        EmployeeAssignmentStatus.AssignmentNotFound => NotFound(new ResponseAPI(404, "Zuordnung nicht gefunden")),
        EmployeeAssignmentStatus.CompanyInactive => Conflict(new ResponseAPI(409, "Unternehmen ist inaktiv")),
        EmployeeAssignmentStatus.LocationInactive => Conflict(new ResponseAPI(409, "Standort ist inaktiv")),
        EmployeeAssignmentStatus.EmployeeNotEligible => Conflict(new ResponseAPI(409, "Benutzerkonto ist kein freigegebener Mitarbeiter")),
        EmployeeAssignmentStatus.Overlap => Conflict(new ResponseAPI(409, "Zuordnungszeiträume überschneiden sich")),
        EmployeeAssignmentStatus.AlreadyEnded => Conflict(new ResponseAPI(409, "Enddatum kann nicht verlängert werden")),
        EmployeeAssignmentStatus.ConcurrencyConflict => Conflict(new ResponseAPI(409, "Gleichzeitige Änderung erkannt")),
        _ => StatusCode(500, new ResponseAPI(500))
    };
}
