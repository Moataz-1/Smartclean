using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Enums;

namespace Smartclean.Application.Interfaces.CleanCheck
{
    public interface IContractRepository
    {
        Task<CompanyPage<ContractListItemDTO>?> GetAllAsync(
            int companyId,
            ContractParams parameters,
            CancellationToken cancellationToken = default);

        Task<ContractDTO?> GetByIdAsync(
            int companyId,
            int contractId,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> CreateAsync(
            int companyId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> UpdateAsync(
            int companyId,
            int contractId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> SetStatusAsync(
            int companyId,
            int contractId,
            ContractStatus status,
            CancellationToken cancellationToken = default,
            DateOnly? actualEndDate = null);

        Task<CompanyPage<ContractLocationDTO>?> GetLocationsAsync(
            int companyId,
            int contractId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> AddLocationAsync(
            int companyId,
            int contractId,
            ContractLocationCreateDTO dto,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> UpdateLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            ContractLocationWriteDTO dto,
            CancellationToken cancellationToken = default);

        Task<ContractOperationResult> RemoveLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            CancellationToken cancellationToken = default);
    }
}