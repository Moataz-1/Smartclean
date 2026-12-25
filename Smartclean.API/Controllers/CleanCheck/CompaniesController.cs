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

        /// <summary>List customer companies</summary>
        /// <remarks>
        /// **English**: Returns a paginated list of registered cleaning-service customers (companies), optionally filtered by search and active status. Use to select or manage a company; this is not a list of its cleaning locations.
        ///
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

        /// <summary>Get company details</summary>
        /// <remarks>
        /// **English**: Returns the company with the numeric ID id, including its contact and address data. Use for the company detail or edit page before managing its locations and customer accounts.
        ///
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
                    "Company not found"));
            }

            return Ok(company);
        }

        /// <summary>Create a customer company</summary>
        /// <remarks>
        /// **English**: Registers a new customer company with its name, address and optional contact details. Create it before adding cleaning locations or linking customer accounts. Read the created company via the Location response header.
        ///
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
                    "Company created successfully"));
        }

        /// <summary>Update company details</summary>
        /// <remarks>
        /// **English**: Updates the contact and address data of the company identified by id. Use for editing company information; it does not change location details or customer memberships.
        ///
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
                "Company updated successfully");
        }

        /// <summary>Activate or deactivate a company</summary>
        /// <remarks>
        /// **English**: Changes the company's isActive status without deleting it or its locations and memberships. An inactive company cannot receive new locations or new location access grants.
        ///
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
                    "Company status is required"));
            }

            var result = await _companyService.SetStatusAsync(
                id,
                isActive,
                cancellationToken);

            return MapWriteResult(
                result,
                "Company status updated successfully");
        }

        /// <summary>List customers linked to a company</summary>
        /// <remarks>
        /// **English**: Returns the paginated customer accounts linked to company id. Each item contains its numeric membership id (companyCustomerId) and its account identifier (customerUserId). Use the membership id for assigning access to a location.
        ///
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
                    "Company not found"));
            }

            return Ok(new Pagination<CompanyCustomerDTO>(
                parameters.PageNumber,
                parameters.PageSize,
                result.TotalCount,
                result.Items));
        }

        /// <summary>Link a customer account to a company</summary>
        /// <remarks>
        /// **English**: Links an existing eligible customer account to the selected company. Send the customer's account identifier as customerUserId (normally a GUID), not a numeric companyCustomerId. Next, list company customers to obtain the membership ID needed for location access.
        ///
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
                        "Customer linked successfully")),

                CompanyCustomerLinkResult.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Company not found")),

                CompanyCustomerLinkResult.CustomerNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Customer not found")),

                CompanyCustomerLinkResult.CompanyInactive =>
                    Conflict(new ResponseAPI(
                        409,
                        "Company is inactive")),

                CompanyCustomerLinkResult.CustomerNotEligible =>
                    Conflict(new ResponseAPI(
                        409,
                        "Customer is not eligible")),

                CompanyCustomerLinkResult.AlreadyLinked =>
                    Conflict(new ResponseAPI(
                        409,
                        "Customer is already linked")),

                CompanyCustomerLinkResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }

        /// <summary>Unlink a customer from a company</summary>
        /// <remarks>
        /// **English**: Removes the account's membership in the selected company and automatically removes that membership's location access. Use customerUserId, not the membership ID. The account itself and its memberships in other companies are preserved.
        ///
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
                        "Customer unlinked successfully")),

                CompanyCustomerUnlinkResult.CompanyNotFound =>
                    NotFound(new ResponseAPI(
                        404,
                        "Company not found")),

                CompanyCustomerUnlinkResult.NotLinked =>
                    NotFound(new ResponseAPI(
                        404,
                        "Customer is not linked")),

                CompanyCustomerUnlinkResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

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
                        "Company not found")),

                CompanyWriteResult.ConcurrencyConflict =>
                    Conflict(new ResponseAPI(
                        409,
                        "Concurrent modification detected")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }
    }
}