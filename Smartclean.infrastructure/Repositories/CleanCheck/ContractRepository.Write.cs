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
        public async Task<ContractOperationResult> CreateAsync(
            int companyId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            if (!TryValidateContract(dto, out var number, out var start))
            {
                return Result(ContractOperationStatus.InvalidData);
            }

            Contract? contract = null;

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var companyActive = await _context.Companies
                    .Where(x => x.Id == companyId)
                    .Select(x => (bool?)x.IsActive)
                    .SingleOrDefaultAsync(cancellationToken);

                if (companyActive is null)
                    return Result(ContractOperationStatus.CompanyNotFound);

                if (!companyActive.Value)
                    return Result(ContractOperationStatus.CompanyInactive);

                contract = new Contract
                {
                    CompanyId = companyId,
                    ContractNumber = number,
                    StartDate = start,
                    EndDate = dto.EndDate,
                    Currency = "EUR",
                    Status = ContractStatus.Draft,
                    CreatedAtUtc = DateTime.UtcNow
                };

                _context.Contracts.Add(contract);

                await _context.SaveChangesAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return Result(
                    ContractOperationStatus.Success,
                    contract.Id);
            }
            catch (Exception ex) when (IsContractNumberConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ContractNumberAlreadyExists);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
            finally
            {
                if (contract is not null)
                {
                    _context.Entry(contract).State =
                        EntityState.Detached;
                }
            }
        }

        public async Task<ContractOperationResult> UpdateAsync(
            int companyId,
            int contractId,
            ContractWriteDTO dto,
            CancellationToken cancellationToken = default)
        {
            if (!TryValidateContract(dto, out var number, out var start))
            {
                return Result(ContractOperationStatus.InvalidData);
            }

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var contract = await _context.Contracts
                    .AsNoTracking()
                    .SingleOrDefaultAsync(x =>
                        x.CompanyId == companyId &&
                        x.Id == contractId,
                        cancellationToken);

                if (contract is null)
                    return Result(ContractOperationStatus.ContractNotFound);

                if (contract.Status is ContractStatus.Expired
                    or ContractStatus.Terminated)
                {
                    return Result(
                        ContractOperationStatus.ContractNotEditable);
                }

                if (start != contract.StartDate ||
                    number != contract.ContractNumber)
                {
                    var hasHistory = await _context.ContractMonths
                        .AnyAsync(x => x.ContractId == contractId,
                            cancellationToken);

                    if (hasHistory)
                    {
                        return Result(
                            ContractOperationStatus.ContractHasFinancialHistory);
                    }
                }

                if (dto.EndDate is DateOnly newEnd &&
                    (contract.EndDate is null ||
                     newEnd < contract.EndDate.Value))
                {
                    var monthStart = new DateOnly(
                        newEnd.Year, newEnd.Month, 1);

                    var hasAffectedMonths = await _context.ContractMonths
                        .AnyAsync(x =>
                            x.ContractId == contractId &&
                            x.Month >= monthStart,
                            cancellationToken);

                    if (hasAffectedMonths)
                    {
                        return Result(
                            ContractOperationStatus.ContractHasFinancialHistory);
                    }
                }

                var locations = _context.ContractLocations
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.ContractId == contractId);

                var startsBeforeContract = await locations
                    .AnyAsync(x => x.StartDate < start,
                        cancellationToken);

                if (startsBeforeContract)
                {
                    return Result(
                        ContractOperationStatus.DatesOutsideContract);
                }

                if (dto.EndDate is DateOnly end)
                {
                    var endsAfterContract = await locations
                        .AnyAsync(x =>
                            x.StartDate > end ||
                            x.EndDate > end,
                            cancellationToken);

                    if (endsAfterContract)
                    {
                        return Result(
                            ContractOperationStatus.DatesOutsideContract);
                    }
                }

                var affected = await _context.Contracts
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == contractId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.ContractNumber, number)
                        .SetProperty(x => x.StartDate, start)
                        .SetProperty(x => x.EndDate, dto.EndDate),
                        cancellationToken);

                if (affected != 1)
                {
                    return Result(
                        ContractOperationStatus.ConcurrencyConflict);
                }

                await transaction.CommitAsync(cancellationToken);

                return Result(
                    ContractOperationStatus.Success,
                    contractId);
            }
            catch (Exception ex) when (IsContractNumberConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ContractNumberAlreadyExists);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
        }

        public async Task<ContractOperationResult> SetStatusAsync(
            int companyId,
            int contractId,
            ContractStatus status,
            CancellationToken cancellationToken = default)
        {
            if (!Enum.IsDefined(status))
                return Result(ContractOperationStatus.InvalidData);

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var contract = await _context.Contracts
                    .AsNoTracking()
                    .SingleOrDefaultAsync(x =>
                        x.CompanyId == companyId &&
                        x.Id == contractId,
                        cancellationToken);

                if (contract is null)
                    return Result(ContractOperationStatus.ContractNotFound);

                if (contract.Status == status)
                {
                    return Result(
                        ContractOperationStatus.Success,
                        contractId);
                }

                var validTransition = (contract.Status, status) switch
                {
                    (ContractStatus.Draft, ContractStatus.Active) => true,
                    (ContractStatus.Draft, ContractStatus.Terminated) => true,
                    (ContractStatus.Active, ContractStatus.Expired) => true,
                    (ContractStatus.Active, ContractStatus.Terminated) => true,
                    _ => false
                };

                if (!validTransition)
                {
                    return Result(
                        ContractOperationStatus.InvalidStatusTransition);
                }

                if (status == ContractStatus.Active)
                {
                    var companyActive = await _context.Companies
                        .AnyAsync(x =>
                            x.Id == companyId && x.IsActive,
                            cancellationToken);

                    if (!companyActive)
                    {
                        return Result(
                            ContractOperationStatus.CompanyInactive);
                    }

                    var locations = _context.ContractLocations
                        .Where(x =>
                            x.CompanyId == companyId &&
                            x.ContractId == contractId);

                    if (!await locations.AnyAsync(cancellationToken))
                    {
                        return Result(
                            ContractOperationStatus.ContractHasNoLocations);
                    }

                    if (await locations.AnyAsync(
                        x => !x.Location.IsActive,
                        cancellationToken))
                    {
                        return Result(
                            ContractOperationStatus.LocationInactive);
                    }
                }

                var affected = await _context.Contracts
                    .Where(x =>
                        x.CompanyId == companyId &&
                        x.Id == contractId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.Status, status),
                        cancellationToken);

                if (affected != 1)
                {
                    return Result(
                        ContractOperationStatus.ConcurrencyConflict);
                }

                await transaction.CommitAsync(cancellationToken);

                return Result(
                    ContractOperationStatus.Success,
                    contractId);
            }
            catch (Exception ex) when (IsWriteConflict(ex))
            {
                return Result(
                    ContractOperationStatus.ConcurrencyConflict);
            }
        }

        private static bool TryValidateContract(
            ContractWriteDTO dto,
            out string number,
            out DateOnly start)
        {
            number = dto.ContractNumber?.Trim()
                .ToUpperInvariant() ?? string.Empty;

            start = dto.StartDate.GetValueOrDefault();

            return number.Length is >= 1 and <= 50 &&
                dto.StartDate.HasValue &&
                start != default &&
                (!dto.EndDate.HasValue ||
                 dto.EndDate.Value >= start);
        }

        private static ContractOperationResult Result(
            ContractOperationStatus status,
            int? id = null)
        {
            return new ContractOperationResult(status, id);
        }

        private static PostgresException? GetPostgresException(
            Exception exception)
        {
            // EF Core's execution strategy may wrap DbUpdateException in
            // InvalidOperationException. Inspect the complete inner chain.
            for (Exception? current = exception; current is not null;
                 current = current.InnerException)
            {
                if (current is PostgresException postgresException)
                {
                    return postgresException;
                }
            }

            return null;
        }

        private static bool IsContractNumberConflict(
            Exception exception)
        {
            return GetPostgresException(exception) is
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_Contracts_ContractNumber"
            };
        }

        private static bool IsWriteConflict(Exception exception)
        {
            if (exception is DbUpdateConcurrencyException)
                return true;

            return GetPostgresException(exception)?.SqlState is
                PostgresErrorCodes.SerializationFailure or
                PostgresErrorCodes.DeadlockDetected or
                PostgresErrorCodes.ForeignKeyViolation;
        }
    }
}