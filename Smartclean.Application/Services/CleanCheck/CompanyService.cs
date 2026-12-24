using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.Application.Services.CleanCheck
{
    public sealed class CompanyService : ICompanyService
    {
        private readonly ICompanyRepository _repository;

        public CompanyService(ICompanyRepository repository)
        {
            _repository = repository;
        }

        public Task<CompanyPage<CompanyListItemDTO>> GetAllAsync(
            CompanyParams parameters,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetAllAsync(
                parameters, cancellationToken);
        }

        public Task<CompanyDTO?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetByIdAsync(
                id, cancellationToken);
        }

        public Task<int> CreateAsync(
            CompanyWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            var data = Normalize(dto);

            var company = new Company
            {
                Name = data.Name,
                Email = data.Email,
                Phone = data.Phone,
                Street = data.Street,
                HouseNumber = data.HouseNumber,
                ZipCode = data.ZipCode,
                City = data.City,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            return _repository.CreateAsync(
                company, cancellationToken);
        }

        public Task<CompanyWriteResult> UpdateAsync(
            int id,
            CompanyWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.UpdateAsync(
                id,
                Normalize(dto),
                cancellationToken);
        }

        public Task<CompanyWriteResult> SetStatusAsync(
            int id,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            return _repository.SetStatusAsync(
                id,
                isActive,
                cancellationToken);
        }

        public Task<CompanyPage<CompanyCustomerDTO>?> GetCustomersAsync(
            int companyId,
            CompanyCustomerParams parameters,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetCustomersAsync(
                companyId,
                parameters,
                cancellationToken);
        }

        public Task<CompanyCustomerLinkResult> LinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default)
        {
            return _repository.LinkCustomerAsync(
                companyId,
                customerUserId.Trim(),
                cancellationToken);
        }

        public Task<CompanyCustomerUnlinkResult> UnlinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default)
        {
            return _repository.UnlinkCustomerAsync(
                companyId,
                customerUserId.Trim(),
                cancellationToken);
        }

        private static CompanyWriteDTO Normalize(
            CompanyWriteDTO dto)
        {
            return new CompanyWriteDTO
            {
                Name = dto.Name.Trim(),
                Email = NormalizeOptional(dto.Email),
                Phone = NormalizeOptional(dto.Phone),
                Street = dto.Street.Trim(),
                HouseNumber = dto.HouseNumber.Trim(),
                ZipCode = dto.ZipCode.Trim(),
                City = dto.City.Trim()
            };
        }

        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : value.Trim();
        }
    }
}