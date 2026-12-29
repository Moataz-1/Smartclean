using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;
using System.Data;
using System.Linq.Expressions;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class CleaningWorkflowRepository(AppDbContext db, TimeProvider clock) : ICleaningWorkflow
{
    private static readonly TimeZoneInfo GermanTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    // PostgreSQL timestamps have microsecond precision. Use the same precision
    // for the immediate response and a later read, rather than returning 100 ns ticks.
    private DateTime UtcNow
    {
        get
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
        }
    }
    private DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, GermanTime);
    private DateOnly Today => DateOnly.FromDateTime(LocalNow);
    private static bool IsAdmin(CleanCheckActor a) => a.Role is AppRoles.Admin or AppRoles.SuperAdmin;
    private static bool IsPlanner(CleanCheckActor a) => IsAdmin(a) || a.Role == AppRoles.Customer;
    private static WorkflowResult Ok(object data) => new(200, data);
    private static WorkflowResult Fail(int status, string message) => new(status, Message: message);
    private static WorkflowResult Missing() => Fail(404, "Standort oder Datensatz nicht gefunden");
    private static WorkflowResult Forbidden() => Fail(403, "Zugriff verweigert");
    private static WorkflowResult Conflict(string message) => Fail(409, message);
    private static WorkflowResult Invalid(string message) => Fail(400, message);

    private Task<bool> IsCurrentActorAsync(CleanCheckActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(actor.UserId) ||
            actor.Role is not (AppRoles.Admin or AppRoles.SuperAdmin or AppRoles.Customer or AppRoles.Employee))
            return Task.FromResult(false);
        var now = clock.GetUtcNow();
        return db.Users.AsNoTracking().AnyAsync(u => u.Id == actor.UserId && u.IsApproved &&
            u.EmailConfirmed && u.PasswordHash != null && u.PasswordHash != "" &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now) &&
            db.UserRoles.Any(ur => ur.UserId == u.Id &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == actor.Role)), ct);
    }

    // Central resource scope for every new CleanCheck read/write. Never trust a
    // user ID from request data and never cache a permission decision.
    private IQueryable<CleaningLocation> AccessibleSites(CleanCheckActor actor, DateOnly date)
    {
        var query = db.CleaningLocations.AsNoTracking().Where(x => x.IsActive && x.Company.IsActive);
        if (IsAdmin(actor)) return query;
        if (actor.Role == AppRoles.Customer)
            return query.Where(x => db.CustomerLocationAccesses.Any(a => a.CompanyId == x.CompanyId &&
                a.LocationId == x.Id && a.CompanyCustomer.CustomerUserId == actor.UserId));
        if (actor.Role == AppRoles.Employee)
            return query.Where(x => db.EmployeeLocationAssignments.Any(a => a.CompanyId == x.CompanyId &&
                a.LocationId == x.Id && a.EmployeeUserId == actor.UserId && a.StartDate <= date &&
                (a.EndDate == null || a.EndDate >= date)));
        return query.Where(_ => false);
    }

    private Task<bool> HasSiteAsync(CleanCheckActor actor, int companyId, int locationId, DateOnly date, CancellationToken ct) =>
        AccessibleSites(actor, date).AnyAsync(x => x.CompanyId == companyId && x.Id == locationId, ct);

    private static readonly Expression<Func<CleaningLocation, AccessibleLocationDTO>> SiteProjection =
        x => new AccessibleLocationDTO(x.CompanyId, x.Company.Name, x.Id, x.Name, x.Street,
            x.HouseNumber, x.ZipCode, x.City, x.AreaInSquareMeters);

    private static bool ValidPage(CleaningWorkflowPageParams p) =>
        p.PageNumber is >= 1 and <= 10000 && p.PageSize is >= 1 and <= 50;
    private static bool ValidPreview(DateOnly date, DateOnly today) => date >= today && date <= today.AddDays(90);

    private static object Page<T>(CleaningWorkflowPageParams p, int total, IReadOnlyList<T> items) =>
        new { pageNumber = p.PageNumber, pageSize = p.PageSize, totalCount = total, data = items };

    public async Task<WorkflowResult> GetLocationsAsync(CleanCheckActor actor, CleaningWorkflowPageParams p, CancellationToken ct)
    {
        if (!await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var today = Today;
        var date = p.OnDate ?? today;
        if (!ValidPage(p) || !ValidPreview(date, today)) return Invalid("Ungültige Seitengröße oder Stichtag (heute bis 90 Tage)");
        var query = AccessibleSites(actor, date);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.Company.Name).ThenBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize).Select(SiteProjection).ToListAsync(ct);
        return Ok(Page(p, total, items));
    }

    public async Task<WorkflowResult> GetLocationAsync(CleanCheckActor actor, int companyId, int locationId, DateOnly? onDate, CancellationToken ct)
    {
        if (!await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var today = Today;
        var date = onDate ?? today;
        if (!ValidPreview(date, today)) return Invalid("Ungültiger Stichtag (heute bis 90 Tage)");
        var site = await AccessibleSites(actor, date).Where(x => x.CompanyId == companyId && x.Id == locationId)
            .Select(SiteProjection).SingleOrDefaultAsync(ct);
        return site is null ? Missing() : Ok(site);
    }

    public async Task<WorkflowResult> GetWorkersAsync(CleanCheckActor actor, int companyId, int locationId,
        CleaningWorkflowPageParams p, CancellationToken ct)
    {
        if (!IsPlanner(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var today = Today;
        var date = p.OnDate ?? today;
        if (!ValidPage(p) || !ValidPreview(date, today)) return Invalid("Ungültige Seitengröße oder Stichtag");
        if (!await HasSiteAsync(actor, companyId, locationId, today, ct)) return Missing();
        var query = db.EmployeeLocationAssignments.AsNoTracking().Where(x => x.CompanyId == companyId &&
            x.LocationId == locationId && x.StartDate <= date && (x.EndDate == null || x.EndDate >= date) &&
            x.EmployeeUser.IsApproved && x.EmployeeUser.EmailConfirmed && x.EmployeeUser.PasswordHash != null &&
            x.EmployeeUser.PasswordHash != "" && db.UserRoles.Any(ur => ur.UserId == x.EmployeeUserId &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Employee)));
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.EmployeeUser.Name).ThenBy(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new LocationWorkerDTO(x.Id, x.EmployeeUser.Name, x.AssignmentType, x.StartDate, x.EndDate))
            .ToListAsync(ct);
        return Ok(Page(p, total, items));
    }

    private IQueryable<CleaningPlan> Plans(int companyId, int locationId) =>
        db.CleaningPlans.Where(x => x.CompanyId == companyId && x.LocationId == locationId);

    private static CleaningPlanDTO DescribePlan(CleaningPlan p) =>
        new(p.Id, p.CompanyId, p.LocationId, p.Version, p.Revision, CleaningSchedule.Days(p.WorkdayMask),
            p.Deadline, p.EffectiveFrom, p.ApprovedAtUtc, p.CreatedAtUtc, p.Items.OrderBy(x => x.Position)
                .Select(x => new CleaningPlanItemDTO(x.Id, x.Area, x.Description, x.Frequency, x.Day, x.Position)).ToArray());

    public async Task<WorkflowResult> GetPlansAsync(CleanCheckActor actor, int companyId, int locationId,
        CleaningWorkflowPageParams p, CancellationToken ct)
    {
        if (!IsPlanner(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (!ValidPage(p) || p.OnDate.HasValue) return Invalid("Nur Seitennummer und Seitengröße verwenden");
        if (!await HasSiteAsync(actor, companyId, locationId, Today, ct)) return Missing();
        var query = Plans(companyId, locationId).AsNoTracking();
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Version).ThenByDescending(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new CleaningPlanSummaryDTO(x.Id, x.Version, x.Revision, x.EffectiveFrom,
                x.ApprovedAtUtc, x.CreatedAtUtc)).ToListAsync(ct);
        return Ok(Page(p, total, items));
    }

    public async Task<WorkflowResult> GetPlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId, CancellationToken ct)
    {
        if (!IsPlanner(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (!await HasSiteAsync(actor, companyId, locationId, Today, ct)) return Missing();
        var plan = await Plans(companyId, locationId).AsNoTracking().Include(p => p.Items)
            .SingleOrDefaultAsync(x => x.Id == planId, ct);
        return plan is null ? Missing() : Ok(DescribePlan(plan));
    }

    private static bool ValidatePlan(CleaningPlanWriteDTO dto)
    {
        if (dto.Workdays is not { Count: >= 1 and <= 7 } || dto.Workdays.Any(d => d is < 1 or > 7) ||
            dto.Workdays.Distinct().Count() != dto.Workdays.Count || dto.Items is not { Count: >= 1 and <= 100 })
            return false;
        foreach (var item in dto.Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Area) || item.Area.Length > 100 ||
                string.IsNullOrWhiteSpace(item.Description) || item.Description.Length > 300 ||
                item.Frequency is not CleaningFrequency frequency || !Enum.IsDefined(frequency))
                return false;
            if (frequency == CleaningFrequency.Daily && item.Day.HasValue ||
                frequency == CleaningFrequency.Weekly && (!item.Day.HasValue || !dto.Workdays.Contains(item.Day.Value)) ||
                frequency == CleaningFrequency.Monthly && item.Day is not (>= 1 and <= 28)) return false;
        }
        // Reject accidental duplicates after trimming; different frequencies or days are distinct schedules.
        return dto.Items.Select(x => (x.Area.Trim().ToUpperInvariant(), x.Description.Trim().ToUpperInvariant(),
            x.Frequency, x.Day)).Distinct().Count() == dto.Items.Count;
    }

    private static void ApplyPlan(CleaningPlan plan, CleaningPlanWriteDTO dto)
    {
        plan.WorkdayMask = CleaningSchedule.Mask(dto.Workdays);
        plan.Deadline = dto.Deadline;
        plan.Items = dto.Items.Select((item, index) => new CleaningPlanItem
        {
            Area = item.Area.Trim(), Description = item.Description.Trim(), Frequency = item.Frequency!.Value,
            Day = item.Day, Position = index + 1
        }).ToList();
    }

    public Task<WorkflowResult> CreatePlanAsync(CleanCheckActor actor, int companyId, int locationId,
        CleaningPlanWriteDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (!IsPlanner(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (!await HasSiteAsync(actor, companyId, locationId, Today, ct)) return Missing();
        if (!ValidatePlan(dto) || dto.Revision.HasValue) return Invalid("Ungültige Checkliste oder Arbeitstage");
        var query = Plans(companyId, locationId);
        if (await query.AnyAsync(x => x.ApprovedAtUtc == null, ct))
            return Conflict("Ein Entwurf ist bereits vorhanden");
        var last = await query.OrderByDescending(x => x.Version)
            .Select(x => new { x.Id, x.Version }).FirstOrDefaultAsync(ct);
        if (dto.BasedOnPlanId != last?.Id)
            return Conflict("Änderungsanfrage muss auf der letzten genehmigten Version basieren");
        var plan = new CleaningPlan { CompanyId = companyId, LocationId = locationId, Version = (last?.Version ?? 0) + 1,
            CreatedAtUtc = UtcNow, CreatedByUserId = actor.UserId };
        ApplyPlan(plan, dto);
        db.CleaningPlans.Add(plan);
        await db.SaveChangesAsync(ct);
        return new WorkflowResult(201, DescribePlan(plan));
    }, ct);

    public Task<WorkflowResult> UpdatePlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId,
        CleaningPlanWriteDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (!IsPlanner(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (!await HasSiteAsync(actor, companyId, locationId, Today, ct)) return Missing();
        if (!ValidatePlan(dto) || dto.Revision is null || dto.BasedOnPlanId.HasValue)
            return Invalid("Gültige Checkliste und aktuelle Revision erforderlich");
        var plan = await Plans(companyId, locationId).Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == planId, ct);
        if (plan is null) return Missing();
        if (plan.ApprovedAtUtc.HasValue) return Conflict("Genehmigte Version ist unveränderlich");
        if (plan.Revision != dto.Revision.Value) return Conflict("Entwurf wurde bereits geändert");
        db.CleaningPlanItems.RemoveRange(plan.Items);
        plan.Items.Clear();
        // Clear old positions before inserting the replacement list; both saves are in the same transaction.
        await db.SaveChangesAsync(ct);
        ApplyPlan(plan, dto);
        plan.Revision++;
        await db.SaveChangesAsync(ct);
        return Ok(DescribePlan(plan));
    }, ct);

    public Task<WorkflowResult> ApprovePlanAsync(CleanCheckActor actor, int companyId, int locationId, int planId,
        CleaningPlanApprovalDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (!IsAdmin(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var today = Today;
        if (!await HasSiteAsync(actor, companyId, locationId, today, ct)) return Missing();
        if (dto.EffectiveFrom is not DateOnly date || date < today || dto.Revision is null)
            return Invalid("Gültigkeitsbeginn darf nicht in der Vergangenheit liegen; Revision erforderlich");
        var plan = await Plans(companyId, locationId).Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == planId, ct);
        if (plan is null) return Missing();
        if (plan.ApprovedAtUtc.HasValue || plan.Revision != dto.Revision.Value)
            return Conflict("Version wurde bereits genehmigt oder geändert");
        if (await Plans(companyId, locationId).AnyAsync(p => p.EffectiveFrom != null && p.EffectiveFrom >= date, ct))
            return Conflict("Gültigkeitsbeginn muss nach der letzten genehmigten Version liegen");
        if (await db.CleaningExecutions.AnyAsync(e => e.CompanyId == companyId && e.LocationId == locationId && e.WorkDate >= date, ct))
            return Conflict("Es liegt bereits eine Reinigung für diesen Zeitraum vor");
        plan.EffectiveFrom = date;
        plan.ApprovedAtUtc = UtcNow;
        plan.ApprovedByUserId = actor.UserId;
        plan.Revision++;
        await NotificationFanout.Customers(db,companyId,locationId,$"plan:{plan.Id}:approved","Ein neuer Reinigungsplan wurde genehmigt.",UtcNow,ct);
        await db.SaveChangesAsync(ct);
        return Ok(DescribePlan(plan));
    }, ct);

    private Task<bool> HasActiveContractAsync(int companyId, int locationId, DateOnly date, CancellationToken ct) =>
        db.ContractLocations.AsNoTracking().AnyAsync(l => l.CompanyId == companyId && l.LocationId == locationId &&
            l.Contract.Status == ContractStatus.Active && l.Contract.StartDate <= date &&
            (l.Contract.EndDate == null || l.Contract.EndDate >= date) &&
            l.StartDate <= date && (l.EndDate == null || l.EndDate >= date), ct);

    private Task<CleaningPlan?> EffectivePlanAsync(int companyId, int locationId, DateOnly date, CancellationToken ct) =>
        Plans(companyId, locationId).AsNoTracking().Where(p => p.ApprovedAtUtc.HasValue && p.EffectiveFrom <= date)
            .OrderByDescending(p => p.EffectiveFrom).ThenByDescending(p => p.Version).Include(p => p.Items).FirstOrDefaultAsync(ct);

    private IQueryable<CleaningExecution> Executions(int companyId, int locationId, DateOnly date) =>
        db.CleaningExecutions.Where(e => e.CompanyId == companyId && e.LocationId == locationId && e.WorkDate == date);

    private IQueryable<CleaningExecution> WithDetails(IQueryable<CleaningExecution> query) =>
        query.Include(e => e.Plan).Include(e => e.Participants).ThenInclude(p => p.EmployeeUser)
            .Include(e => e.Checks).ThenInclude(c => c.PlanItem).AsSplitQuery();

    private static IEnumerable<CleaningPlanItem> Due(CleaningPlan plan, DateOnly date) =>
        plan.Items.Where(i => CleaningSchedule.IsDue(plan.WorkdayMask, i.Frequency, i.Day, date)).OrderBy(i => i.Position);

    private static DailyCleaningDTO DescribeDaily(CleanCheckActor actor, DateOnly date, CleaningPlan? plan,
        bool activeContract, bool canStart, CleaningExecution? execution)
    {
        if (execution is not null)
        {
            return new(date, execution.PlanId, execution.Plan.Version, execution.Plan.Deadline, activeContract,
                canStart && activeContract && execution.CompletedAtUtc == null && !execution.Participants.Any(p => p.SignedAtUtc.HasValue), execution.Id, execution.StartedAtUtc,
                execution.CompletedAtUtc, execution.CompletedOnTime,
                execution.Checks.OrderBy(c => c.PlanItem.Position).Select(c => new DailyCleaningTaskDTO(
                    c.PlanItemId, c.Id, c.PlanItem.Area, c.PlanItem.Description, c.PlanItem.Position,
                    c.CheckedAtUtc, c.CheckedByParticipantId)).ToArray(),
                execution.Participants.OrderBy(p => p.Id).Select(p => new CleaningParticipantDTO(p.Id,
                    p.EmployeeUserId is null ? "Ehemaliger Mitarbeiter" : p.EmployeeUser?.Name,
                    p.JoinedAtUtc, p.SignedAtUtc, p.EmployeeUserId == actor.UserId, p.ExcusedAtUtc, IsAdmin(actor) ? p.ExcuseReason : null)).ToArray());
        }
        DailyCleaningTaskDTO[] tasks = plan is null ? [] : Due(plan, date).Select(i => new DailyCleaningTaskDTO(i.Id, null,
            i.Area, i.Description, i.Position, null, null)).ToArray();
        return new(date, plan?.Id, plan?.Version, plan?.Deadline, activeContract, canStart && tasks.Length > 0,
            null, null, null, null, tasks, []);
    }

    public async Task<WorkflowResult> GetDailyAsync(CleanCheckActor actor, int companyId, int locationId, DateOnly? onDate, CancellationToken ct)
    {
        if (!await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var today = Today;
        var date = onDate ?? today;
        if (date > today.AddDays(90) || actor.Role == AppRoles.Employee && date < today)
            return Invalid("Stichtag nicht im erlaubten Zeitraum");
        if (!await HasSiteAsync(actor, companyId, locationId, actor.Role == AppRoles.Employee ? date : today, ct))
            return Missing();
        var active = await HasActiveContractAsync(companyId, locationId, date, ct);
        var execution = await WithDetails(Executions(companyId, locationId, date).AsNoTracking()).SingleOrDefaultAsync(ct);
        var plan = execution?.Plan ?? await EffectivePlanAsync(companyId, locationId, date, ct);
        return Ok(DescribeDaily(actor, date, plan, active, actor.Role == AppRoles.Employee && date == today && active, execution));
    }

    public Task<WorkflowResult> StartAsync(CleanCheckActor actor, int companyId, int locationId, CancellationToken ct) =>
        WriteAsync(async () =>
    {
        if (actor.Role != AppRoles.Employee || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var date = Today;
        if (!await HasSiteAsync(actor, companyId, locationId, date, ct)) return Missing();
        var existing = await WithDetails(Executions(companyId, locationId, date)).SingleOrDefaultAsync(ct);
        var active = await HasActiveContractAsync(companyId, locationId, date, ct);
        if (existing is not null)
        {
            if (existing.Participants.Any(p => p.EmployeeUserId == actor.UserId && p.ExcusedAtUtc.HasValue))
                return Conflict("Teilnahme wurde administrativ entschuldigt");
            if (existing.Participants.Any(p => p.EmployeeUserId == actor.UserId))
                return Ok(DescribeDaily(actor, date, existing.Plan, active, active, existing));
            if (existing.CompletedAtUtc.HasValue || existing.Participants.Any(p => p.SignedAtUtc.HasValue))
                return Conflict("Reinigung wurde bereits bestätigt oder abgeschlossen");
            if (!active) return Conflict("Kein aktiver Vertrag für diesen Standort und Tag");
            if (existing.Participants.Count >= 50) return Conflict("Maximale Teilnehmerzahl erreicht");
            existing.Participants.Add(new CleaningExecutionParticipant { EmployeeUserId = actor.UserId, JoinedAtUtc = UtcNow });
            existing.Revision++;
            await db.SaveChangesAsync(ct);
            var joined = await WithDetails(Executions(companyId, locationId, date).AsNoTracking()).SingleAsync(ct);
            return Ok(DescribeDaily(actor, date, joined.Plan, active, active, joined));
        }
        if (!active) return Conflict("Kein aktiver Vertrag für diesen Standort und Tag");
        var plan = await EffectivePlanAsync(companyId, locationId, date, ct);
        if (plan is null) return Conflict("Kein genehmigter Reinigungsplan");
        var due = Due(plan, date).ToArray();
        if (due.Length == 0) return Conflict("Heute sind keine Reinigungsaufgaben geplant");
        var execution = new CleaningExecution
        {
            CompanyId = companyId, LocationId = locationId, PlanId = plan.Id, WorkDate = date, StartedAtUtc = UtcNow,
            Participants = new List<CleaningExecutionParticipant> { new() { EmployeeUserId = actor.UserId, JoinedAtUtc = UtcNow } },
            Checks = due.Select(i => new CleaningExecutionCheck { PlanId = plan.Id, PlanItemId = i.Id }).ToList()
        };
        db.CleaningExecutions.Add(execution);
        await db.SaveChangesAsync(ct);
        // Read persisted names and task definitions without loading or attaching the immutable plan graph for insertion.
        var result = await WithDetails(Executions(companyId, locationId, date).AsNoTracking()).SingleAsync(ct);
        return new WorkflowResult(201, DescribeDaily(actor, date, result.Plan, true, true, result));
    }, ct);

    public Task<WorkflowResult> CheckAsync(CleanCheckActor actor, int companyId, int locationId, int executionId,
        int checkId, CleaningCheckWriteDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (actor.Role != AppRoles.Employee || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (dto.IsDone is not bool done) return Invalid("Erledigt-Status erforderlich");
        var date = Today;
        if (!await HasSiteAsync(actor, companyId, locationId, date, ct)) return Missing();
        var execution = await WithDetails(Executions(companyId, locationId, date)).SingleOrDefaultAsync(x => x.Id == executionId, ct);
        if (execution is null) return Missing();
        var participant = execution.Participants.SingleOrDefault(p => p.EmployeeUserId == actor.UserId);
        if (participant is null || participant.ExcusedAtUtc.HasValue) return Conflict("Aktive Teilnahme erforderlich");
        var check = execution.Checks.SingleOrDefault(x => x.Id == checkId);
        if (check is null) return Missing();
        if (execution.CompletedAtUtc.HasValue || execution.Participants.Any(p => p.SignedAtUtc.HasValue))
            return Conflict("Nach der ersten Bestätigung sind Aufgaben unveränderlich");
        if (check.CheckedAtUtc.HasValue && check.CheckedByParticipantId != participant.Id)
            return Conflict("Aufgabe wurde bereits von einem anderen Mitarbeiter bestätigt");
        if (check.CheckedAtUtc.HasValue != done)
        {
            check.CheckedAtUtc = done ? UtcNow : null;
            check.CheckedByParticipantId = done ? participant.Id : null;
            execution.Revision++;
            await db.SaveChangesAsync(ct);
        }
        return Ok(DescribeDaily(actor, date, execution.Plan, await HasActiveContractAsync(companyId, locationId, date, ct), true, execution));
    }, ct);

    public Task<WorkflowResult> SignAsync(CleanCheckActor actor, int companyId, int locationId, int executionId,
        CleaningSignatureDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (actor.Role != AppRoles.Employee || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        if (dto.Confirmed != true) return Invalid("Persönliche Bestätigung erforderlich");
        if (!await HasSiteAsync(actor, companyId, locationId, Today, ct)) return Missing();
        var execution = await WithDetails(db.CleaningExecutions.Where(e => e.CompanyId == companyId &&
            e.LocationId == locationId && e.WorkDate <= Today)).SingleOrDefaultAsync(x => x.Id == executionId, ct);
        if (execution is null) return Missing();
        var date = execution.WorkDate;
        var participant = execution.Participants.SingleOrDefault(p => p.EmployeeUserId == actor.UserId);
        if (participant is null || participant.ExcusedAtUtc.HasValue) return Conflict("Aktive Teilnahme erforderlich");
        if (participant.SignedAtUtc is null)
        {
            if (await IsArchived(execution, ct)) return Conflict("Monatsbericht bereits archiviert");
            if (execution.CompletedAtUtc.HasValue || execution.Checks.Count == 0 ||
                execution.Checks.Any(c => c.CheckedAtUtc == null))
                return Conflict("Bestätigung erst nach Erledigung aller geplanten Aufgaben möglich");
            var now = UtcNow;
            participant.SignedAtUtc = now;
            CompleteIfConfirmed(execution);
            execution.Revision++;
            await db.SaveChangesAsync(ct);
        }
        return Ok(DescribeDaily(actor, date, execution.Plan, await HasActiveContractAsync(companyId, locationId, date, ct), false, execution));
    }, ct);

    private Task<bool> IsArchived(CleaningExecution execution, CancellationToken ct) =>
        db.SiteMonthlyReports.AnyAsync(r => r.CompanyId == execution.CompanyId && r.LocationId == execution.LocationId &&
            r.Month == new DateOnly(execution.WorkDate.Year, execution.WorkDate.Month, 1), ct);

    private static void CompleteIfConfirmed(CleaningExecution execution)
    {
        if (execution.Checks.Count == 0 || execution.Checks.Any(c => c.CheckedAtUtc == null) ||
            execution.Participants.Any(p => p.SignedAtUtc == null && p.ExcusedAtUtc == null)) return;
        var lastSignature = execution.Participants.Max(p => p.SignedAtUtc);
        if (lastSignature is not DateTime signed) return;
        execution.CompletedAtUtc = signed;
        var local = TimeZoneInfo.ConvertTimeFromUtc(signed, GermanTime);
        execution.CompletedOnTime = execution.Plan.Deadline is TimeOnly deadline
            ? DateOnly.FromDateTime(local) == execution.WorkDate && TimeOnly.FromDateTime(local) <= deadline : null;
    }

    public Task<WorkflowResult> ExcuseAsync(CleanCheckActor actor, int companyId, int locationId, int executionId,
        int participantId, CleaningExcuseDTO dto, CancellationToken ct) => WriteAsync(async () =>
    {
        if (!IsAdmin(actor) || !await IsCurrentActorAsync(actor, ct)) return Forbidden();
        var reason = dto.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Invalid("Begründung (1–500 Zeichen) erforderlich");
        var execution = await WithDetails(db.CleaningExecutions.Where(e => e.CompanyId == companyId &&
            e.LocationId == locationId && e.WorkDate <= Today)).SingleOrDefaultAsync(x => x.Id == executionId, ct);
        if (execution is null) return Missing();
        var participant = execution.Participants.SingleOrDefault(p => p.Id == participantId);
        if (participant is null) return Missing();
        if (execution.CompletedAtUtc.HasValue || participant.SignedAtUtc.HasValue || participant.ExcusedAtUtc.HasValue ||
            await IsArchived(execution, ct)) return Conflict("Teilnahme oder Monatsbericht bereits abgeschlossen");
        if (!execution.Participants.Any(p => p.Id != participantId && p.ExcusedAtUtc == null))
            return Conflict("Mindestens ein nicht entschuldigter Teilnehmer muss verbleiben");
        // Preserve the actual task attribution and never manufacture a signature.
        participant.ExcusedAtUtc = UtcNow;
        participant.ExcusedByUserId = actor.UserId;
        participant.ExcuseReason = reason;
        CompleteIfConfirmed(execution);
        execution.Revision++;
        await db.SaveChangesAsync(ct);
        return Ok(DescribeDaily(actor, execution.WorkDate, execution.Plan,
            await HasActiveContractAsync(companyId, locationId, execution.WorkDate, ct), false, execution));
    }, ct);

    private async Task<WorkflowResult> WriteAsync(Func<Task<WorkflowResult>> action, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var result = await action();
            if (result.StatusCode is >= 200 and < 300) await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception ex) when (IsWriteConflict(ex))
        {
            db.ChangeTracker.Clear();
            return Conflict("Gleichzeitige Änderung erkannt; Daten erneut laden");
        }
    }

    private static bool IsWriteConflict(Exception exception)
    {
        for (Exception? e = exception; e is not null; e = e.InnerException)
        {
            if (e is DbUpdateConcurrencyException) return true;
            if (e is PostgresException pg && pg.SqlState is PostgresErrorCodes.SerializationFailure or
                PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
                return true;
        }
        return false;
    }
}
