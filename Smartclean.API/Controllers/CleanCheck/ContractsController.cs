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

        /// <summary>List company contracts</summary>
        /// <remarks>
        /// **English**: Returns a paginated list of contracts belonging to the selected company. Supports filtering by contract number and status.
        ///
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
                    404, "Company not found"));
            }

            return Ok(
                new Pagination<ContractListItemDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Get contract details</summary>
        /// <remarks>
        /// **English**: Returns the details of a specific contract, including its contract number, dates, currency and current status.
        ///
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
                    404, "Contract not found"));
            }

            return Ok(contract);
        }

        /// <summary>Create a company contract</summary>
        /// <remarks>
        /// **English**: Creates a new draft contract for an active company. Submit a unique contract number, a start date and optionally an end date. Cleaning locations can be assigned afterwards.
        ///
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
                        statusMessage = "Contract created successfully"
                    });
            }

            return MapWriteResult(result,
                "Contract created successfully");
        }

        /// <summary>Update contract details</summary>
        /// <remarks>
        /// **English**: Updates the contract number and contractual dates of an editable contract. Existing financial history must remain consistent.
        ///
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
                "Contract updated successfully");
        }

        /// <summary>Change contract status</summary>
        /// <remarks>
        /// **English**: Changes the contract status according to the allowed lifecycle transitions. Activation requires an active company and at least one assigned active cleaning location.
        ///
        /// **Deutsch**: Ändert den Vertragsstatus gemäß den zulässigen Statusübergängen. Für die Aktivierung sind ein aktives Unternehmen und mindestens ein zugeordneter aktiver Reinigungsstandort erforderlich.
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
                    400, "Contract status is required"));
            }

            var result = await _service.SetStatusAsync(
                companyId,
                contractId,
                status,
                cancellationToken);

            return MapWriteResult(result,
                "Contract status updated successfully");
        }

        /// <summary>List locations assigned to a contract</summary>
        /// <remarks>
        /// **English**: Returns the cleaning locations covered by the selected contract, including their agreed monthly revenue and contractual dates.
        ///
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
                    404, "Contract not found"));
            }

            return Ok(new Pagination<ContractLocationDTO>(
                pageNumber,
                pageSize,
                result.TotalCount,
                result.Items));
        }

        /// <summary>Assign a cleaning location to a contract</summary>
        /// <remarks>
        /// **English**: Adds an existing cleaning location of the same company to the contract. Defines its agreed monthly net revenue and contractual dates.
        ///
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
                    statusMessage = "Location assigned successfully"
                });
            }

            return MapWriteResult(result,
                "Location assigned successfully");
        }

        /// <summary>Update contractual location details</summary>
        /// <remarks>
        /// **English**: Updates the agreed monthly net revenue and contractual dates of an assigned location without overwriting existing monthly financial records.
        ///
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
                "Contract location updated successfully");
        }

        /// <summary>Remove a location from a draft contract</summary>
        /// <remarks>
        /// **English**: Removes a location assignment from a draft contract if no financial history exists. The physical cleaning location itself is not deleted.
        ///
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
                "Location removed from contract successfully");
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
                        400, "Invalid contract data")),

                ContractOperationStatus.DatesOutsideContract =>
                    BadRequest(new ResponseAPI(
                        400, "Location dates are outside the contract period")),

                ContractOperationStatus.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Company not found")),

                ContractOperationStatus.ContractNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Contract not found")),

                ContractOperationStatus.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Location not found")),

                ContractOperationStatus.ContractLocationNotFound =>
                    NotFound(new ResponseAPI(
                        404, "Contract location not found")),

                ContractOperationStatus.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409, "Company is inactive")),

                ContractOperationStatus.LocationInactive =>
                    Conflict(new ResponseAPI(
                        409, "Location is inactive")),

                ContractOperationStatus.ContractNumberAlreadyExists =>
                    Conflict(new ResponseAPI(
                        409, "Contract number already exists")),

                ContractOperationStatus.ContractNotEditable =>
                    Conflict(new ResponseAPI(
                        409, "Contract cannot be edited")),

                ContractOperationStatus.ContractHasNoLocations =>
                    Conflict(new ResponseAPI(
                        409, "Contract has no assigned locations")),

                ContractOperationStatus.ContractHasFinancialHistory =>
                    Conflict(new ResponseAPI(
                        409, "Contract has financial history")),

                ContractOperationStatus.InvalidStatusTransition =>
                    Conflict(new ResponseAPI(
                        409, "Invalid contract status transition")),

                ContractOperationStatus.LocationAlreadyLinked =>
                    Conflict(new ResponseAPI(
                        409, "Location is already assigned")),

                ContractOperationStatus.ContractLocationHasFinancialHistory =>
                    Conflict(new ResponseAPI(
                        409, "Contract location has financial history")),

                ContractOperationStatus.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409, "Concurrent modification detected")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }
    }
}