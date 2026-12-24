using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.Application.Interfaces.CleanCheck
{
    public sealed record CompanyPage<T>(
        IReadOnlyList<T> Items,
        int TotalCount
    );

    public enum CompanyWriteResult
    {
        Success,
        NotFound,
        ConcurrencyConflict
    }

    public enum CompanyCustomerLinkResult
    {
        Linked,
        CompanyNotFound,
        CompanyInactive,
        CustomerNotFound,
        CustomerNotEligible,
        AlreadyLinked,
        ConcurrencyConflict
    }

    public enum CompanyCustomerUnlinkResult
    {
        Removed,
        CompanyNotFound,
        NotLinked,
        ConcurrencyConflict
    }

    public interface ICompanyRepository
    {
        Task<CompanyPage<CompanyListItemDTO>> GetAllAsync(
            CompanyParams parameters,
            CancellationToken cancellationToken = default);

        Task<CompanyDTO?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<int> CreateAsync(
            Company company,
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