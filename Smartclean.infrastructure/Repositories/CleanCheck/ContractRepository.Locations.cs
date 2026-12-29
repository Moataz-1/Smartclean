using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using System.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck
{
    public sealed partial class ContractRepository
    {
        public async Task<ContractOperationResult> AddLocationAsync(
            int companyId,
            int contractId,
            ContractLocationCreateDTO dto,
            CancellationToken cancellationToken = default)
        {
            if (dto.LocationId <= 0 ||
                !TryValidateLocation(dto, out var revenue, out var start))
            {
                return Result(ContractOperationStatus.InvalidData);
            }

            ContractLocation? link = null;

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var contract = await FindContractAsync(
                    companyId, contractId, cancellationToken);

                if (contract is null)
                    return Result(ContractOperationStatus.ContractNotFound);

                if (!IsEditable(contract))
                    return Result(ContractOperationStatus.ContractNotEditable);

                var companyActive = await _context.Companies
                    .AnyAsync(x =>
                        x.Id == companyId && x.IsActive,
                        cancellationToken);

                if (!companyActive)
                    return Result(ContractOperationStatus.CompanyInactive);

                var locationActive = await _context.CleaningLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == dto.LocationId)
                    .Select(x => (bool?)x.IsActive)
                    .SingleOrDefaultAsync(cancellationToken);

                if (locationActive is null)
                    return Result(ContractOperationStatus.LocationNotFound);

                if (!locationActive.Value)
                    return Result(ContractOperationStatus.LocationInactive);

                if (!DatesFitContract(contract, start, dto.EndDate))
                    return Result(ContractOperationStatus.DatesOutsideContract);

                var alreadyLinked = await _context.ContractLocations
                    .AnyAsync(x =>
                        x.ContractId == contractId &&
                        x.LocationId == dto.LocationId,
                        cancellationToken);

                if (alreadyLinked)
                    return Result(ContractOperationStatus.LocationAlreadyLinked);

                var effectiveEnd =
                    dto.EndDate ?? contract.EndDate ?? DateOnly.MaxValue;

                if (contract.Status == ContractStatus.Active &&
                    await HasLocationOverlapAsync(companyId, contractId, dto.LocationId, start, effectiveEnd, cancellationToken))
                    return Result(ContractOperationStatus.LocationContractOverlap);

                if (await HasClosedMonthsAsync(
                    contractId, start, effectiveEnd, cancellationToken))
                {
                    return Result(
                        ContractOperationStatus.ContractHasFinancialHistory);
                }

                link = new ContractLocation
                {
                    CompanyId = companyId,
                    ContractId = contractId,
                    LocationId = dto.LocationId,
                    AgreedMonthlyRevenue = revenue,
                    StartDate = start,
                    EndDate = dto.EndDate
                };

                _context.ContractLocations.Add(link);

                await _context.SaveChangesAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return Result(
                    ContractOperationStatus.Success,
                    link.Id);
            }
            catch (Exception ex) when (
                GetPostgresException(ex) is
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_ContractLocations_ContractId_LocationId"
                })
            {
                return Result(
                    ContractOperationStatus.LocationAlreadyLinked);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
            finally
            {
                if (link is not null)
                {
                    _context.Entry(link).State =
                        EntityState.Detached;
                }
            }
        }

        public async Task<ContractOperationResult> UpdateLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            ContractLocationWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            if (!TryValidateLocation(dto, out var revenue, out var start))
                return Result(ContractOperationStatus.InvalidData);

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var contract = await FindContractAsync(
                    companyId, contractId, cancellationToken);

                if (contract is null)
                    return Result(ContractOperationStatus.ContractNotFound);

                if (!IsEditable(contract))
                    return Result(ContractOperationStatus.ContractNotEditable);

                var link = await _context.ContractLocations
                    .AsNoTracking()
                    .SingleOrDefaultAsync(x =>
                        x.CompanyId == companyId &&
                        x.ContractId == contractId &&
                        x.Id == contractLocationId,
                        cancellationToken);

                if (link is null)
                {
                    return Result(
                        ContractOperationStatus.ContractLocationNotFound);
                }

                if (!DatesFitContract(contract, start, dto.EndDate))
                    return Result(ContractOperationStatus.DatesOutsideContract);

                var finances = _context.ContractLocationMonths
                    .Where(x =>
                        x.ContractId == contractId &&
                        x.ContractLocationId == contractLocationId);

                if (start != link.StartDate)
                {
                    if (await finances.AnyAsync(cancellationToken))
                    {
                        return Result(
                            ContractOperationStatus.ContractLocationHasFinancialHistory);
                    }

                    var from = start < link.StartDate
                        ? start
                        : link.StartDate;

                    var to = start > link.StartDate
                        ? start.AddDays(-1)
                        : link.StartDate.AddDays(-1);

                    if (await HasClosedMonthsAsync(
                        contractId, from, to, cancellationToken))
                    {
                        return Result(
                            ContractOperationStatus.ContractHasFinancialHistory);
                    }
                }

                var oldEnd =
                    link.EndDate ?? contract.EndDate ?? DateOnly.MaxValue;

                var newEnd =
                    dto.EndDate ?? contract.EndDate ?? DateOnly.MaxValue;

                if (contract.Status == ContractStatus.Active &&
                    await HasLocationOverlapAsync(companyId, contractId, link.LocationId, start, newEnd, cancellationToken))
                    return Result(ContractOperationStatus.LocationContractOverlap);

                if (oldEnd != newEnd)
                {
                    var earlierEnd = oldEnd < newEnd
                        ? oldEnd
                        : newEnd;

                    var laterEnd = oldEnd > newEnd
                        ? oldEnd
                        : newEnd;

                    var firstAffectedDay = earlierEnd.AddDays(1);

                    if (await HasClosedMonthsAsync(
                        contractId,
                        firstAffectedDay,
                        laterEnd,
                        cancellationToken))
                    {
                        return Result(
                            ContractOperationStatus.ContractHasFinancialHistory);
                    }

                    if (newEnd < oldEnd)
                    {
                        var firstAffectedMonth =
                            FirstOfMonth(firstAffectedDay);

                        var affectedFinances = await finances
                            .AnyAsync(x =>
                                x.ContractMonth.Month >= firstAffectedMonth,
                                cancellationToken);

                        if (affectedFinances)
                        {
                            return Result(
                                ContractOperationStatus.ContractLocationHasFinancialHistory);
                        }
                    }
                }

                var affected = await _context.ContractLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.ContractId == contractId &&
                        x.Id == contractLocationId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.AgreedMonthlyRevenue, revenue)
                        .SetProperty(x => x.StartDate, start)
                        .SetProperty(x => x.EndDate, dto.EndDate),
                        cancellationToken);

                if (affected != 1)
                    return Result(ContractOperationStatus.ConcurrencyConflict);

                await transaction.CommitAsync(cancellationToken);

                return Result(
                    ContractOperationStatus.Success,
                    contractLocationId);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
        }

        public async Task<ContractOperationResult> RemoveLocationAsync(
            int companyId,
            int contractId,
            int contractLocationId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var contract = await FindContractAsync(
                    companyId, contractId, cancellationToken);

                if (contract is null)
                    return Result(ContractOperationStatus.ContractNotFound);

                if (contract.Status != ContractStatus.Draft)
                    return Result(ContractOperationStatus.ContractNotEditable);

                var query = _context.ContractLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.ContractId == contractId &&
                        x.Id == contractLocationId);

                if (!await query.AnyAsync(cancellationToken))
                {
                    return Result(
                        ContractOperationStatus.ContractLocationNotFound);
                }

                var hasHistory = await _context.ContractLocationMonths
                    .AnyAsync(x =>
                        x.ContractId == contractId &&
                        x.ContractLocationId == contractLocationId,
                        cancellationToken);

                if (hasHistory)
                {
                    return Result(
                        ContractOperationStatus.ContractLocationHasFinancialHistory);
                }

                var affected = await query
                    .ExecuteDeleteAsync(cancellationToken);

                if (affected != 1)
                    return Result(ContractOperationStatus.ConcurrencyConflict);

                await transaction.CommitAsync(cancellationToken);

                return Result(ContractOperationStatus.Success);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
        }

        // A single location may have several draft offers but never multiple
        // effective contracts on the same day. Serializable transactions protect the check/write pair.
        private IQueryable<ContractLocation> OtherEffectiveLinks(int companyId, int contractId) =>
            _context.ContractLocations.Where(x => x.CompanyId == companyId && x.ContractId != contractId &&
                (x.Contract.Status == ContractStatus.Active || x.Contract.ActualEndDate != null) &&
                (x.Contract.ActualEndDate == null || x.Contract.ActualEndDate >= x.StartDate));

        private Task<bool> HasLocationOverlapAsync(int companyId, int contractId, int locationId,
            DateOnly start, DateOnly end, CancellationToken ct) =>
            OtherEffectiveLinks(companyId, contractId).AnyAsync(x => x.LocationId == locationId &&
                x.StartDate <= end && (x.EndDate == null || x.EndDate >= start) &&
                (x.Contract.EndDate == null || x.Contract.EndDate >= start) &&
                (x.Contract.ActualEndDate == null || x.Contract.ActualEndDate >= start), ct);

        private Task<bool> HasContractOverlapAsync(int companyId, int contractId, DateOnly? end, CancellationToken ct) =>
            (from own in _context.ContractLocations
             where own.CompanyId == companyId && own.ContractId == contractId
             join other in OtherEffectiveLinks(companyId, contractId) on own.LocationId equals other.LocationId
             where (end == null || other.StartDate <= end) &&
                 (own.EndDate == null || other.StartDate <= own.EndDate) &&
                 (other.EndDate == null || other.EndDate >= own.StartDate) &&
                 (other.Contract.EndDate == null || other.Contract.EndDate >= own.StartDate) &&
                 (other.Contract.ActualEndDate == null || other.Contract.ActualEndDate >= own.StartDate)
             select other.Id).AnyAsync(ct);

        private Task<Contract?> FindContractAsync(
            int companyId,
            int contractId,
            CancellationToken cancellationToken)
        {
            return _context.Contracts
                .AsNoTracking()
                .SingleOrDefaultAsync(x =>
                    x.CompanyId == companyId &&
                    x.Id == contractId,
                    cancellationToken);
        }

        private static bool IsEditable(Contract contract)
        {
            return contract.Status is
                ContractStatus.Draft or ContractStatus.Active;
        }

        private static bool TryValidateLocation(
            ContractLocationWriteDTO dto,
            out decimal revenue,
            out DateOnly start)
        {
            revenue = dto.AgreedMonthlyRevenue.GetValueOrDefault();
            start = dto.StartDate.GetValueOrDefault();

            return dto.AgreedMonthlyRevenue.HasValue &&
                revenue >= 0 &&
                revenue <= 999999999999.99m &&
                decimal.Round(revenue, 2) == revenue &&
                dto.StartDate.HasValue &&
                start != default &&
                (!dto.EndDate.HasValue ||
                 dto.EndDate.Value >= start);
        }

        private static bool DatesFitContract(
            Contract contract,
            DateOnly start,
            DateOnly? end)
        {
            return start >= contract.StartDate &&
                (!contract.EndDate.HasValue ||
                    (start <= contract.EndDate.Value &&
                     (!end.HasValue ||
                      end.Value <= contract.EndDate.Value)));
        }

        private static DateOnly FirstOfMonth(DateOnly date)
        {
            return new DateOnly(date.Year, date.Month, 1);
        }

        private Task<bool> HasClosedMonthsAsync(
            int contractId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken)
        {
            var firstMonth = FirstOfMonth(from);
            var lastMonth = FirstOfMonth(to);

            return _context.ContractMonths
                .AnyAsync(x =>
                    x.ContractId == contractId &&
                    x.Status == ContractMonthStatus.Closed &&
                    x.Month >= firstMonth &&
                    x.Month <= lastMonth,
                    cancellationToken);
        }
    }
}