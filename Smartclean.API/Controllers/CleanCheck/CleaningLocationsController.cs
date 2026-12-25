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
    [Route("api/companies/{companyId:int}/locations")]
    [Authorize(
        AuthenticationSchemes =
            JwtBearerDefaults.AuthenticationScheme,
        Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public sealed class CleaningLocationsController
        : ControllerBase
    {
        private readonly ICleaningLocationService _service;

        public CleaningLocationsController(
            ICleaningLocationService service)
        {
            _service = service;
        }

        /// <summary>List cleaning locations for a company</summary>
        /// <remarks>
        /// **English**: Returns a paginated list of physical sites belonging to companyId. Use after selecting a company to list its cleaning locations; optionally filter by search or active status.
        ///
        /// **Deutsch**: Liefert die paginierte Liste der tatsächlichen Standorte des Unternehmens companyId. Nach der Auswahl eines Unternehmens zum Anzeigen seiner Reinigungsstandorte verwenden; optional nach Suchbegriff oder aktivem Status filtern.
        /// </remarks>
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [Range(1, int.MaxValue)] int companyId,
            [FromQuery] CleaningLocationParams parameters,
            CancellationToken cancellationToken)
        {
            var result = await _service.GetAllAsync(
                companyId,
                parameters,
                cancellationToken);

            if (result is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Company not found"));
            }

            return Ok(
                new Pagination<CleaningLocationListItemDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Get a cleaning location</summary>
        /// <remarks>
        /// **English**: Returns one site with its address, optional area and active status. companyId and locationId must refer to the same company and location; use for the site detail or edit page.
        ///
        /// **Deutsch**: Liefert einen Standort mit Adresse, optionaler Fläche und aktivem Status. companyId und locationId müssen zum selben Unternehmen und Standort gehören; für die Standortdetail- oder Bearbeitungsseite verwenden.
        /// </remarks>
        [HttpGet("{locationId:int}")]
        public async Task<IActionResult> GetById(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            CancellationToken cancellationToken)
        {
            var location = await _service.GetByIdAsync(
                companyId,
                locationId,
                cancellationToken);

            if (location is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Location not found"));
            }

            return Ok(location);
        }

        /// <summary>Create a cleaning location</summary>
        /// <remarks>
        /// **English**: Adds a physical cleaning site to an existing active company. Submit the location address and optionally its positive area in square meters. Use for each office or building to be cleaned, not to create another company.
        ///
        /// **Deutsch**: Fügt einem vorhandenen aktiven Unternehmen einen zu reinigenden Standort hinzu. Adresse und optional die positive Fläche in Quadratmetern angeben. Für jedes zu reinigende Büro oder Gebäude verwenden, nicht zum Erstellen eines weiteren Unternehmens.
        /// </remarks>
        [HttpPost]
        public async Task<IActionResult> Create(
            [Range(1, int.MaxValue)] int companyId,
            [FromBody] CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.CreateAsync(
                companyId,
                dto,
                cancellationToken);

            if (result.Status ==
                CleaningLocationWriteResult.Success)
            {
                if (result.LocationId is not int locationId)
                {
                    return StatusCode(
                        500,
                        new ResponseAPI(500));
                }

                return CreatedAtAction(
                    nameof(GetById),
                    new { companyId, locationId },
                    new ResponseAPI(
                        201,
                        "Location created successfully"));
            }

            return MapWriteResult(
                result.Status,
                "Location created successfully");
        }

        /// <summary>Update cleaning location details</summary>
        /// <remarks>
        /// **English**: Changes the selected location's name, address and optional area. Use both the company and location IDs; the location remains assigned to its current company.
        ///
        /// **Deutsch**: Ändert Name, Adresse und optionale Fläche des ausgewählten Standorts. Unternehmens- und Standort-ID verwenden; der Standort bleibt seinem bisherigen Unternehmen zugeordnet.
        /// </remarks>
        [HttpPut("{locationId:int}")]
        public async Task<IActionResult> Update(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            [FromBody] CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.UpdateAsync(
                companyId,
                locationId,
                dto,
                cancellationToken);

            return MapWriteResult(
                result,
                "Location updated successfully");
        }

        /// <summary>Activate or deactivate a cleaning location</summary>
        /// <remarks>
        /// **English**: Changes a location's isActive status without deleting the location or its existing customer links. Reactivation requires an active parent company; a deactivated location cannot receive new customer access.
        ///
        /// **Deutsch**: Ändert den isActive-Status eines Standorts, ohne ihn oder bestehende Kundenzuordnungen zu löschen. Für die Reaktivierung muss das zugehörige Unternehmen aktiv sein; einem deaktivierten Standort können keine neuen Kundenberechtigungen zugewiesen werden.
        /// </remarks>
        [HttpPut("{locationId:int}/status")]
        public async Task<IActionResult> SetStatus(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            [FromBody] SetLocationStatusDTO dto,
            CancellationToken cancellationToken)
        {
            if (dto.IsActive is not bool isActive)
            {
                return BadRequest(new ResponseAPI(
                    400,
                    "Location status is required"));
            }

            var result = await _service.SetStatusAsync(
                companyId,
                locationId,
                isActive,
                cancellationToken);

            return MapWriteResult(
                result,
                "Location status updated successfully");
        }

        /// <summary>List customers assigned to a cleaning location</summary>
        /// <remarks>
        /// **English**: Returns the paginated stored customer access links for the selected site. The response contains each companyCustomerId and the associated customerUserId. Use to display and manage the site's assigned customer contacts; this list is not a live permission check.
        ///
        /// **Deutsch**: Liefert die paginierten gespeicherten Kundenzuordnungen des ausgewählten Standorts. Die Antwort enthält jeweils companyCustomerId und die zugehörige customerUserId. Zur Anzeige und Verwaltung zugewiesener Kundenkontakte verwenden; die Liste ist keine aktuelle Berechtigungsprüfung.
        /// </remarks>
        [HttpGet("{locationId:int}/customers")]
        public async Task<IActionResult> GetCustomers(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            [FromQuery] LocationCustomerParams parameters,
            CancellationToken cancellationToken)
        {
            var result = await _service.GetCustomersAsync(
                companyId,
                locationId,
                parameters,
                cancellationToken);

            if (result is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Location not found"));
            }

            return Ok(
                new Pagination<CustomerLocationAccessDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Grant a customer access to a cleaning location</summary>
        /// <remarks>
        /// **English**: Assigns an existing customer membership to a site in the same active company. Both the company and site must be active. First link the user to the company, then obtain the numeric companyCustomerId from the company customer list. Do not send the user GUID here.
        ///
        /// **Deutsch**: Weist einem Standort im selben aktiven Unternehmen eine vorhandene Kundenzuordnung zu. Unternehmen und Standort müssen aktiv sein. Zuerst das Konto mit dem Unternehmen verknüpfen, dann die numerische companyCustomerId aus der Unternehmenskundenliste abrufen. Hier nicht die Benutzer-GUID senden.
        /// </remarks>
        [HttpPost("{locationId:int}/customers")]
        public async Task<IActionResult> GrantAccess(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            [FromBody] GrantCustomerLocationAccessDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _service.GrantAccessAsync(
                companyId,
                locationId,
                dto.CompanyCustomerId,
                cancellationToken);

            return result switch
            {
                LocationAccessGrantResult.Granted =>
                    Ok(new ResponseAPI(
                        200,
                        "Location access granted successfully")),

                LocationAccessGrantResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Location not found")),

                LocationAccessGrantResult.CompanyCustomerNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Company customer not found")),

                LocationAccessGrantResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Company is inactive")),

                LocationAccessGrantResult.LocationInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Location is inactive")),

                LocationAccessGrantResult.CustomerNotEligible =>
                    Conflict(new ResponseAPI(
                        409,
                        "Customer is not eligible")),

                LocationAccessGrantResult.AlreadyGranted =>
                    Conflict(new ResponseAPI(
                        409,
                        "Location access already granted")),

                LocationAccessGrantResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

                _ => StatusCode(
                    500,
                    new ResponseAPI(500))
            };
        }

        /// <summary>Revoke customer access to a cleaning location</summary>
        /// <remarks>
        /// **English**: Removes only the specified customer's access to this location. Use the numeric companyCustomerId for that company; the account and company membership, as well as other site assignments, remain unchanged.
        ///
        /// **Deutsch**: Entfernt ausschließlich die Standortberechtigung des angegebenen Kunden. Die numerische companyCustomerId dieses Unternehmens verwenden; das Konto, die Unternehmenszuordnung und andere Standortzuordnungen bleiben unverändert.
        /// </remarks>
        [HttpDelete(
            "{locationId:int}/customers/{companyCustomerId:int}")]
        public async Task<IActionResult> RevokeAccess(
            [Range(1, int.MaxValue)] int companyId,
            [Range(1, int.MaxValue)] int locationId,
            [Range(1, int.MaxValue)] int companyCustomerId,
            CancellationToken cancellationToken)
        {
            var result = await _service.RevokeAccessAsync(
                companyId,
                locationId,
                companyCustomerId,
                cancellationToken);

            return result switch
            {
                LocationAccessRevokeResult.Revoked =>
                    Ok(new ResponseAPI(
                        200,
                        "Location access revoked successfully")),

                LocationAccessRevokeResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Location not found")),

                LocationAccessRevokeResult.NotGranted =>
                    NotFound(new ResponseAPI(
                        404,
                        "Location access not found")),

                LocationAccessRevokeResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

                _ => StatusCode(
                    500,
                    new ResponseAPI(500))
            };
        }

        private IActionResult MapWriteResult(
            CleaningLocationWriteResult result,
            string successMessage)
        {
            return result switch
            {
                CleaningLocationWriteResult.Success =>
                    Ok(new ResponseAPI(
                        200,
                        successMessage)),

                CleaningLocationWriteResult.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Company not found")),

                CleaningLocationWriteResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Location not found")),

                CleaningLocationWriteResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Company is inactive")),

                CleaningLocationWriteResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

                _ => StatusCode(
                    500,
                    new ResponseAPI(500))
            };
        }
    }
}