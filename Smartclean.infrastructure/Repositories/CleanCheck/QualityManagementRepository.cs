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

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class QualityManagementRepository(AppDbContext db, TimeProvider clock, ComplaintSla sla) : IQualityManagement
{
    private DateOnly Today => EvaluationCalendar.Today(clock);
    private DateTime Now
    {
        get { var n = clock.GetUtcNow().UtcDateTime; return new(n.Ticks - n.Ticks % 10, DateTimeKind.Utc); }
    }
    private static bool Admin(CleanCheckActor a) => a.Role is AppRoles.Admin or AppRoles.SuperAdmin;
    private static WorkflowResult Ok(object value) => new(200, value);
    private static WorkflowResult Fail(int status, string msg) => new(status, Message: msg);
    private static WorkflowResult Missing() => Fail(404, "Standort oder Datensatz nicht gefunden");
    private static WorkflowResult Forbidden() => Fail(403, "Zugriff verweigert");
    private static WorkflowResult Conflict(string msg = "Datensatz wurde gleichzeitig geändert") => Fail(409, msg);
    private static bool Page(int n, int s) => n is >= 1 and <= 10000 && s is >= 1 and <= 50;
    private static object ResultPage<T>(int number, int size, int total, IReadOnlyList<T> items) =>
        new { pageNumber = number, pageSize = size, totalCount = total, data = items };
    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private Task<bool> Current(CleanCheckActor a, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(a.UserId) || a.Role is not (AppRoles.Admin or AppRoles.SuperAdmin or AppRoles.Customer or AppRoles.Employee))
            return Task.FromResult(false);
        var now = clock.GetUtcNow();
        return db.Users.AsNoTracking().AnyAsync(u => u.Id == a.UserId && u.IsApproved && u.EmailConfirmed &&
            u.PasswordHash != null && u.PasswordHash != "" && (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now) &&
            db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == a.Role)), ct);
    }

    private IQueryable<CleaningLocation> Sites(CleanCheckActor a)
    {
        var today = Today;
        var q = db.CleaningLocations.Where(x => x.IsActive && x.Company.IsActive);
        if (Admin(a)) return q;
        if (a.Role == AppRoles.Customer)
            return q.Where(x => db.CustomerLocationAccesses.Any(r => r.CompanyId == x.CompanyId && r.LocationId == x.Id &&
                r.CompanyCustomer.CustomerUserId == a.UserId));
        if (a.Role == AppRoles.Employee)
            return q.Where(x => db.EmployeeLocationAssignments.Any(r => r.CompanyId == x.CompanyId && r.LocationId == x.Id &&
                r.EmployeeUserId == a.UserId && r.StartDate <= today && (r.EndDate == null || r.EndDate >= today)));
        return q.Where(_ => false);
    }

    private Task<bool> HasSite(CleanCheckActor a, int c, int l, CancellationToken ct) =>
        Sites(a).AnyAsync(x => x.CompanyId == c && x.Id == l, ct);
    private IQueryable<CleaningComplaint> Complaints(CleanCheckActor a, int c, int l)
    {
        var sites = Sites(a);
        var q = db.CleaningComplaints.Where(x => sites.Any(s => s.CompanyId == x.CompanyId && s.Id == x.LocationId));
        if (c > 0) q = q.Where(x => x.CompanyId == c && x.LocationId == l);
        if (a.Role == AppRoles.Employee) q = q.Where(x => x.AssignedEmployeeUserId == a.UserId);
        return q;
    }

    private static ComplaintDTO Describe(CleaningComplaint x, bool admin, DateTime now) =>
        new(x.Id, x.CompanyId, x.LocationId, x.ExecutionId, x.Category, x.Title, x.Description, x.Status, x.CreatedAtUtc,
            x.ResponseDueAtUtc, x.FirstResponseAtUtc, x.ResolvedAtUtc, x.ClosedAtUtc, ComplaintSla.Late(x.ResponseDueAtUtc, x.FirstResponseAtUtc, now),
            x.RequiresVisit, x.VisitCompletedAtUtc, x.Revision, x.AssignedEmployeeUserId != null, admin ? x.AssignedEmployeeUserId : null);

    public async Task<WorkflowResult> ComplaintsAsync(CleanCheckActor a, int c, int l, ComplaintPageParams p, CancellationToken ct)
    {
        if (!await Current(a, ct) || (c == 0 && !Admin(a))) return Forbidden();
        if (!Page(p.PageNumber, p.PageSize) || (p.Status.HasValue && !Enum.IsDefined(p.Status.Value))) return Fail(400, "Ungültiger Filter");
        if (c > 0 && !await HasSite(a, c, l, ct)) return Missing();
        var now = Now;
        var q = Complaints(a, c, l).AsNoTracking();
        if (p.Status is { } status) q = q.Where(x => x.Status == status);
        if (p.NeedsAttention) q = q.Where(x =>
            (x.FirstResponseAtUtc == null && x.ResponseDueAtUtc < now) || (x.RequiresVisit && x.VisitCompletedAtUtc == null));
        var count = await q.CountAsync(ct);
        bool admin = Admin(a);
        var data = await q.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new ComplaintDTO(x.Id, x.CompanyId, x.LocationId, x.ExecutionId, x.Category, x.Title, x.Description, x.Status,
                x.CreatedAtUtc, x.ResponseDueAtUtc, x.FirstResponseAtUtc, x.ResolvedAtUtc, x.ClosedAtUtc,
                (x.FirstResponseAtUtc ?? now) > x.ResponseDueAtUtc, x.RequiresVisit, x.VisitCompletedAtUtc,
                x.Revision, x.AssignedEmployeeUserId != null, admin ? x.AssignedEmployeeUserId : null)).ToListAsync(ct);
        return Ok(ResultPage(p.PageNumber, p.PageSize, count, data));
    }

    public async Task<WorkflowResult> ComplaintEventsAsync(CleanCheckActor a, int c, int l, int id, EvaluationPageParams p, CancellationToken ct)
    {
        if (!await Current(a, ct)) return Forbidden();
        if (!Page(p.PageNumber, p.PageSize)) return Fail(400, "Ungültige Seitengröße");
        if (!await Complaints(a, c, l).AnyAsync(x => x.Id == id, ct)) return Missing();
        var q = db.ComplaintEvents.AsNoTracking().Where(x => x.ComplaintId == id);
        var count = await q.CountAsync(ct);
        var data = await q.OrderBy(x => x.Revision).Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new ComplaintEventDTO(x.Status, x.Note, x.CreatedAtUtc, x.Revision)).ToListAsync(ct);
        return Ok(ResultPage(p.PageNumber, p.PageSize, count, data));
    }

    private async Task<WorkflowResult> Write(Func<Task<WorkflowResult>> action, CancellationToken ct)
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
            return Conflict();
        }
    }

    private static bool IsWriteConflict(Exception exception)
    {
        for (Exception? e = exception; e is not null; e = e.InnerException)
        {
            if (e is DbUpdateConcurrencyException) return true;
            if (e is PostgresException pg && pg.SqlState is
                PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or
                PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation) return true;
        }
        return false;
    }

    private void Event(CleaningComplaint complaint, CleanCheckActor a, string? note, DateTime now) =>
        db.ComplaintEvents.Add(new ComplaintEvent { Complaint = complaint, Status = complaint.Status,
            ActorUserId = a.UserId, Note = Trim(note), CreatedAtUtc = now, Revision = complaint.Revision });

    public Task<WorkflowResult> CreateComplaintAsync(CleanCheckActor a, int c, int l, ComplaintCreateDTO d, CancellationToken ct) =>
        Write(async () =>
        {
            if (!(a.Role == AppRoles.Customer || Admin(a)) || !await Current(a, ct)) return Forbidden();
            if (!await HasSite(a, c, l, ct)) return Missing();
            if (d.Urgent) return Fail(400, "Dringende Probleme bitte sofort telefonisch melden. Diese Schnittstelle ist für normale Reklamationen.");
            if (d.Category is null || !Enum.IsDefined(d.Category.Value) || string.IsNullOrWhiteSpace(d.Title) ||
                d.Title.Length > 200 || string.IsNullOrWhiteSpace(d.Description) || d.Description.Length > 2000)
                return Fail(400, "Kategorie, Titel und Beschreibung erforderlich");
            if (d.ExecutionId.HasValue && !await db.CleaningExecutions.AnyAsync(x => x.Id == d.ExecutionId && x.CompanyId == c &&
                x.LocationId == l && x.CompletedAtUtc != null, ct)) return Missing();
            var now = Now;
            var key = string.Join(' ', d.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
            if (key.Length > 200) return Fail(400, "Titel zu lang");
            var repeat = await db.CleaningComplaints.AnyAsync(x => x.CompanyId == c && x.LocationId == l &&
                x.Category == d.Category && x.IssueKey == key && x.CreatedAtUtc >= now.AddDays(-30), ct);
            var complaint = new CleaningComplaint { CompanyId = c, LocationId = l, CustomerUserId = a.Role == AppRoles.Customer ? a.UserId : null,
                ExecutionId = d.ExecutionId, Category = d.Category.Value, Title = d.Title.Trim(), IssueKey = key, Description = d.Description.Trim(),
                CreatedAtUtc = now, ResponseDueAtUtc = sla.DueAt(now), RequiresVisit = repeat };
            db.CleaningComplaints.Add(complaint);
            Event(complaint, a, null, now);
            await db.SaveChangesAsync(ct);
            await NotificationFanout.Admins(db,c,l,$"complaint:{complaint.Id}:new",
                complaint.RequiresVisit ? "Neue wiederholte Reklamation: Kontrollbesuch erforderlich." : "Eine neue Reklamation ist eingegangen.",now,ct);
            await db.SaveChangesAsync(ct);
            return new WorkflowResult(201, Describe(complaint, Admin(a), now));
        }, ct);

    private static bool Transition(ComplaintStatus old, ComplaintStatus next, CleanCheckActor a) =>
        Admin(a) ? (old, next) is (ComplaintStatus.Open, ComplaintStatus.Acknowledged) or
            (ComplaintStatus.Acknowledged, ComplaintStatus.InProgress) or (ComplaintStatus.InProgress, ComplaintStatus.Resolved) or
            (ComplaintStatus.Resolved, ComplaintStatus.Closed) or (ComplaintStatus.Resolved, ComplaintStatus.Reopened) or
            (ComplaintStatus.Closed, ComplaintStatus.Reopened) or (ComplaintStatus.Reopened, ComplaintStatus.InProgress)
        : a.Role == AppRoles.Customer ? (old, next) is (ComplaintStatus.Resolved, ComplaintStatus.Closed) or
            (ComplaintStatus.Resolved, ComplaintStatus.Reopened) or (ComplaintStatus.Closed, ComplaintStatus.Reopened)
        : a.Role == AppRoles.Employee && (old, next) is (ComplaintStatus.Acknowledged, ComplaintStatus.InProgress) or
            (ComplaintStatus.InProgress, ComplaintStatus.Resolved) or (ComplaintStatus.Reopened, ComplaintStatus.InProgress);

    public Task<WorkflowResult> UpdateComplaintAsync(CleanCheckActor a, int c, int l, int id, ComplaintUpdateDTO d, CancellationToken ct) =>
        Write(async () =>
        {
            if (!await Current(a, ct)) return Forbidden();
            var x = await Complaints(a, c, l).AsTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (x is null) return Missing();
            if (d.Status is null || !Enum.IsDefined(d.Status.Value) || d.Note?.Length > 1000 || d.Revision < 1)
                return Fail(400, "Status oder Revision ungültig");
            if (x.Revision != d.Revision) return Conflict("Veraltete Revision");
            if (!Transition(x.Status, d.Status.Value, a)) return Conflict("Statuswechsel nicht zulässig");
            if (d.Status == ComplaintStatus.Closed && x.RequiresVisit && x.VisitCompletedAtUtc == null)
                return Conflict("Erforderlichen Kontrollbesuch zuerst dokumentieren");
            var now = Now;
            x.Status = d.Status.Value;
            if (x.Status == ComplaintStatus.Acknowledged) x.FirstResponseAtUtc ??= now;
            if (x.Status == ComplaintStatus.Resolved) x.ResolvedAtUtc = now;
            if (x.Status == ComplaintStatus.Closed) x.ClosedAtUtc = now;
            if (x.Status == ComplaintStatus.Reopened) { x.ResolvedAtUtc = null; x.ClosedAtUtc = null; }
            x.Revision++;
            Event(x, a, d.Note, now);
            if (a.Role != AppRoles.Customer)
                await NotificationFanout.Customers(db,c,l,$"complaint:{x.Id}:status:{x.Revision}","Der Status einer Reklamation wurde geändert.",now,ct);
            else
                await NotificationFanout.Admins(db,c,l,$"complaint:{x.Id}:status:{x.Revision}","Ein Kunde hat eine Reklamation aktualisiert.",now,ct);
            await db.SaveChangesAsync(ct);
            return Ok(Describe(x, Admin(a), now));
        }, ct);

    public Task<WorkflowResult> AssignComplaintAsync(CleanCheckActor a, int c, int l, int id, ComplaintAssignmentDTO d, CancellationToken ct) =>
        Write(async () =>
        {
            if (!Admin(a) || !await Current(a, ct)) return Forbidden();
            var x = await Complaints(a, c, l).AsTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (x is null) return Missing();
            if (x.Revision != d.Revision || x.Status is ComplaintStatus.Closed or ComplaintStatus.Resolved)
                return Conflict("Veraltete Revision oder abgeschlossene Reklamation");
            if (d.EmployeeUserId is { } user)
            {
                var today = Today;
                if (!await Current(new(user, AppRoles.Employee), ct) ||
                    !await db.EmployeeLocationAssignments.AnyAsync(e => e.CompanyId == c && e.LocationId == l &&
                        e.EmployeeUserId == user && e.StartDate <= today && (e.EndDate == null || e.EndDate >= today), ct))
                    return Missing();
            }
            x.AssignedEmployeeUserId = d.EmployeeUserId;
            x.Revision++;
            var now = Now;
            Event(x, a, d.EmployeeUserId is null ? "Mitarbeiterzuordnung aufgehoben" : "Mitarbeiter zugeordnet", now);
            await db.SaveChangesAsync(ct);
            return Ok(Describe(x, true, now));
        }, ct);

    public Task<WorkflowResult> CompleteVisitAsync(CleanCheckActor a, int c, int l, int id, ComplaintVisitDTO d, CancellationToken ct) =>
        Write(async () =>
        {
            if (!Admin(a) || !await Current(a, ct)) return Forbidden();
            var x = await Complaints(a, c, l).AsTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (x is null) return Missing();
            if (x.Revision != d.Revision || !x.RequiresVisit || x.VisitCompletedAtUtc != null) return Conflict("Kein offener Kontrollbesuch");
            if (string.IsNullOrWhiteSpace(d.Note) || d.Note.Length > 1000) return Fail(400, "Besuchsnotiz erforderlich");
            var now = Now;
            x.VisitCompletedAtUtc = now;
            x.Revision++;
            Event(x, a, d.Note, now);
            await db.SaveChangesAsync(ct);
            return Ok(Describe(x, true, now));
        }, ct);

    private IQueryable<OfficeInspection> Inspections(int c, int l) => db.OfficeInspections.Where(x => x.CompanyId == c && x.LocationId == l);
    private Task<OfficeInspectionDTO?> FindInspection(int c, int l, int id, CancellationToken ct) =>
        Inspections(c,l).AsNoTracking().Where(x => x.Id == id).Select(x => new OfficeInspectionDTO(x.Id, x.Month, x.InspectedAtUtc,
            x.Items.OrderBy(i => i.Area).Select(i => new OfficeInspectionItemDTO(i.Id, i.Area, i.Condition, i.Observation,
                i.Recommendation, i.Photo != null)).ToList())).SingleOrDefaultAsync(ct);

    public async Task<WorkflowResult> InspectionsAsync(CleanCheckActor a, int c, int l, EvaluationPageParams p, CancellationToken ct)
    {
        if (!(Admin(a) || a.Role == AppRoles.Customer) || !await Current(a, ct)) return Forbidden();
        if (!Page(p.PageNumber, p.PageSize)) return Fail(400, "Ungültige Seitengröße");
        if (!await HasSite(a, c, l, ct)) return Missing();
        var q = Inspections(c,l).AsNoTracking();
        var count = await q.CountAsync(ct);
        var data = await q.OrderByDescending(x => x.Month).Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new { x.Id, x.Month, x.InspectedAtUtc }).ToListAsync(ct);
        return Ok(ResultPage(p.PageNumber, p.PageSize, count, data));
    }

    public async Task<WorkflowResult> InspectionAsync(CleanCheckActor a, int c, int l, int id, CancellationToken ct)
    {
        if (!(Admin(a) || a.Role == AppRoles.Customer) || !await Current(a, ct)) return Forbidden();
        if (!await HasSite(a, c, l, ct)) return Missing();
        var result = await FindInspection(c,l,id,ct);
        return result is null ? Missing() : Ok(result);
    }

    public Task<WorkflowResult> CreateInspectionAsync(CleanCheckActor a, int c, int l, OfficeInspectionWriteDTO d, CancellationToken ct) =>
        Write(async () =>
        {
            if (!Admin(a) || !await Current(a, ct)) return Forbidden();
            if (!await HasSite(a, c, l, ct)) return Missing();
            if (d.Items is null || d.Items.Count != 6 || d.Items.Any(i => i is null || i.Area is null || i.Condition is null ||
                !Enum.IsDefined(i.Area.Value) || !Enum.IsDefined(i.Condition.Value) ||
                i.Observation?.Length > 1000 || i.Recommendation?.Length > 1000) ||
                d.Items.Select(i => i.Area).Distinct().Count() != 6) return Fail(400, "Alle sechs Bereiche genau einmal angeben");
            var today = Today;
            var month = new DateOnly(today.Year, today.Month, 1);
            if (await Inspections(c,l).AnyAsync(x => x.Month == month, ct)) return Conflict("Monatlicher Office Health Check bereits vorhanden");
            var x = new OfficeInspection { CompanyId = c, LocationId = l, Month = month, InspectorUserId = a.UserId, InspectedAtUtc = Now,
                Items = d.Items.Select(i => new OfficeInspectionItem { Area = i.Area!.Value, Condition = i.Condition!.Value,
                    Observation = Trim(i.Observation), Recommendation = Trim(i.Recommendation) }).ToList() };
            db.OfficeInspections.Add(x);
            await db.SaveChangesAsync(ct);
            return new WorkflowResult(201, (await FindInspection(c,l,x.Id,ct))!);
        }, ct);

    public Task<WorkflowResult> AddPhotoAsync(CleanCheckActor a, int c, int l, int id, int item, byte[] jpeg, CancellationToken ct) =>
        Write(async () =>
        {
            if (!Admin(a) || !await Current(a, ct)) return Forbidden();
            if (!await HasSite(a, c, l, ct)) return Missing();
            if (jpeg.Length is < 4 or > 1000000 || jpeg[0] != 255 || jpeg[1] != 216) return Fail(400,"Ungültiges Foto");
            if (!await db.OfficeInspectionItems.AnyAsync(x => x.Id == item && x.InspectionId == id &&
                x.Inspection.CompanyId == c && x.Inspection.LocationId == l, ct)) return Missing();
            if (await db.OfficeInspectionPhotos.AnyAsync(x => x.ItemId == item, ct)) return Conflict("Bereits ein Foto für diesen Bereich gespeichert");
            db.OfficeInspectionPhotos.Add(new() { ItemId = item, Jpeg = jpeg, CreatedAtUtc = Now });
            await db.SaveChangesAsync(ct);
            return new WorkflowResult(201, new { itemId = item, hasPhoto = true });
        }, ct);

    public async Task<WorkflowResult> PhotoAsync(CleanCheckActor a, int c, int l, int id, int item, CancellationToken ct)
    {
        if (!(Admin(a) || a.Role == AppRoles.Customer) || !await Current(a, ct)) return Forbidden();
        if (!await HasSite(a, c, l, ct)) return Missing();
        var bytes = await db.OfficeInspectionPhotos.AsNoTracking().Where(x => x.ItemId == item && x.Item.InspectionId == id &&
            x.Item.Inspection.CompanyId == c && x.Item.Inspection.LocationId == l).Select(x => x.Jpeg).SingleOrDefaultAsync(ct);
        return bytes is null ? Missing() : Ok(bytes);
    }
}
