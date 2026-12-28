using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.infrastructure.Data;
using System.Data;
using System.Linq.Expressions;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class EmployeeAssignmentRepository(AppDbContext context) : IEmployeeAssignmentRepository
{
    private static readonly Expression<Func<EmployeeLocationAssignment, EmployeeAssignmentDTO>> Project =
        x => new EmployeeAssignmentDTO(x.Id, x.CompanyId, x.Location.Company.Name, x.LocationId,
            x.Location.Name, x.EmployeeUserId, x.EmployeeUser.Name, x.AssignmentType,
            x.StartDate, x.EndDate, x.CreatedAtUtc);

    private IQueryable<EmployeeLocationAssignment> LocationAssignments(int companyId, int locationId)
        => context.EmployeeLocationAssignments.Where(x => x.CompanyId == companyId && x.LocationId == locationId);

    public async Task<CompanyPage<EmployeeLookupDTO>> GetEligibleEmployeesAsync(EmployeeLookupParams parameters,
        CancellationToken cancellationToken = default)
    {
        if (parameters.PageNumber is < 1 or > 10000 || parameters.PageSize is < 1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(parameters));
        var query = context.Users.AsNoTracking().Where(x => x.IsApproved && x.EmailConfirmed &&
            x.PasswordHash != null && x.PasswordHash != "" && context.UserRoles.Any(ur => ur.UserId == x.Id &&
                context.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Employee)));
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var escaped = parameters.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = $"%{escaped}%";
            query = query.Where(x => (x.Name != null && EF.Functions.ILike(x.Name, pattern, "\\")) ||
                (x.Email != null && EF.Functions.ILike(x.Email, pattern, "\\")));
        }
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((parameters.PageNumber - 1) * parameters.PageSize).Take(parameters.PageSize)
            .Select(x => new EmployeeLookupDTO(x.Id, x.Name, x.Email)).ToListAsync(cancellationToken);
        return new CompanyPage<EmployeeLookupDTO>(items, total);
    }

    public async Task<CompanyPage<EmployeeAssignmentDTO>?> GetForLocationAsync(int companyId, int locationId,
        EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default)
    {
        if (!await context.CleaningLocations.AnyAsync(x => x.CompanyId == companyId &&
            x.Id == locationId, cancellationToken))
            return null;
        return await PageAsync(LocationAssignments(companyId, locationId), parameters, cancellationToken);
    }

    public async Task<CompanyPage<EmployeeAssignmentDTO>?> GetForEmployeeAsync(string employeeUserId,
        EmployeeAssignmentParams parameters, CancellationToken cancellationToken = default)
    {
        if (!await context.Users.AnyAsync(x => x.Id == employeeUserId, cancellationToken))
            return null;
        return await PageAsync(context.EmployeeLocationAssignments.Where(x =>
            x.EmployeeUserId == employeeUserId), parameters, cancellationToken);
    }

    private static async Task<CompanyPage<EmployeeAssignmentDTO>> PageAsync(
        IQueryable<EmployeeLocationAssignment> query, EmployeeAssignmentParams parameters,
        CancellationToken cancellationToken)
    {
        if (parameters.PageNumber is < 1 or > 10000 || parameters.PageSize is < 1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(parameters));
        query = query.AsNoTracking();
        if (parameters.OnDate is DateOnly date)
            query = query.Where(x => x.StartDate <= date && (x.EndDate == null || x.EndDate >= date));
        if (parameters.AssignmentType.HasValue)
            query = query.Where(x => x.AssignmentType == parameters.AssignmentType.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.StartDate).ThenByDescending(x => x.Id)
            .Skip((parameters.PageNumber - 1) * parameters.PageSize).Take(parameters.PageSize)
            .Select(Project).ToListAsync(cancellationToken);
        return new CompanyPage<EmployeeAssignmentDTO>(items, total);
    }

    public Task<EmployeeAssignmentDTO?> GetByIdAsync(int companyId, int locationId, int assignmentId,
        CancellationToken cancellationToken = default)
        => LocationAssignments(companyId, locationId).AsNoTracking()
            .Where(x => x.Id == assignmentId).Select(Project).SingleOrDefaultAsync(cancellationToken);

    public async Task<EmployeeAssignmentResult> CreateAsync(int companyId, int locationId,
        EmployeeAssignmentCreateDTO dto, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.EmployeeUserId) || dto.EmployeeUserId.Length > 450 ||
            dto.StartDate is not DateOnly start || !dto.AssignmentType.HasValue ||
            !Enum.IsDefined(dto.AssignmentType.Value) || (dto.EndDate.HasValue && dto.EndDate < start))
            return new(EmployeeAssignmentStatus.InvalidData);

        var lastDate = dto.EndDate ?? DateOnly.MaxValue;
        EmployeeLocationAssignment? assignment = null;
        try
        {
            await using var tx = await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var location = await context.CleaningLocations.AsNoTracking()
                .Where(x => x.CompanyId == companyId && x.Id == locationId)
                .Select(x => new { x.IsActive, CompanyActive = x.Company.IsActive })
                .SingleOrDefaultAsync(cancellationToken);
            if (location is null) return new(EmployeeAssignmentStatus.LocationNotFound);
            if (!location.CompanyActive) return new(EmployeeAssignmentStatus.CompanyInactive);
            if (!location.IsActive) return new(EmployeeAssignmentStatus.LocationInactive);

            var employee = await context.Users.AsNoTracking().Where(x => x.Id == dto.EmployeeUserId)
                .Select(x => new
                {
                    x.IsApproved, x.EmailConfirmed,
                    HasPassword = x.PasswordHash != null && x.PasswordHash != "",
                    IsEmployee = context.UserRoles.Any(ur => ur.UserId == x.Id &&
                        context.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Employee))
                }).SingleOrDefaultAsync(cancellationToken);
            if (employee is null) return new(EmployeeAssignmentStatus.EmployeeNotFound);
            if (!employee.IsApproved || !employee.EmailConfirmed || !employee.HasPassword || !employee.IsEmployee)
                return new(EmployeeAssignmentStatus.EmployeeNotEligible);

            // Inclusive dates, so the next assignment for this employee and location
            // may start on the day AFTER the previous end. Serializable isolation
            // protects the overlap predicate even when concurrent ranges have different starts.
            if (await LocationAssignments(companyId, locationId)
                .AnyAsync(x => x.EmployeeUserId == dto.EmployeeUserId &&
                    (x.EndDate == null || x.EndDate >= start) &&
                    x.StartDate <= lastDate, cancellationToken))
                return new(EmployeeAssignmentStatus.Overlap);

            assignment = new EmployeeLocationAssignment
            {
                CompanyId = companyId, LocationId = locationId, EmployeeUserId = dto.EmployeeUserId,
                AssignmentType = dto.AssignmentType.Value, StartDate = start, EndDate = dto.EndDate
            };
            context.EmployeeLocationAssignments.Add(assignment);
            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return new(EmployeeAssignmentStatus.Success, assignment.Id);
        }
        catch (Exception ex) when (IsWriteConflict(ex))
        {
            if (assignment is not null) context.Entry(assignment).State = EntityState.Detached;
            return new(EmployeeAssignmentStatus.ConcurrencyConflict);
        }
    }

    public async Task<EmployeeAssignmentResult> EndAsync(int companyId, int locationId, int assignmentId,
        DateOnly? endDate, CancellationToken cancellationToken = default)
    {
        if (endDate is not DateOnly end) return new(EmployeeAssignmentStatus.InvalidData);
        try
        {
            await using var tx = await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var query = LocationAssignments(companyId, locationId).Where(x => x.Id == assignmentId);
            var assignment = await query.AsNoTracking().Select(x => new { x.StartDate, x.EndDate })
                .SingleOrDefaultAsync(cancellationToken);
            if (assignment is null) return new(EmployeeAssignmentStatus.AssignmentNotFound);
            if (end < assignment.StartDate) return new(EmployeeAssignmentStatus.InvalidData);
            // Ending can shorten a fixed term but not silently reopen/extend a closed assignment.
            if (assignment.EndDate.HasValue && end > assignment.EndDate.Value)
                return new(EmployeeAssignmentStatus.AlreadyEnded);
            if (assignment.EndDate == end) return new(EmployeeAssignmentStatus.Success, assignmentId);
            if (await query.ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, (DateOnly?)end),
                cancellationToken) != 1)
                return new(EmployeeAssignmentStatus.ConcurrencyConflict);
            await tx.CommitAsync(cancellationToken);
            return new(EmployeeAssignmentStatus.Success, assignmentId);
        }
        catch (Exception ex) when (IsWriteConflict(ex))
        {
            return new(EmployeeAssignmentStatus.ConcurrencyConflict);
        }
    }

    private static bool IsWriteConflict(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is DbUpdateConcurrencyException) return true;
            if (current is PostgresException pg &&
                (pg.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.ForeignKeyViolation ||
                 (pg.SqlState == PostgresErrorCodes.UniqueViolation &&
                    pg.ConstraintName == "IX_EmployeeAssignments_Location_Employee_Start")))
                return true;
        }
        return false;
    }
}
