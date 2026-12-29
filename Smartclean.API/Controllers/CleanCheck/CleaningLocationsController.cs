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

        /// <summary>Reinigungsstandorte eines Unternehmens auflisten</summary>
        /// <remarks>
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
                    "Unternehmen nicht gefunden"));
            }

            return Ok(
                new Pagination<CleaningLocationListItemDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Reinigungsstandort abrufen</summary>
        /// <remarks>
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
                    "Standort nicht gefunden"));
            }

            return Ok(location);
        }

        /// <summary>Reinigungsstandort erstellen</summary>
        /// <remarks>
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
                        "Standort erfolgreich erstellt"));
            }

            return MapWriteResult(
                result.Status,
                "Standort erfolgreich erstellt");
        }

        /// <summary>Reinigungsstandort bearbeiten</summary>
        /// <remarks>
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
                "Standort erfolgreich aktualisiert");
        }

        /// <summary>Reinigungsstandort aktivieren oder deaktivieren</summary>
        /// <remarks>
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
                    "Standortstatus erforderlich"));
            }

            var result = await _service.SetStatusAsync(
                companyId,
                locationId,
                isActive,
                cancellationToken);

            return MapWriteResult(
                result,
                "Standortstatus erfolgreich aktualisiert");
        }

        /// <summary>Zugeordnete Kunden eines Reinigungsstandorts auflisten</summary>
        /// <remarks>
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
                    "Standort nicht gefunden"));
            }

            return Ok(
                new Pagination<CustomerLocationAccessDTO>(
                    parameters.PageNumber,
                    parameters.PageSize,
                    result.TotalCount,
                    result.Items));
        }

        /// <summary>Kunden Zugriff auf einen Reinigungsstandort gewähren</summary>
        /// <remarks>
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
                        "Standortzugriff erfolgreich erteilt")),

                LocationAccessGrantResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Standort nicht gefunden")),

                LocationAccessGrantResult.CompanyCustomerNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Unternehmenskunde nicht gefunden")),

                LocationAccessGrantResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Unternehmen ist inaktiv")),

                LocationAccessGrantResult.LocationInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Standort ist inaktiv")),

                LocationAccessGrantResult.CustomerNotEligible =>
                    Conflict(new ResponseAPI(
                        409,
                        "Kunde ist nicht berechtigt")),

                LocationAccessGrantResult.AlreadyGranted =>
                    Conflict(new ResponseAPI(
                        409,
                        "Standortzugriff bereits erteilt")),

                LocationAccessGrantResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(
                    500,
                    new ResponseAPI(500))
            };
        }

        /// <summary>Kundenzugriff auf einen Reinigungsstandort entziehen</summary>
        /// <remarks>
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
                        "Standortzugriff erfolgreich entzogen")),

                LocationAccessRevokeResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Standort nicht gefunden")),

                LocationAccessRevokeResult.NotGranted =>
                    NotFound(new ResponseAPI(
                        404,
                        "Standortzugriff nicht gefunden")),

                LocationAccessRevokeResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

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
                        "Unternehmen nicht gefunden")),

                CleaningLocationWriteResult.LocationNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Standort nicht gefunden")),

                CleaningLocationWriteResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Unternehmen ist inaktiv")),

                CleaningLocationWriteResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(
                    500,
                    new ResponseAPI(500))
            };
        }
    }
}