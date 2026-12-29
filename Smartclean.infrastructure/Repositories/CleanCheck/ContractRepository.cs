using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck
{
    public sealed partial class ContractRepository
    : IContractRepository
    {
        private readonly AppDbContext _context;

        public ContractRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<CompanyPage<ContractListItemDTO>?> GetAllAsync(
            int companyId,
            ContractParams parameters,
            CancellationToken cancellationToken = default)
        {
            ValidatePagination(
                parameters.PageNumber,
                parameters.PageSize);

            var companyExists = await _context.Companies
                .AnyAsync(x => x.Id == companyId,
                    cancellationToken);

            if (!companyExists)
            {
                return null;
            }

            var query = _context.Contracts
                .AsNoTracking()
                .Where(x => x.CompanyId == companyId);

            if (parameters.Status.HasValue)
            {
                query = query.Where(x =>
                    x.Status == parameters.Status.Value);
            }

            if (!string.IsNullOrWhiteSpace(parameters.Search))
            {
                var search = EscapeLikePattern(
                    parameters.Search.Trim());

                var pattern = $"%{search}%";

                query = query.Where(x =>
                    EF.Functions.ILike(
                        x.ContractNumber,
                        pattern,
                        "\\"));
            }

            var totalCount = await query.CountAsync(
                cancellationToken);

            var contracts = await query
                .OrderByDescending(x => x.StartDate)
                .ThenByDescending(x => x.Id)
                .Skip((parameters.PageNumber - 1)
                    * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new ContractListItemDTO(
                    x.Id,
                    x.CompanyId,
                    x.ContractNumber,
                    x.StartDate,
                    x.EndDate,
                    x.Currency,
                    x.Status,
                    x.ContractLocations.Count,
                    x.ActualEndDate
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<ContractListItemDTO>(
                contracts,
                totalCount);
        }

        public Task<ContractDTO?> GetByIdAsync(
            int companyId,
            int contractId,
            CancellationToken cancellationToken = default)
        {
            return _context.Contracts
                .AsNoTracking()
                .Where(x =>
                    x.CompanyId == companyId &&
                    x.Id == contractId)
                .Select(x => new ContractDTO(
                    x.Id,
                    x.CompanyId,
                    x.ContractNumber,
                    x.StartDate,
                    x.EndDate,
                    x.Currency,
                    x.Status,
                    x.CreatedAtUtc,
                    x.ActualEndDate
                ))
                .SingleOrDefaultAsync(cancellationToken);
        }

        public async Task<CompanyPage<ContractLocationDTO>?> GetLocationsAsync(
            int companyId,
            int contractId,
            int pageNumber,
            int pageSize,
            CancellationToken cancellationToken = default)
        {
            ValidatePagination(pageNumber, pageSize);

            var contractExists = await _context.Contracts
                .AnyAsync(x =>
                    x.CompanyId == companyId &&
                    x.Id == contractId,
                    cancellationToken);

            if (!contractExists)
            {
                return null;
            }

            var query = _context.ContractLocations
                .AsNoTracking()
                .Where(x =>
                    x.CompanyId == companyId &&
                    x.ContractId == contractId);

            var totalCount = await query.CountAsync(
                cancellationToken);

            var locations = await query
                .OrderBy(x => x.Location.Name)
                .ThenBy(x => x.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new ContractLocationDTO(
                    x.Id,
                    x.CompanyId,
                    x.ContractId,
                    x.LocationId,
                    x.Location.Name,
                    x.AgreedMonthlyRevenue,
                    x.StartDate,
                    x.EndDate
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<ContractLocationDTO>(
                locations,
                totalCount);
        }

        private static string EscapeLikePattern(string value)
        {
            return value
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");
        }

        private static void ValidatePagination(
            int pageNumber,
            int pageSize)
        {
            if (pageNumber < 1 || pageNumber > 10000)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pageNumber));
            }

            if (pageSize < 1 || pageSize > 50)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pageSize));
            }
        }
    }
}