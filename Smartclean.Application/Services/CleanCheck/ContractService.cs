using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Enums;

namespace Smartclean.Application.Services.CleanCheck
{
    public sealed class ContractService : IContractService
    {
        private readonly IContractRepository _repository;

        public ContractService(IContractRepository repository)
        {
            _repository = repository;
        }

        public Task<CompanyPage<ContractListItemDTO>?> GetAllAsync(
            int companyId,
            ContractParams parameters,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetAllAsync(
                companyId, parameters, cancellationToken);
        }

        public Task<ContractDTO?> GetByIdAsync(
            int companyId,
            int contractId,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetByIdAsync(
                companyId, contractId, cancellationToken);
        }

        public Task<ContractOperationResult> CreateAsync(
            int companyId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.CreateAsync(
                companyId, dto, cancellationToken);
        }

        public Task<ContractOperationResult> UpdateAsync(
            int companyId,
            int contractId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.UpdateAsync(
                companyId, contractId, dto, cancellationToken);
        }

        public Task<ContractOperationResult> SetStatusAsync(
            int companyId,
            int contractId,
            ContractStatus status,
            CancellationToken cancellationToken = default,
            DateOnly? actualEndDate = null)
        {
            return _repository.SetStatusAsync(
                companyId, contractId, status, cancellationToken, actualEndDate);
        }

        public Task<CompanyPage<ContractLocationDTO>?> GetLocationsAsync(
            int companyId,
            int contractId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetLocationsAsync(
                companyId, contractId, pageNumber,
                pageSize, cancellationToken);
        }

        public Task<ContractOperationResult> AddLocationAsync(
            int companyId,
            int contractId,
            ContractLocationCreateDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.AddLocationAsync(
                companyId, contractId, dto, cancellationToken);
        }

        public Task<ContractOperationResult> UpdateLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            ContractLocationWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.UpdateLocationAsync(
                companyId, contractId, contractLocationId,
                dto, cancellationToken);
        }

        public Task<ContractOperationResult> RemoveLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            CancellationToken cancellationToken = default)
        {
            return _repository.RemoveLocationAsync(
                companyId, contractId,
                contractLocationId, cancellationToken);
        }
    }
}