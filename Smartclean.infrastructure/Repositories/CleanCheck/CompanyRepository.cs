using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.infrastructure.Data;
using System.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck
{
    public sealed class CompanyRepository : ICompanyRepository
    {
        private readonly AppDbContext _context;

        public CompanyRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<CompanyPage<CompanyListItemDTO>> GetAllAsync(
            CompanyParams parameters,
            CancellationToken cancellationToken = default)
        {
            ValidatePagination(
                parameters.PageNumber,
                parameters.PageSize);

            var query = _context.Companies.AsNoTracking();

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

            var companies = await query
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .Skip((parameters.PageNumber - 1)
                    * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new CompanyListItemDTO(
                    x.Id,
                    x.Name,
                    x.City,
                    x.IsActive,
                    x.Customers.Count
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<CompanyListItemDTO>(
                companies,
                totalCount);
        }

        public Task<CompanyDTO?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            return _context.Companies
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new CompanyDTO(
                    x.Id,
                    x.Name,
                    x.Email,
                    x.Phone,
                    x.Street,
                    x.HouseNumber,
                    x.ZipCode,
                    x.City,
                    x.IsActive,
                    x.CreatedAtUtc
                ))
                .SingleOrDefaultAsync(cancellationToken);
        }

        public async Task<int> CreateAsync(
            Company company,
            CancellationToken cancellationToken = default)
        {
            await _context.Companies.AddAsync(
                company,
                cancellationToken);

            await _context.SaveChangesAsync(
                cancellationToken);

            return company.Id;
        }

        public async Task<CompanyWriteResult> UpdateAsync(
            int id,
            CompanyWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var affectedRows = await _context.Companies
                    .Where(x => x.Id == id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.Name, dto.Name)
                        .SetProperty(x => x.Email, dto.Email)
                        .SetProperty(x => x.Phone, dto.Phone)
                        .SetProperty(x => x.Street, dto.Street)
                        .SetProperty(x => x.HouseNumber, dto.HouseNumber)
                        .SetProperty(x => x.ZipCode, dto.ZipCode)
                        .SetProperty(x => x.City, dto.City),
                        cancellationToken);

                return affectedRows == 0
                    ? CompanyWriteResult.NotFound
                    : CompanyWriteResult.Success;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return CompanyWriteResult.ConcurrencyConflict;
            }
        }

        public async Task<CompanyWriteResult> SetStatusAsync(
            int id,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var affectedRows = await _context.Companies
                    .Where(x => x.Id == id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.IsActive, isActive),
                        cancellationToken);

                return affectedRows == 0
                    ? CompanyWriteResult.NotFound
                    : CompanyWriteResult.Success;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return CompanyWriteResult.ConcurrencyConflict;
            }
        }

        public async Task<CompanyPage<CompanyCustomerDTO>?> GetCustomersAsync(
            int companyId,
            CompanyCustomerParams parameters,
            CancellationToken cancellationToken = default)
        {
            ValidatePagination(
                parameters.PageNumber,
                parameters.PageSize);

            var companyExists = await _context.Companies
                .AnyAsync(
                    x => x.Id == companyId,
                    cancellationToken);

            if (!companyExists)
            {
                return null;
            }

            var query = _context.CompanyCustomers
                .AsNoTracking()
                .Where(x => x.CompanyId == companyId);

            var totalCount = await query.CountAsync(
                cancellationToken);

            var customers = await query
                .OrderBy(x => x.CustomerUser.Name)
                .ThenBy(x => x.Id)
                .Skip((parameters.PageNumber - 1)
                    * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new CompanyCustomerDTO(
                    x.Id,
                    x.CustomerUserId,
                    x.CustomerUser.Name,
                    x.CustomerUser.Email,
                    x.CreatedAtUtc
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<CompanyCustomerDTO>(
                customers,
                totalCount);
        }

        public async Task<CompanyCustomerLinkResult> LinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default)
        {
            CompanyCustomer? link = null;

            await using var transaction = await _context.Database
                .BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                var company = await _context.Companies
                    .AsNoTracking()
                    .Where(x => x.Id == companyId)
                    .Select(x => new
                    {
                        x.IsActive
                    })
                    .SingleOrDefaultAsync(cancellationToken);

                if (company is null)
                {
                    return CompanyCustomerLinkResult.CompanyNotFound;
                }

                if (!company.IsActive)
                {
                    return CompanyCustomerLinkResult.CompanyInactive;
                }

                var customer = await _context.Users
                    .AsNoTracking()
                    .Where(x => x.Id == customerUserId)
                    .Select(x => new
                    {
                        x.IsApproved,
                        x.EmailConfirmed,

                        HasPassword =
                            x.PasswordHash != null &&
                            x.PasswordHash != "",

                        IsCustomer = _context.UserRoles.Any(ur =>
                            ur.UserId == x.Id &&
                            _context.Roles.Any(r =>
                                r.Id == ur.RoleId &&
                                r.Name == AppRoles.Customer))
                    })
                    .SingleOrDefaultAsync(cancellationToken);

                if (customer is null)
                {
                    return CompanyCustomerLinkResult.CustomerNotFound;
                }

                if (!customer.IsApproved ||
                    !customer.EmailConfirmed ||
                    !customer.HasPassword ||
                    !customer.IsCustomer)
                {
                    return CompanyCustomerLinkResult.CustomerNotEligible;
                }

                var alreadyLinked = await _context.CompanyCustomers
                    .AnyAsync(x =>
                        x.CompanyId == companyId &&
                        x.CustomerUserId == customerUserId,
                        cancellationToken);

                if (alreadyLinked)
                {
                    return CompanyCustomerLinkResult.AlreadyLinked;
                }

                link = new CompanyCustomer
                {
                    CompanyId = companyId,
                    CustomerUserId = customerUserId,
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.CompanyCustomers.Add(link);

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return CompanyCustomerLinkResult.Linked;
            }
            catch (Exception ex) when (IsDuplicateCompanyCustomerLink(ex))
            {
                if (link is not null)
                {
                    _context.Entry(link).State =
                        EntityState.Detached;
                }

                return CompanyCustomerLinkResult.AlreadyLinked;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                if (link is not null)
                {
                    _context.Entry(link).State =
                        EntityState.Detached;
                }

                return CompanyCustomerLinkResult.ConcurrencyConflict;
            }
        }

        public async Task<CompanyCustomerUnlinkResult> UnlinkCustomerAsync(
            int companyId,
            string customerUserId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var companyExists = await _context.Companies
                    .AnyAsync(
                        x => x.Id == companyId,
                        cancellationToken);

                if (!companyExists)
                {
                    return CompanyCustomerUnlinkResult.CompanyNotFound;
                }

                var affectedRows = await _context.CompanyCustomers
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.CustomerUserId == customerUserId)
                    .ExecuteDeleteAsync(cancellationToken);

                return affectedRows == 0
                    ? CompanyCustomerUnlinkResult.NotLinked
                    : CompanyCustomerUnlinkResult.Removed;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return CompanyCustomerUnlinkResult.ConcurrencyConflict;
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

                if (current is PostgresException pg)
                {
                    if (pg.SqlState is
                        PostgresErrorCodes.SerializationFailure or
                        PostgresErrorCodes.DeadlockDetected or
                        PostgresErrorCodes.ForeignKeyViolation)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        private static bool IsDuplicateCompanyCustomerLink(
    Exception exception)
        {
            for (Exception? current = exception;
                 current != null;
                 current = current.InnerException)
            {
                if (current is PostgresException pg &&
                    pg.SqlState == PostgresErrorCodes.UniqueViolation &&
                    pg.ConstraintName ==
                        "IX_CompanyCustomers_CompanyId_CustomerUserId")
                {
                    return true;
                }
            }

            return false;
        }
    }
}