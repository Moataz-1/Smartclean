using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck
{
    public interface ICleaningLocationService
    {
        Task<CompanyPage<CleaningLocationListItemDTO>?> GetAllAsync(
            int companyId,
            CleaningLocationParams parameters,
            CancellationToken cancellationToken = default);

        Task<CleaningLocationDTO?> GetByIdAsync(
            int companyId,
            int locationId,
            CancellationToken cancellationToken = default);

        Task<CleaningLocationCreateResult> CreateAsync(
            int companyId,
            CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<CleaningLocationWriteResult> UpdateAsync(
            int companyId,
            int locationId,
            CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<CleaningLocationWriteResult> SetStatusAsync(
            int companyId,
            int locationId,
            bool isActive,
            CancellationToken cancellationToken = default);

        Task<CompanyPage<CustomerLocationAccessDTO>?> GetCustomersAsync(
            int companyId,
            int locationId,
            LocationCustomerParams parameters,
            CancellationToken cancellationToken = default);

        Task<LocationAccessGrantResult> GrantAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default);

        Task<LocationAccessRevokeResult> RevokeAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default);
    }
}