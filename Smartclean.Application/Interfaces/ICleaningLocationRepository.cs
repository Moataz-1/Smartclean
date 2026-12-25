using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck
{
    public enum CleaningLocationWriteResult
    {
        Success,
        CompanyNotFound,
        CompanyInactive,
        LocationNotFound,
        ConcurrencyConflict
    }

    public sealed record CleaningLocationCreateResult(
        CleaningLocationWriteResult Status,
        int? LocationId = null
    );

    public enum LocationAccessGrantResult
    {
        Granted,
        LocationNotFound,
        CompanyInactive,
        LocationInactive,
        CompanyCustomerNotFound,
        CustomerNotEligible,
        AlreadyGranted,
        ConcurrencyConflict
    }

    public enum LocationAccessRevokeResult
    {
        Revoked,
        LocationNotFound,
        NotGranted,
        ConcurrencyConflict
    }

    public interface ICleaningLocationRepository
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
            CleaningLocation location,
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