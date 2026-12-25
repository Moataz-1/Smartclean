using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.infrastructure.Data;
using System.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck
{
    public sealed partial class CleaningLocationRepository
    {
        private readonly AppDbContext _context;

        public CleaningLocationRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<CompanyPage<CleaningLocationListItemDTO>?>
            GetAllAsync(
                int companyId,
                CleaningLocationParams parameters,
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

            var query = _context.CleaningLocations
                .AsNoTracking()
                .Where(x => x.CompanyId == companyId);

            if (parameters.IsActive.HasValue)
            {
                query = query.Where(x =>
                    x.IsActive == parameters.IsActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(parameters.Search))
            {
                var search = EscapeLikePattern(
                    parameters.Search.Trim());

                var pattern = $"%{search}%";

                query = query.Where(x =>
                    EF.Functions.ILike(x.Name, pattern, "\\") ||
                    EF.Functions.ILike(x.City, pattern, "\\"));
            }

            var totalCount = await query.CountAsync(
                cancellationToken);

            var locations = await query
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .Skip((parameters.PageNumber - 1)
                    * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new CleaningLocationListItemDTO(
                    x.Id,
                    x.CompanyId,
                    x.Name,
                    x.City,
                    x.AreaInSquareMeters,
                    x.IsActive,
                    x.CustomerAccesses.Count
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<CleaningLocationListItemDTO>(
                locations,
                totalCount);
        }

        public Task<CleaningLocationDTO?> GetByIdAsync(
            int companyId,
            int locationId,
            CancellationToken cancellationToken = default)
        {
            return _context.CleaningLocations
                .AsNoTracking()
                .Where(x =>
                    x.CompanyId == companyId &&
                    x.Id == locationId)
                .Select(x => new CleaningLocationDTO(
                    x.Id,
                    x.CompanyId,
                    x.Name,
                    x.Street,
                    x.HouseNumber,
                    x.ZipCode,
                    x.City,
                    x.AreaInSquareMeters,
                    x.IsActive,
                    x.CreatedAtUtc
                ))
                .SingleOrDefaultAsync(cancellationToken);
        }

        public async Task<CleaningLocationCreateResult> CreateAsync(
            CleaningLocation location,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var companyActive = await _context.Companies
                    .AsNoTracking()
                    .Where(x => x.Id == location.CompanyId)
                    .Select(x => (bool?)x.IsActive)
                    .SingleOrDefaultAsync(cancellationToken);

                if (companyActive is null)
                {
                    return new CleaningLocationCreateResult(
                        CleaningLocationWriteResult.CompanyNotFound);
                }

                if (!companyActive.Value)
                {
                    return new CleaningLocationCreateResult(
                        CleaningLocationWriteResult.CompanyInactive);
                }

                _context.CleaningLocations.Add(location);

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return new CleaningLocationCreateResult(
                    CleaningLocationWriteResult.Success,
                    location.Id);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                _context.Entry(location).State =
                    EntityState.Detached;

                return new CleaningLocationCreateResult(
                    CleaningLocationWriteResult.ConcurrencyConflict);
            }
        }

        public async Task<CleaningLocationWriteResult> UpdateAsync(
            int companyId,
            int locationId,
            CleaningLocationWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var affectedRows = await _context.CleaningLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == locationId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.Name, dto.Name)
                        .SetProperty(x => x.Street, dto.Street)
                        .SetProperty(x => x.HouseNumber, dto.HouseNumber)
                        .SetProperty(x => x.ZipCode, dto.ZipCode)
                        .SetProperty(x => x.City, dto.City)
                        .SetProperty(
                            x => x.AreaInSquareMeters,
                            dto.AreaInSquareMeters),
                        cancellationToken);

                return affectedRows == 0
                    ? CleaningLocationWriteResult.LocationNotFound
                    : CleaningLocationWriteResult.Success;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return CleaningLocationWriteResult.ConcurrencyConflict;
            }
        }

        public async Task<CleaningLocationWriteResult> SetStatusAsync(
            int companyId,
            int locationId,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var query = _context.CleaningLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == locationId);

                if (isActive)
                {
                    var companyActive = await query
                        .AsNoTracking()
                        .Select(x => (bool?)x.Company.IsActive)
                        .SingleOrDefaultAsync(cancellationToken);

                    if (companyActive is null)
                    {
                        return CleaningLocationWriteResult
                            .LocationNotFound;
                    }

                    if (!companyActive.Value)
                    {
                        return CleaningLocationWriteResult
                            .CompanyInactive;
                    }
                }

                var affectedRows = await query
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.IsActive, isActive),
                        cancellationToken);

                if (affectedRows == 0)
                {
                    return CleaningLocationWriteResult
                        .LocationNotFound;
                }

                await transaction.CommitAsync(
                    cancellationToken);

                return CleaningLocationWriteResult.Success;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return CleaningLocationWriteResult.ConcurrencyConflict;
            }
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

        private static bool IsWriteConflict(Exception exception)
        {
            for (Exception? current = exception;
                 current != null;
                 current = current.InnerException)
            {
                if (current is DbUpdateConcurrencyException)
                {
                    return true;
                }

                if (current is PostgresException pg &&
                    pg.SqlState is
                        PostgresErrorCodes.SerializationFailure or
                        PostgresErrorCodes.DeadlockDetected or
                        PostgresErrorCodes.ForeignKeyViolation)
                {
                    return true;
                }
            }

            return false;
        }
    }
}