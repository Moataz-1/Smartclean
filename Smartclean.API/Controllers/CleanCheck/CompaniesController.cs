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