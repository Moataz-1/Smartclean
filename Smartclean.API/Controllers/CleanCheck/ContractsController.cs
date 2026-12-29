using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.API.Controllers.CleanCheck
{
    [ApiController]
    [Route("api/companies/{companyId:int}/contracts")]
    [Authorize(
        AuthenticationSchemes =
            JwtBearerDefaults.AuthenticationScheme,
        Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public sealed class ContractsController : ControllerBase
    {
        private readonly IContractService _service;

        public ContractsController(IContractService service)
        {
            _service = service;
        }

        /// <summary>Verträge eines Unternehmens auflisten</summary>
        /// <remarks>
        /// **Deutsch**: Liefert eine paginierte Liste der Verträge des ausgewählten Unternehmens. Unterstützt die Filterung nach Vertragsnummer und Status.
        /// </remarks>
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [Range(1, int.MaxValue)] int companyId,
            [FromQuery] ContractParams parameters,
            CancellationToken cancellationToken)
        {
            var result = await _service.GetAllAsync(
                companyId,
                parameters,
                cancellationToken);

            if (result is null)
            {
                return NotFound(new ResponseAPI(
                    404, "Unternehmen nicht gefunden"));
            }

            return Ok(
                new Pagination<ContractListItemDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Vertragsdetails abrufen</summary>
        /// <remarks>
        /// **Deutsch**: Liefert die Details eines bestimmten Vertrags einschließlich Vertragsnummer, Laufzeit, Währung und aktuellem Status.
        /// </remarks>
        [HttpGet("{contractId:int}")]
        public async Task<IActionResult> GetById(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            CancellationToken cancellationToken)
        {
            var contract = await _service.GetByIdAsync(
                companyId,
                contractId,
                cancellationToken);

            if (contract is null)
            {
                return NotFound(new ResponseAPI(
                    404, "Vertrag nicht gefunden"));
            }

            return Ok(contract);
        }

        /// <summary>Vertrag eines Unternehmens erstellen</summary>
        /// <remarks>
        /// **Deutsch**: Erstellt einen neuen Vertragsentwurf für ein aktives Unternehmen. Eine eindeutige Vertragsnummer, ein Startdatum und optional ein Enddatum angeben. Reinigungsstandorte können anschließend zugeordnet werden.
        /// </remarks>
        [HttpPost]
        public async Task<IActionResult> Create(
            [Range(1, int.MaxValue)] int companyId,
            [FromBody] ContractWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.CreateAsync(
                companyId,
                dto,
                cancellationToken);

            if (result.Status == ContractOperationStatus.Success)
            {
                if (result.Id is not int contractId)
                {
                    return StatusCode(500, new ResponseAPI(500));
                }

                return CreatedAtAction(
                    nameof(GetById),
                    new { companyId, contractId },
                    new
                    {
                        id = contractId,
                        statusCode = 201,
                        statusMessage = "Vertrag erfolgreich erstellt"
                    });
            }

            return MapWriteResult(result,
                "Vertrag erfolgreich erstellt");
        }

        /// <summary>Vertragsdetails bearbeiten</summary>
        /// <remarks>
        /// **Deutsch**: Aktualisiert die Vertragsnummer und Laufzeit eines bearbeitbaren Vertrags. Bestehende Finanzdaten müssen konsistent bleiben.
        /// </remarks>
        [HttpPut("{contractId:int}")]
        public async Task<IActionResult> Update(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [FromBody] ContractWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.UpdateAsync(
                companyId,
                contractId,
                dto,
                cancellationToken);

            return MapWriteResult(result,
                "Vertrag erfolgreich aktualisiert");
        }

        /// <summary>Vertragsstatus ändern</summary>
        /// <remarks>
        /// **Deutsch**: Ändert den Vertragsstatus gemäß den zulässigen Statusübergängen. Für die Aktivierung sind ein aktives Unternehmen und mindestens ein zugeordneter aktiver Reinigungsstandort erforderlich. Überschneidungen wirksamer Verträge sind unzulässig. Bei Kündigung ist actualEndDate der letzte tatsächliche Vertragstag (standardmäßig heute oder das frühere vereinbarte Ende). Ein nie aktivierter Entwurf hat kein tatsächliches Ende.
        /// </remarks>
        [HttpPut("{contractId:int}/status")]
        public async Task<IActionResult> SetStatus(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [FromBody] SetContractStatusDTO dto,
            CancellationToken cancellationToken)
        {
            if (dto.Status is not { } status)
            {
                return BadRequest(new ResponseAPI(
                    400, "Vertragsstatus erforderlich"));
            }

            var result = await _service.SetStatusAsync(
                companyId,
                contractId,
                status,
                cancellationToken,
                dto.ActualEndDate);

            return MapWriteResult(result,
                "Vertragsstatus erfolgreich aktualisiert");
        }

        /// <summary>Standorte eines Vertrags auflisten</summary>
        /// <remarks>
        /// **Deutsch**: Liefert die Reinigungsstandorte des ausgewählten Vertrags einschließlich der vereinbarten monatlichen Nettoerlöse und Vertragslaufzeiten.
        /// </remarks>
        [HttpGet("{contractId:int}/locations")]
        public async Task<IActionResult> GetLocations(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [FromQuery, Range(1, 10000)] int pageNumber = 1,
            [FromQuery, Range(1, 50)] int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            var result = await _service.GetLocationsAsync(
                companyId,
                contractId,
                pageNumber,
                pageSize,
                cancellationToken);

            if (result is null)
            {
                return NotFound(new ResponseAPI(
                    404, "Vertrag nicht gefunden"));
            }

            return Ok(new Pagination<ContractLocationDTO>(
                pageNumber,
                pageSize,
                result.TotalCount,
                result.Items));
        }

        /// <summary>Reinigungsstandort einem Vertrag zuordnen</summary>
        /// <remarks>
        /// **Deutsch**: Ordnet dem Vertrag einen bestehenden Reinigungsstandort desselben Unternehmens zu. Legt den vereinbarten monatlichen Nettoerlös und die Vertragslaufzeit des Standorts fest.
        /// </remarks>
        [HttpPost("{contractId:int}/locations")]
        public async Task<IActionResult> AddLocation(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [FromBody] ContractLocationCreateDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.AddLocationAsync(
                companyId,
                contractId,
                dto,
                cancellationToken);

            if (result.Status == ContractOperationStatus.Success)
            {
                if (result.Id is not int contractLocationId)
                {
                    return StatusCode(500, new ResponseAPI(500));
                }

                return StatusCode(201, new
                {
                    id = contractLocationId,
                    statusCode = 201,
                    statusMessage = "Standort erfolgreich zugeordnet"
                });
            }

            return MapWriteResult(result,
                "Standort erfolgreich zugeordnet");
        }

        /// <summary>Vertragsdaten eines zugeordneten Standorts bearbeiten</summary>
        /// <remarks>
        /// **Deutsch**: Aktualisiert den vereinbarten monatlichen Nettoerlös und die Laufzeit eines zugeordneten Standorts, ohne bestehende monatliche Finanzdaten zu überschreiben.
        /// </remarks>
        [HttpPut("{contractId:int}/locations/{contractLocationId:int}")]
        public async Task<IActionResult> UpdateLocation(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [Range(1, int.MaxValue)] int contractLocationId,
            [FromBody] ContractLocationWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.UpdateLocationAsync(
                companyId,
                contractId,
                contractLocationId,
                dto,
                cancellationToken);

            return MapWriteResult(result,
                "Vertragsstandort erfolgreich aktualisiert");
        }

        /// <summary>Standort aus einem Vertragsentwurf entfernen</summary>
        /// <remarks>
        /// **Deutsch**: Entfernt eine Standortzuordnung aus einem Vertragsentwurf, sofern keine Finanzhistorie vorhanden ist. Der eigentliche Reinigungsstandort wird dabei nicht gelöscht.
        /// </remarks>
        [HttpDelete("{contractId:int}/locations/{contractLocationId:int}")]
        public async Task<IActionResult> RemoveLocation(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int contractId,
            [Range(1, int.MaxValue)] int contractLocationId,
            CancellationToken cancellationToken)
        {
            var result = await _service.RemoveLocationAsync(
                companyId,
                contractId,
                contractLocationId,
                cancellationToken);

            return MapWriteResult(result,
                "Standort erfolgreich aus Vertrag entfernt");
        }

        private IActionResult MapWriteResult(
            ContractOperationResult result,
            string successMessage)
        {
            return result.Status switch
            {
                ContractOperationStatus.Success =>
                    Ok(new ResponseAPI(200, successMessage)),

                ContractOperationStatus.InvalidData =>
                    BadRequest(new ResponseAPI(
                        400, "Ungültige Vertragsdaten")),

                ContractOperationStatus.DatesOutsideContract =>
                    BadRequest(new ResponseAPI(
                        400, "Standortlaufzeit liegt außerhalb der Vertragslaufzeit")),

                ContractOperationStatus.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Unternehmen nicht gefunden")),

                ContractOperationStatus.ContractNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Vertrag nicht gefunden")),

                ContractOperationStatus.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Standort nicht gefunden")),

                ContractOperationStatus.ContractLocationNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Vertragsstandort nicht gefunden")),

                ContractOperationStatus.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409, "Unternehmen ist inaktiv")),

                ContractOperationStatus.LocationInactive =>
                    Conflict(new ResponseAPI(
                        409, "Standort ist inaktiv")),

                ContractOperationStatus.ContractNumberAlreadyExists =>
                    Conflict(new ResponseAPI(
                        409, "Vertragsnummer existiert bereits")),

                ContractOperationStatus.ContractNotEditable =>
                    Conflict(new ResponseAPI(
                        409, "Vertrag kann nicht bearbeitet werden")),

                ContractOperationStatus.ContractHasNoLocations =>
                    Conflict(new ResponseAPI(
                        409, "Vertrag hat keine zugeordneten Standorte")),

                ContractOperationStatus.ContractHasFinancialHistory =>
                    Conflict(new ResponseAPI(
                        409, "Vertrag hat Finanz- oder Reinigungshistorie")),

                ContractOperationStatus.InvalidStatusTransition =>
                    Conflict(new ResponseAPI(
                        409, "Unzulässiger Vertragsstatuswechsel")),

                ContractOperationStatus.LocationAlreadyLinked =>
                    Conflict(new ResponseAPI(
                        409, "Standort ist bereits zugeordnet")),

                ContractOperationStatus.ContractLocationHasFinancialHistory =>
                    Conflict(new ResponseAPI(
                        409, "Vertragsstandort hat Finanzhistorie")),

                ContractOperationStatus.LocationContractOverlap =>
                    Conflict(new ResponseAPI(409, "Standort hat bereits einen wirksamen Vertrag im selben Zeitraum")),

                ContractOperationStatus.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409, "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }
    }
}