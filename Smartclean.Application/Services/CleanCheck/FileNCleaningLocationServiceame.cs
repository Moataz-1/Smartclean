using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;

namespace Smartclean.Application.Services.CleanCheck
{
    public sealed class CleaningLocationService
        : ICleaningLocationService
    {
        private readonly ICleaningLocationRepository _repository;

        public CleaningLocationService(
            ICleaningLocationRepository repository)
        {
            _repository = repository;
        }

        public Task<CompanyPage<CleaningLocationListItemDTO>?>
            GetAllAsync(
                int companyId,
                CleaningLocationParams parameters,
                CancellationToken cancellationToken = default)
        {
            return _repository.GetAllAsync(
                companyId,
                parameters,
                cancellationToken);
        }

        public Task<CleaningLocationDTO?> GetByIdAsync(
            int companyId,
            int locationId,
            CancellationToken cancellationToken = default)
        {
            return _repository.GetByIdAsync(
                companyId,
                locationId,
                cancellationToken);
        }

        public Task<CleaningLocationCreateResult> CreateAsync(
            int companyId,
            CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            var data = Normalize(dto);

            var location = new CleaningLocation
            {
                CompanyId = companyId,
                Name = data.Name,
                Street = data.Street,
                HouseNumber = data.HouseNumber,
                ZipCode = data.ZipCode,
                City = data.City,
                AreaInSquareMeters = data.AreaInSquareMeters,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            return _repository.CreateAsync(
                location,
                cancellationToken);
        }

        public Task<CleaningLocationWriteResult> UpdateAsync(
            int companyId,
            int locationId,
            CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            return _repository.UpdateAsync(
                companyId,
                locationId,
                Normalize(dto),
                cancellationToken);
        }

        public Task<CleaningLocationWriteResult> SetStatusAsync(
            int companyId,
            int locationId,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            return _repository.SetStatusAsync(
                companyId,
                locationId,
                isActive,
                cancellationToken);
        }

        public Task<CompanyPage<CustomerLocationAccessDTO>?>
            GetCustomersAsync(
                int companyId,
                int locationId,
                LocationCustomerParams parameters,
                CancellationToken cancellationToken = default)
        {
            return _repository.GetCustomersAsync(
                companyId,
                locationId,
                parameters,
                cancellationToken);
        }

        public Task<LocationAccessGrantResult> GrantAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default)
        {
            return _repository.GrantAccessAsync(
                companyId,
                locationId,
                companyCustomerId,
                cancellationToken);
        }

        public Task<LocationAccessRevokeResult> RevokeAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default)
        {
            return _repository.RevokeAccessAsync(
                companyId,
                locationId,
                companyCustomerId,
                cancellationToken);
        }

        private static CleaningLocationWriteDTO Normalize(
            CleaningLocationWriteDTO dto)
        {
            return new CleaningLocationWriteDTO
            {
                Name = dto.Name.Trim(),
                Street = dto.Street.Trim(),
                HouseNumber = dto.HouseNumber.Trim(),
                ZipCode = dto.ZipCode.Trim(),
                City = dto.City.Trim(),
                AreaInSquareMeters = dto.AreaInSquareMeters
            };
        }
    }
}