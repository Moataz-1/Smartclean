using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using System.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck
{
    public sealed partial class CleaningLocationRepository
        : ICleaningLocationRepository
    {
        public async Task<CompanyPage<CustomerLocationAccessDTO>?>
            GetCustomersAsync(
                int companyId,
                int locationId,
                LocationCustomerParams parameters,
                CancellationToken cancellationToken = default)
        {
            ValidatePagination(
                parameters.PageNumber,
                parameters.PageSize);

            var locationExists = await _context.CleaningLocations
                .AnyAsync(x =>
                    x.CompanyId == companyId &&
                    x.Id == locationId,
                    cancellationToken);

            if (!locationExists)
            {
                return null;
            }

            var query = _context.CustomerLocationAccesses
                .AsNoTracking()
                .Where(x =>
                    x.CompanyId == companyId &&
                    x.LocationId == locationId);

            var totalCount = await query.CountAsync(
                cancellationToken);

            var customers = await query
                .OrderBy(x =>
                    x.CompanyCustomer.CustomerUser.Name)
                .ThenBy(x => x.Id)
                .Skip((parameters.PageNumber - 1)
                    * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new CustomerLocationAccessDTO(
                    x.Id,
                    x.CompanyCustomerId,
                    x.CompanyCustomer.CustomerUserId,
                    x.CompanyCustomer.CustomerUser.Name,
                    x.CompanyCustomer.CustomerUser.Email,
                    x.GrantedAtUtc
                ))
                .ToListAsync(cancellationToken);

            return new CompanyPage<CustomerLocationAccessDTO>(
                customers,
                totalCount);
        }

        public async Task<LocationAccessGrantResult> GrantAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default)
        {
            CustomerLocationAccess? access = null;

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var location = await _context.CleaningLocations
                    .AsNoTracking()
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == locationId)
                    .Select(x => new
                    {
                        x.IsActive,
                        CompanyIsActive = x.Company.IsActive
                    })
                    .SingleOrDefaultAsync(cancellationToken);

                if (location is null)
                {
                    return LocationAccessGrantResult.LocationNotFound;
                }

                if (!location.CompanyIsActive)
                {
                    return LocationAccessGrantResult.CompanyInactive;
                }

                if (!location.IsActive)
                {
                    return LocationAccessGrantResult.LocationInactive;
                }

                var customer = await _context.CompanyCustomers
                    .AsNoTracking()
                    .Where(x =>
                        x.Id == companyCustomerId &&
                        x.CompanyId == companyId)
                    .Select(x => new
                    {
                        x.CustomerUser.IsApproved,

                        x.CustomerUser.EmailConfirmed,

                        HasPassword =
                            x.CustomerUser.PasswordHash != null &&
                            x.CustomerUser.PasswordHash != "",

                        IsCustomer = _context.UserRoles.Any(ur =>
                            ur.UserId == x.CustomerUserId &&
                            _context.Roles.Any(r =>
                                r.Id == ur.RoleId &&
                                r.Name == AppRoles.Customer))
                    })
                    .SingleOrDefaultAsync(cancellationToken);

                if (customer is null)
                {
                    return LocationAccessGrantResult
                        .CompanyCustomerNotFound;
                }

                if (!customer.IsApproved ||
                    !customer.EmailConfirmed ||
                    !customer.HasPassword ||
                    !customer.IsCustomer)
                {
                    return LocationAccessGrantResult.CustomerNotEligible;
                }

                var alreadyGranted =
                    await _context.CustomerLocationAccesses
                        .AnyAsync(x =>
                            x.CompanyId == companyId &&
                            x.LocationId == locationId &&
                            x.CompanyCustomerId == companyCustomerId,
                            cancellationToken);

                if (alreadyGranted)
                {
                    return LocationAccessGrantResult.AlreadyGranted;
                }

                access = new CustomerLocationAccess
                {
                    CompanyId = companyId,
                    LocationId = locationId,
                    CompanyCustomerId = companyCustomerId,
                    GrantedAtUtc = DateTime.UtcNow
                };

                _context.CustomerLocationAccesses.Add(access);

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return LocationAccessGrantResult.Granted;
            }
            catch (Exception ex) when (IsDuplicateLocationAccess(ex))
            {
                if (access is not null)
                {
                    _context.Entry(access).State =
                        EntityState.Detached;
                }

                return LocationAccessGrantResult.AlreadyGranted;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                if (access is not null)
                {
                    _context.Entry(access).State =
                        EntityState.Detached;
                }

                return LocationAccessGrantResult.ConcurrencyConflict;
            }
        }

        public async Task<LocationAccessRevokeResult> RevokeAccessAsync(
            int companyId,
            int locationId,
            int companyCustomerId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var locationExists =
                    await _context.CleaningLocations
                        .AnyAsync(x =>
                            x.CompanyId == companyId &&
                            x.Id == locationId,
                            cancellationToken);

                if (!locationExists)
                {
                    return LocationAccessRevokeResult.LocationNotFound;
                }

                var affectedRows =
                    await _context.CustomerLocationAccesses
                        .Where(x =>
                            x.CompanyId == companyId &&
                            x.LocationId == locationId &&
                            x.CompanyCustomerId == companyCustomerId)
                        .ExecuteDeleteAsync(cancellationToken);

                return affectedRows == 0
                    ? LocationAccessRevokeResult.NotGranted
                    : LocationAccessRevokeResult.Revoked;
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return LocationAccessRevokeResult.ConcurrencyConflict;
            }
        }

        private static bool IsDuplicateLocationAccess(
            Exception exception)
        {
            for (Exception? current = exception;
                 current != null;
                 current = current.InnerException)
            {
                if (current is PostgresException pg &&
                    pg.SqlState == PostgresErrorCodes.UniqueViolation &&
                    pg.ConstraintName ==
                        "IX_CustomerLocationAccess_CompanyCustomerId_LocationId")
                {
                    return true;
                }
            }

            return false;
        }
    }
}