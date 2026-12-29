using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Contracts.Validation;
using Smartclean.Domain.Constants;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.API.Controllers.CleanCheck
{
    [ApiController]
    [Route("api/companies")]
    [Authorize(
        AuthenticationSchemes =
            JwtBearerDefaults.AuthenticationScheme,
        Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public sealed class CompaniesController : ControllerBase
    {
        private readonly ICompanyService _companyService;

        public CompaniesController(
            ICompanyService companyService)
        {
            _companyService = companyService;
        }

        /// <summary>Kundenunternehmen auflisten</summary>
        /// <remarks>
        /// **Deutsch**: Liefert eine paginierte Liste der registrierten Kundenunternehmen, optional nach Suchbegriff und aktivem Status gefiltert. Zur Auswahl oder Verwaltung eines Unternehmens verwenden; dies ist keine Liste seiner Reinigungsstandorte.
        /// </remarks>
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] CompanyParams parameters,
            CancellationToken cancellationToken)
        {
            var result = await _companyService.GetAllAsync(
                parameters,
                cancellationToken);

            return Ok(new Pagination<CompanyListItemDTO>(
                parameters.PageNumber,
                parameters.PageSize,
                result.TotalCount,
                result.Items));
        }

        /// <summary>Unternehmensdetails abrufen</summary>
        /// <remarks>
        /// **Deutsch**: Liefert das Unternehmen mit der numerischen ID id einschließlich Kontakt- und Adressdaten. Für die Unternehmensdetail- oder Bearbeitungsseite verwenden, bevor Standorte und Kundenkonten verwaltet werden.
        /// </remarks>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(
            [Range(1, int.MaxValue)] int id,
            CancellationToken cancellationToken)
        {
            var company = await _companyService.GetByIdAsync(
                id,
                cancellationToken);

            if (company is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Unternehmen nicht gefunden"));
            }

            return Ok(company);
        }

        /// <summary>Kundenunternehmen erstellen</summary>
        /// <remarks>
        /// **Deutsch**: Registriert ein neues Kundenunternehmen mit Name, Adresse und optionalen Kontaktdaten. Vor dem Anlegen von Reinigungsstandorten oder Verknüpfen von Kundenkonten erstellen. Das erstellte Unternehmen über den Location-Header abrufen.
        /// </remarks>
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] CompanyWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var id = await _companyService.CreateAsync(
                dto,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id },
                new ResponseAPI(
                    201,
                    "Unternehmen erfolgreich erstellt"));
        }

        /// <summary>Unternehmensdaten bearbeiten</summary>
        /// <remarks>
        /// **Deutsch**: Aktualisiert die Kontakt- und Adressdaten des Unternehmens mit der ID id. Zum Bearbeiten der Unternehmensdaten verwenden; Standortdaten und Kundenzuordnungen werden nicht geändert.
        /// </remarks>
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(
            [Range(1, int.MaxValue)] int id,
            [FromBody] CompanyWriteDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _companyService.UpdateAsync(
                id,
                dto,
                cancellationToken);

            return MapWriteResult(
                result,
                "Unternehmen erfolgreich aktualisiert");
        }

        /// <summary>Unternehmen aktivieren oder deaktivieren</summary>
        /// <remarks>
        /// **Deutsch**: Ändert den isActive-Status des Unternehmens, ohne es oder seine Standorte und Kundenzuordnungen zu löschen. Ein inaktives Unternehmen kann keine neuen Standorte oder neuen Standortberechtigungen erhalten.
        /// </remarks>
        [HttpPut("{id:int}/status")]
        public async Task<IActionResult> SetStatus(
            [Range(1, int.MaxValue)] int id,
            [FromBody] SetCompanyStatusDTO dto,
            CancellationToken cancellationToken)
        {
            if (dto.IsActive is not bool isActive)
            {
                return BadRequest(new ResponseAPI(
                    400,
                    "Unternehmensstatus erforderlich"));
            }

            var result = await _companyService.SetStatusAsync(
                id,
                isActive,
                cancellationToken);

            return MapWriteResult(
                result,
                "Unternehmensstatus erfolgreich aktualisiert");
        }

        /// <summary>Zugeordnete Kunden eines Unternehmens auflisten</summary>
        /// <remarks>
        /// **Deutsch**: Liefert die paginierte Liste der mit Unternehmen id verknüpften Kundenkonten. Jeder Eintrag enthält die numerische Zuordnungs-ID (companyCustomerId) und die Konto-ID (customerUserId). Für die Vergabe von Standortberechtigungen die Zuordnungs-ID verwenden.
        /// </remarks>
        [HttpGet("{id:int}/customers")]
        public async Task<IActionResult> GetCustomers(
            [Range(1, int.MaxValue)] int id,
            [FromQuery] CompanyCustomerParams parameters,
            CancellationToken cancellationToken)
        {
            var result = await _companyService.GetCustomersAsync(
                id,
                parameters,
                cancellationToken);

            if (result is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Unternehmen nicht gefunden"));
            }

            return Ok(new Pagination<CompanyCustomerDTO>(
                parameters.PageNumber,
                parameters.PageSize,
                result.TotalCount,
                result.Items));
        }

        /// <summary>Kundenkonto einem Unternehmen zuordnen</summary>
        /// <remarks>
        /// **Deutsch**: Verknüpft ein vorhandenes berechtigtes Kundenkonto mit dem ausgewählten Unternehmen. Die Konto-ID als customerUserId (normalerweise eine GUID) senden, nicht die numerische companyCustomerId. Anschließend die Unternehmenskunden abrufen, um die Zuordnungs-ID für Standortberechtigungen zu erhalten.
        /// </remarks>
        [HttpPost("{id:int}/customers")]
        public async Task<IActionResult> LinkCustomer(
            [Range(1, int.MaxValue)] int id,
            [FromBody] LinkCompanyCustomerDTO dto,
            CancellationToken cancellationToken)
        {
            var result = await _companyService.LinkCustomerAsync(
                id,
                dto.CustomerUserId,
                cancellationToken);

            return result switch
            {
                CompanyCustomerLinkResult.Linked =>
                    Ok(new ResponseAPI(
                        200,
                        "Kunde erfolgreich zugeordnet")),

                CompanyCustomerLinkResult.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Unternehmen nicht gefunden")),

                CompanyCustomerLinkResult.CustomerNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Kunde nicht gefunden")),

                CompanyCustomerLinkResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Unternehmen ist inaktiv")),

                CompanyCustomerLinkResult.CustomerNotEligible =>
                    Conflict(new ResponseAPI(
                        409,
                        "Kunde ist nicht berechtigt")),

                CompanyCustomerLinkResult.AlreadyLinked =>
                    Conflict(new ResponseAPI(
                        409,
                        "Kunde ist bereits zugeordnet")),

                CompanyCustomerLinkResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }

        /// <summary>Kundenkonto von einem Unternehmen trennen</summary>
        /// <remarks>
        /// **Deutsch**: Entfernt die Zuordnung des Kontos zum ausgewählten Unternehmen und automatisch die zugehörigen Standortberechtigungen. customerUserId statt der Zuordnungs-ID verwenden. Das Konto selbst und seine Zuordnungen zu anderen Unternehmen bleiben erhalten.
        /// </remarks>
        [HttpDelete("{id:int}/customers/{customerUserId}")]
        public async Task<IActionResult> UnlinkCustomer(
            [Range(1, int.MaxValue)] int id,

            [Required]
            [StringLength(128)]
            [TextInput]
            string customerUserId,

            CancellationToken cancellationToken)
        {
            var result = await _companyService.UnlinkCustomerAsync(
                id,
                customerUserId,
                cancellationToken);

            return result switch
            {
                CompanyCustomerUnlinkResult.Removed =>
                    Ok(new ResponseAPI(
                        200,
                        "Kundenzuordnung erfolgreich entfernt")),

                CompanyCustomerUnlinkResult.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Unternehmen nicht gefunden")),

                CompanyCustomerUnlinkResult.NotLinked =>
                    NotFound(new ResponseAPI(
                        404,
                        "Kunde ist nicht zugeordnet")),

                CompanyCustomerUnlinkResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }

        private IActionResult MapWriteResult(
            CompanyWriteResult result,
            string successMessage)
        {
            return result switch
            {
                CompanyWriteResult.Success =>
                    Ok(new ResponseAPI(
                        200,
                        successMessage)),

                CompanyWriteResult.NotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Unternehmen nicht gefunden")),

                CompanyWriteResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Gleichzeitige Änderung erkannt")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }
    }
}