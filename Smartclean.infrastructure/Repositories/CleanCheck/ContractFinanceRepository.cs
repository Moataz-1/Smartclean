using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class ContractFinanceRepository(AppDbContext db, TimeProvider clock) : IContractFinanceWorkflow
{
    private DateOnly CurrentMonth
    {
        get
        {
            var today = EvaluationCalendar.Today(clock);
            return new DateOnly(today.Year, today.Month, 1);
        }
    }

    private static WorkflowResult Fail(int status, string message) => new(status, Message: message);
    private static WorkflowResult Forbidden() => Fail(403, "Zugriff verweigert");
    private static WorkflowResult Missing() => Fail(404, "Vertrag, Finanzmonat oder Vertragsstandort nicht gefunden");
    private static WorkflowResult Conflict(string message = "Gleichzeitige Änderung erkannt") => Fail(409, message);
    private static bool ValidPage(int page, int size) => page is >= 1 and <= 10000 && size is >= 1 and <= 50;
    private static object Page<T>(int page, int size, int total, List<T> rows) =>
        new { pageNumber = page, pageSize = size, totalCount = total, data = rows };

    private Task<bool> IsAdministrator(CleanCheckActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.Role is not (AppRoles.Admin or AppRoles.SuperAdmin))
            return Task.FromResult(false);
        var now = clock.GetUtcNow();
        return db.Users.AnyAsync(u => u.Id == actor.UserId && u.IsApproved && u.EmailConfirmed &&
            u.PasswordHash != null && u.PasswordHash != "" &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now) &&
            db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == actor.Role)), ct);
    }

    private IQueryable<Contract> Contracts(int companyId, int contractId) =>
        db.Contracts.AsNoTracking().Where(c => c.CompanyId == companyId && c.Id == contractId);
    private IQueryable<ContractMonth> Months(int companyId, int contractId) =>
        db.ContractMonths.AsNoTracking().Where(m => m.ContractId == contractId && m.Contract.CompanyId == companyId);

    // All endpoints use the same inclusive coverage rule, including the actual contract end.
    private IQueryable<ContractLocation> Covered(int contractId, DateOnly month) =>
        db.ContractLocations.AsNoTracking().Where(l => l.ContractId == contractId &&
            (l.Contract.Status == ContractStatus.Active || l.Contract.ActualEndDate != null) &&
            l.StartDate < month.AddMonths(1) && (l.EndDate == null || l.EndDate >= month) &&
            l.Contract.StartDate < month.AddMonths(1) && (l.Contract.EndDate == null || l.Contract.EndDate >= month) &&
            (l.Contract.ActualEndDate == null || (l.Contract.ActualEndDate >= month &&
                l.Contract.ActualEndDate >= l.StartDate && l.Contract.ActualEndDate >= l.Contract.StartDate)));

    // SQL aggregation stays bounded by the requested page, without loading every location
    // or executing a separate query per month. Closed rows are authoritative snapshots.
    private static IQueryable<ContractMonthDTO> Summaries(IQueryable<ContractMonth> months) =>
        months.Select(m => new ContractMonthDTO(
            m.Id, m.ContractId, m.Month, m.Status, m.ClosedAtUtc, m.ClosedByUserId,
            m.Status == ContractMonthStatus.Closed ? m.LocationMonths.Count() :
                m.Contract.ContractLocations.Count(l =>
                    (m.Contract.Status == ContractStatus.Active || m.Contract.ActualEndDate != null) &&
                    l.StartDate < m.Month.AddMonths(1) && (l.EndDate == null || l.EndDate >= m.Month) &&
                    m.Contract.StartDate < m.Month.AddMonths(1) && (m.Contract.EndDate == null || m.Contract.EndDate >= m.Month) &&
                    (m.Contract.ActualEndDate == null || (m.Contract.ActualEndDate >= m.Month &&
                        m.Contract.ActualEndDate >= l.StartDate && m.Contract.ActualEndDate >= m.Contract.StartDate))),
            m.LocationMonths.Sum(f => f.RevenueNet),
            m.LocationMonths.Sum(f => f.EmployeeCosts + f.EmployerCosts + f.MaterialCosts + f.TransportCosts + f.OtherAllocatedCosts),
            m.LocationMonths.Count(),
            m.LocationMonths.Sum(f => f.RevenueNet > f.EmployeeCosts + f.EmployerCosts + f.MaterialCosts + f.TransportCosts + f.OtherAllocatedCosts
                ? Math.Floor((f.RevenueNet - f.EmployeeCosts - f.EmployerCosts - f.MaterialCosts - f.TransportCosts - f.OtherAllocatedCosts) * 20m) / 100m
                : 0m)));

    private IQueryable<ContractLocation> MonthLinks(ContractMonth month) =>
        month.Status == ContractMonthStatus.Closed
            ? db.ContractLocations.AsNoTracking().Where(l => l.ContractId == month.ContractId &&
                l.MonthlyFinances.Any(f => f.ContractMonthId == month.Id))
            : Covered(month.ContractId, month.Month);

    private IQueryable<ContractMonthLocationDTO> Locations(ContractMonth month, IQueryable<ContractLocation> links) =>
        from l in links
        join f in db.ContractLocationMonths.AsNoTracking().Where(f => f.ContractMonthId == month.Id)
            on l.Id equals f.ContractLocationId into finances
        from f in finances.DefaultIfEmpty()
        select new ContractMonthLocationDTO(l.Id, l.LocationId, l.Location.Name,
            month.Status == ContractMonthStatus.Closed ? (decimal?)null : l.AgreedMonthlyRevenue,
            f == null ? null : new ContractLocationMonthDTO(f.Id, f.ContractId, f.ContractMonthId, f.ContractLocationId,
                l.LocationId, l.Location.Name, f.RevenueNet, f.EmployeeCosts, f.EmployerCosts, f.MaterialCosts,
                f.TransportCosts, f.OtherAllocatedCosts));

    private async Task<WorkflowResult> Write(Func<Task<WorkflowResult>> action, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var result = await action();
            if (result.StatusCode is >= 200 and < 300)
                await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception ex) when (IsWriteConflict(ex))
        {
            db.ChangeTracker.Clear();
            return Conflict();
        }
    }

    private static bool IsWriteConflict(Exception exception)
    {
        for (Exception? e = exception; e != null; e = e.InnerException)
            if (e is DbUpdateConcurrencyException ||
                e is PostgresException pg && pg.SqlState is PostgresErrorCodes.SerializationFailure or
                    PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
                return true;
        return false;
    }

    public async Task<WorkflowResult> ListAsync(CleanCheckActor actor, int companyId, int contractId, ContractMonthParams p, CancellationToken ct)
    {
        if (!await IsAdministrator(actor, ct)) return Forbidden();
        if (!ValidPage(p.PageNumber, p.PageSize) || (p.Status.HasValue && !Enum.IsDefined(p.Status.Value)))
            return Fail(400, "Ungültige Seitennummer, Seitengröße oder Status");
        if (!await Contracts(companyId, contractId).AnyAsync(ct)) return Missing();
        var query = Months(companyId, contractId);
        if (p.Status.HasValue) query = query.Where(m => m.Status == p.Status.Value);
        var total = await query.CountAsync(ct);
        var rows = await Summaries(query.OrderByDescending(m => m.Month).ThenBy(m => m.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)).ToListAsync(ct);
        return new(200, Page(p.PageNumber, p.PageSize, total, rows));
    }

    public Task<WorkflowResult> CreateAsync(CleanCheckActor actor, int companyId, int contractId, ContractMonthCreateDTO dto, CancellationToken ct) =>
        Write(async () =>
        {
            if (!await IsAdministrator(actor, ct)) return Forbidden();
            if (dto.Month is not DateOnly month || month == default || month.Day != 1 || month > CurrentMonth)
                return Fail(400, "Der Finanzmonat muss mit dem Monatsersten beginnen und darf nicht in der Zukunft liegen");
            if (!await Contracts(companyId, contractId).AnyAsync(ct)) return Missing();
            if (!await Covered(contractId, month).AnyAsync(ct)) return Conflict("Kein wirksamer Vertragsstandort im Finanzmonat");
            if (await Months(companyId, contractId).AnyAsync(m => m.Month == month, ct))
                return Conflict("Finanzmonat bereits vorhanden");
            var entity = new ContractMonth { ContractId = contractId, Month = month, Status = ContractMonthStatus.Open };
            db.ContractMonths.Add(entity);
            await db.SaveChangesAsync(ct);
            return new(201, await Summaries(Months(companyId, contractId).Where(m => m.Id == entity.Id)).SingleAsync(ct));
        }, ct);

    public async Task<WorkflowResult> DetailAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, CancellationToken ct)
    {
        if (!await IsAdministrator(actor, ct)) return Forbidden();
        var result = await Summaries(Months(companyId, contractId).Where(m => m.Id == monthId)).SingleOrDefaultAsync(ct);
        return result == null ? Missing() : new(200, result);
    }

    public async Task<WorkflowResult> ListLocationsAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, EvaluationPageParams p, CancellationToken ct)
    {
        if (!await IsAdministrator(actor, ct)) return Forbidden();
        if (!ValidPage(p.PageNumber, p.PageSize)) return Fail(400, "Ungültige Seitennummer oder Seitengröße");
        var month = await Months(companyId, contractId).SingleOrDefaultAsync(m => m.Id == monthId, ct);
        if (month == null) return Missing();
        var links = MonthLinks(month);
        var total = await links.CountAsync(ct);
        var rows = await Locations(month, links.OrderBy(l => l.LocationId).ThenBy(l => l.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize))
            .OrderBy(l => l.LocationId).ThenBy(l => l.ContractLocationId).ToListAsync(ct);
        return new(200, Page(p.PageNumber, p.PageSize, total, rows));
    }

    public async Task<WorkflowResult> GetLocationAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, int linkId, CancellationToken ct)
    {
        if (!await IsAdministrator(actor, ct)) return Forbidden();
        var month = await Months(companyId, contractId).SingleOrDefaultAsync(m => m.Id == monthId, ct);
        if (month == null) return Missing();
        var row = await Locations(month, MonthLinks(month).Where(l => l.Id == linkId)).SingleOrDefaultAsync(ct);
        return row == null ? Missing() : new(200, row);
    }

    public Task<WorkflowResult> SaveLocationAsync(CleanCheckActor actor, int companyId, int contractId, int monthId,
        int linkId, ContractLocationMonthWriteDTO dto, CancellationToken ct) =>
        Write(async () =>
        {
            if (!await IsAdministrator(actor, ct)) return Forbidden();
            if (!Validator.TryValidateObject(dto, new ValidationContext(dto), null, true))
                return Fail(400, "Alle sechs Beträge sind erforderlich, nichtnegativ und auf zwei Nachkommastellen begrenzt");
            var month = await Months(companyId, contractId).SingleOrDefaultAsync(m => m.Id == monthId, ct);
            if (month == null) return Missing();
            if (!await db.ContractLocations.AnyAsync(l => l.Id == linkId && l.ContractId == contractId && l.CompanyId == companyId, ct))
                return Missing();
            if (month.Status == ContractMonthStatus.Closed) return Conflict("Abgeschlossener Finanzmonat ist unveränderlich");
            if (!await Covered(contractId, month.Month).AnyAsync(l => l.Id == linkId, ct))
                return Conflict("Vertragsstandort liegt außerhalb des Finanzmonats");
            var row = await db.ContractLocationMonths.AsTracking().SingleOrDefaultAsync(f =>
                f.ContractMonthId == monthId && f.ContractLocationId == linkId, ct);
            var created = row == null;
            if (created)
            {
                row = new ContractLocationMonth { ContractId = contractId, ContractMonthId = monthId, ContractLocationId = linkId };
                db.ContractLocationMonths.Add(row);
            }
            row!.RevenueNet = dto.RevenueNet!.Value;
            row.EmployeeCosts = dto.EmployeeCosts!.Value;
            row.EmployerCosts = dto.EmployerCosts!.Value;
            row.MaterialCosts = dto.MaterialCosts!.Value;
            row.TransportCosts = dto.TransportCosts!.Value;
            row.OtherAllocatedCosts = dto.OtherAllocatedCosts!.Value;
            await db.SaveChangesAsync(ct);
            var result = await Locations(month, Covered(contractId, month.Month).Where(l => l.Id == linkId)).SingleAsync(ct);
            return new(created ? 201 : 200, result.Finance!);
        }, ct);

    public Task<WorkflowResult> CloseAsync(CleanCheckActor actor, int companyId, int contractId, int monthId, CancellationToken ct) =>
        Write(async () =>
        {
            if (!await IsAdministrator(actor, ct)) return Forbidden();
            var month = await Months(companyId, contractId).AsTracking().SingleOrDefaultAsync(m => m.Id == monthId, ct);
            if (month == null) return Missing();
            if (month.Status == ContractMonthStatus.Closed) return Conflict("Finanzmonat bereits abgeschlossen");
            if (month.Month >= CurrentMonth) return Conflict("Der laufende Finanzmonat kann erst im Folgemonat abgeschlossen werden");
            var links = Covered(contractId, month.Month);
            var finances = db.ContractLocationMonths.Where(f => f.ContractMonthId == monthId);
            if (!await links.AnyAsync(ct) ||
                await links.AnyAsync(l => !finances.Any(f => f.ContractLocationId == l.Id), ct) ||
                await finances.AnyAsync(f => !links.Any(l => l.Id == f.ContractLocationId), ct))
                return Conflict("Für jeden wirksamen Vertragsstandort muss genau eine Finanzaufstellung vorliegen");
            month.Status = ContractMonthStatus.Closed;
            month.ClosedAtUtc = clock.GetUtcNow().UtcDateTime;
            month.ClosedByUserId = actor.UserId;
            await db.SaveChangesAsync(ct);
            return new(200, await Summaries(Months(companyId, contractId).Where(m => m.Id == monthId)).SingleAsync(ct));
        }, ct);
}
