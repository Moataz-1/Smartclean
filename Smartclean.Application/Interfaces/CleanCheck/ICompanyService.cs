using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.Application.Services.CleanCheck
{
    public interface ICompanyService
    {
        Task<CompanyPage<CompanyListItemDTO>> GetAllAsync(
            CompanyParams parameters,
            CancellationToken cancellationToken = default);

        Task<CompanyDTO?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<int> CreateAsync(
            CompanyWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<CompanyWriteResult> UpdateAsync(
            int id,
            CompanyWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<CompanyWriteResult> SetStatusAsync(
            int id,
            bool isActive,
            CancellationToken cancellationToken = default);

        Task<CompanyPage<CompanyCustomerDTO>?> GetCustomersAsync(
            int companyId,
            CompanyCustomerParams parameters,
            CancellationToken cancellationToken = default);

        Task<CompanyCustomerLinkResult> LinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default);

        Task<CompanyCustomerUnlinkResult> UnlinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default);
    }
}