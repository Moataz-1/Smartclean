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

public sealed class EvaluationWorkflowRepository(AppDbContext db, TimeProvider clock) : IEvaluationWorkflow
{
    private DateOnly Today => EvaluationCalendar.Today(clock);
    private DateTime Now
    {
        get
        {
            var n = clock.GetUtcNow().UtcDateTime;
            return new(n.Ticks - n.Ticks % 10, DateTimeKind.Utc);
        }
    }

    private static bool Admin(CleanCheckActor a) => a.Role is AppRoles.Admin or AppRoles.SuperAdmin;
    private static WorkflowResult Ok(object value) => new(200, value);
    private static WorkflowResult Missing() => new(404, Message: "Standort oder Bewertung nicht gefunden");
    private static WorkflowResult Forbidden() => new(403, Message: "Zugriff verweigert");
    private static WorkflowResult Invalid(string message) => new(400, Message: message);
    private static WorkflowResult Conflict(string message) => new(409, Message: message);
    private static bool Page(int n, int size) => n is >= 1 and <= 10000 && size is >= 1 and <= 50;
    private static object ResultPage<T>(int number, int size, int total, IReadOnlyList<T> items) =>
        new { pageNumber = number, pageSize = size, totalCount = total, data = items };

    private Task<bool> IsCurrentActor(CleanCheckActor a, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(a.UserId) || a.Role is not (AppRoles.Admin or AppRoles.SuperAdmin or AppRoles.Customer or AppRoles.Employee))
            return Task.FromResult(false);
        var now = clock.GetUtcNow();
        return db.Users.AsNoTracking().AnyAsync(u => u.Id == a.UserId && u.IsApproved && u.EmailConfirmed &&
            u.PasswordHash != null && u.PasswordHash != "" && (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now) &&
            db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == a.Role)), ct);
    }

    // Authorization is checked on every request. Public reads use a separate
    // allowlisted projection and never expose any location or customer IDs.
    private IQueryable<CleaningLocation> Sites(CleanCheckActor actor)
    {
        var q = db.CleaningLocations.AsNoTracking().Where(x => x.IsActive && x.Company.IsActive);
        if (Admin(actor)) return q;
        if (actor.Role == AppRoles.Customer)
            return q.Where(x => db.CustomerLocationAccesses.Any(a => a.CompanyId == x.CompanyId &&
                a.LocationId == x.Id && a.CompanyCustomer.CustomerUserId == actor.UserId));
        if (actor.Role == AppRoles.Employee)
            return q.Where(x => db.CleaningExecutions.Any(e => e.CompanyId == x.CompanyId && e.LocationId == x.Id &&
                e.CompletedAtUtc != null && e.Participants.Any(p => p.EmployeeUserId == actor.UserId && p.SignedAtUtc != null)));
        return q.Where(_ => false);
    }

    private Task<bool> HasSite(CleanCheckActor a, int companyId, int locationId, CancellationToken ct) =>
        Sites(a).AnyAsync(x => x.CompanyId == companyId && x.Id == locationId, ct);

    private IQueryable<ContractLocation> Covered(EvaluationPeriod period) =>
        db.ContractLocations.AsNoTracking().Where(x => (x.Contract.Status == ContractStatus.Active || x.Contract.ActualEndDate != null) &&
            (x.Contract.ActualEndDate == null || (x.Contract.ActualEndDate >= period.Start && x.Contract.ActualEndDate >= x.StartDate && x.Contract.ActualEndDate >= x.Contract.StartDate)) &&
            x.StartDate <= period.End && (x.EndDate == null || x.EndDate >= period.Start) &&
            x.Contract.StartDate <= period.End && (x.Contract.EndDate == null || x.Contract.EndDate >= period.Start) &&
            (x.EndDate == null || x.Contract.StartDate <= x.EndDate) &&
            (x.Contract.EndDate == null || x.StartDate <= x.Contract.EndDate));

    private IQueryable<SiteEvaluation> At(int companyId, int locationId) =>
        db.SiteEvaluations.Where(x => x.CompanyId == companyId && x.LocationId == locationId);

    private static readonly Expression<Func<SiteEvaluation, EvaluationDTO>> Details = x =>
        new(x.Id, x.Kind, x.PeriodStart, x.PeriodEnd, x.Stars, x.CleanlinessStars, x.ThoroughnessStars,
            x.ChecklistStars, x.Comment, x.SubmittedAtUtc, x.Publication, x.PublicComment, x.Revision);

    private static EvaluationDTO Describe(SiteEvaluation x) =>
        new(x.Id, x.Kind, x.PeriodStart, x.PeriodEnd, x.Stars, x.CleanlinessStars, x.ThoroughnessStars,
            x.ChecklistStars, x.Comment, x.SubmittedAtUtc, x.Publication, x.PublicComment, x.Revision);

    public async Task<WorkflowResult> ScheduleAsync(CleanCheckActor actor, EvaluationScheduleParams p, CancellationToken ct)
    {
        if (!(Admin(actor) || actor.Role == AppRoles.Customer) || !await IsCurrentActor(actor, ct)) return Forbidden();
        var today = Today;
        var period = EvaluationCalendar.Resolve(p.Kind, p.PeriodStart, today);
        if (period is null || !Page(p.PageNumber, p.PageSize)) return Invalid("Ungültiger abgeschlossener Bewertungszeitraum oder Seitengröße");
        var covered = Covered(period);
        var reviews = db.SiteEvaluations.AsNoTracking().Where(x => x.Kind == p.Kind && x.PeriodStart == period.Start);
        var sites = Sites(actor).Where(x => covered.Any(c => c.CompanyId == x.CompanyId && c.LocationId == x.Id));
        var total = await sites.CountAsync(ct);
        var canSubmit = actor.Role == AppRoles.Customer && period.CanSubmit(today);
        var overdue = period.IsOverdue(today);
        // Left join on the unique period key, no per-site queries.
        var q = from site in sites
                join review in reviews on new { site.CompanyId, LocationId = site.Id }
                    equals new { review.CompanyId, review.LocationId } into matches
                from review in matches.DefaultIfEmpty()
                orderby site.Company.Name, site.Name, site.Id
                select new EvaluationScheduleDTO(site.CompanyId, site.Company.Name, site.Id, site.Name,
                    p.Kind, period.Start, period.End, period.OpensOn, period.DueOn, period.Required,
                    review != null, canSubmit && review == null, overdue && review == null,
                    review == null ? null : (int?)review.Id);
        var items = await q.Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize).ToListAsync(ct);
        return Ok(ResultPage(p.PageNumber, p.PageSize, total, items));
    }

    public async Task<WorkflowResult> ListAsync(CleanCheckActor actor, int companyId, int locationId,
        EvaluationPageParams p, CancellationToken ct)
    {
        if (!await IsCurrentActor(actor, ct)) return Forbidden();
        if (!Page(p.PageNumber, p.PageSize)) return Invalid("Ungültige Seitengröße");
        if (!await HasSite(actor, companyId, locationId, ct)) return Missing();
        var q = At(companyId, locationId).AsNoTracking();
        if (actor.Role == AppRoles.Employee)
            q = q.Where(x => db.CleaningExecutions.Any(e => e.CompanyId == x.CompanyId && e.LocationId == x.LocationId &&
                e.WorkDate >= x.PeriodStart && e.WorkDate <= x.PeriodEnd && e.CompletedAtUtc != null &&
                e.Participants.Any(part => part.EmployeeUserId == actor.UserId && part.SignedAtUtc != null)));
        var total = await q.CountAsync(ct);
        var slice = q.OrderByDescending(x => x.PeriodStart).ThenByDescending(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize);
        if (actor.Role == AppRoles.Employee)
        {
            var employeeItems = await slice.Select(x => new EmployeeEvaluationDTO(x.Id, x.Kind, x.PeriodStart,
                x.PeriodEnd, x.Stars, x.CleanlinessStars, x.ThoroughnessStars, x.ChecklistStars, x.Comment)).ToListAsync(ct);
            return Ok(ResultPage(p.PageNumber, p.PageSize, total, employeeItems));
        }
        var items = await slice.Select(Details).ToListAsync(ct);
        return Ok(ResultPage(p.PageNumber, p.PageSize, total, items));
    }

    private static bool Stars(int? v) => v is >= 1 and <= 5;
    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static bool Valid(EvaluationWriteDTO d)
    {
        if (!Stars(d.Stars) || d.Comment?.Length > 2000 || d.PublicComment?.Length > 1000 ||
            (!d.ConsentToPublish && d.PublicComment is not null)) return false;
        return d.Kind switch
        {
            EvaluationKind.Weekly => d.CleanlinessStars is null && d.ThoroughnessStars is null &&
                d.ChecklistStars is null && !d.ConsentToPublish && d.PublicComment is null,
            EvaluationKind.Monthly => Stars(d.CleanlinessStars) && Stars(d.ThoroughnessStars) && Stars(d.ChecklistStars),
            _ => false
        };
    }

    public async Task<WorkflowResult> SubmitAsync(CleanCheckActor actor, int companyId, int locationId,
        EvaluationWriteDTO d, CancellationToken ct)
    {
        if (actor.Role != AppRoles.Customer) return Forbidden();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        SiteEvaluation? review = null;
        try
        {
            if (!await IsCurrentActor(actor, ct)) return Forbidden();
            if (!await HasSite(actor, companyId, locationId, ct)) return Missing();
            if (!Valid(d) || d.Kind is null || d.PeriodStart is null) return Invalid("Bewertungspunkte, Zeitraum oder Veröffentlichung ungültig");
            var today = Today;
            var period = EvaluationCalendar.Resolve(d.Kind.Value, d.PeriodStart, today);
            if (period is null) return Invalid("Nur abgeschlossene Kalenderwochen oder Kalendermonate bewerten");
            if (!period.CanSubmit(today)) return Conflict("Bewertungsfrist abgelaufen");
            if (!await Covered(period).AnyAsync(x => x.CompanyId == companyId && x.LocationId == locationId, ct))
                return Conflict("Kein gültiger Vertrag im Bewertungszeitraum");
            if (await At(companyId, locationId).AnyAsync(x => x.Kind == d.Kind && x.PeriodStart == period.Start, ct))
                return Conflict("Dieser Standort wurde für den Zeitraum bereits bewertet");
            review = new SiteEvaluation
            {
                CompanyId = companyId, LocationId = locationId, CustomerUserId = actor.UserId, Kind = d.Kind.Value,
                PeriodStart = period.Start, PeriodEnd = period.End, Stars = d.Stars,
                CleanlinessStars = d.CleanlinessStars, ThoroughnessStars = d.ThoroughnessStars, ChecklistStars = d.ChecklistStars,
                Comment = Trim(d.Comment), PublicComment = d.ConsentToPublish ? Trim(d.PublicComment) : null,
                Publication = d.ConsentToPublish ? ReviewPublication.Pending : ReviewPublication.Private, SubmittedAtUtc = Now
            };
            db.SiteEvaluations.Add(review);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(201, Describe(review));
        }
        catch (Exception ex) when (WriteConflict(ex))
        {
            if (review is not null) db.Entry(review).State = EntityState.Detached;
            return Conflict("Bewertung bereits vorhanden oder gleichzeitig geändert");
        }
    }

    public async Task<WorkflowResult> PublicationAsync(CleanCheckActor actor, int companyId, int locationId,
        int evaluationId, EvaluationPublicationDTO d, CancellationToken ct)
    {
        if (!(Admin(actor) || actor.Role == AppRoles.Customer)) return Forbidden();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        SiteEvaluation? review = null;
        try
        {
            if (!await IsCurrentActor(actor, ct)) return Forbidden();
            if (d.Publish is null || d.Revision < 1) return Invalid("Revision und Veröffentlichungsentscheidung erforderlich");
            if (d.Publish.Value && !Admin(actor)) return Forbidden();
            // The author may withdraw consent even after their location grant was revoked.
            // Permission for publication still requires an active location.
            if (d.Publish.Value && !await HasSite(actor, companyId, locationId, ct)) return Missing();
            review = await At(companyId, locationId).SingleOrDefaultAsync(x => x.Id == evaluationId, ct);
            if (review is null || (!Admin(actor) && review.CustomerUserId != actor.UserId)) return Missing();
            if (review.Revision != d.Revision) return Conflict("Veraltete Revision");
            if (d.Publish.Value)
            {
                if (review.Publication != ReviewPublication.Pending || review.CustomerUserId is null)
                    return Conflict("Keine gültige Einwilligung zur Veröffentlichung");
                review.Publication = ReviewPublication.Published;
                review.PublishedAtUtc = Now;
            }
            else
            {
                if (review.Publication is not (ReviewPublication.Pending or ReviewPublication.Published))
                    return Conflict("Keine öffentliche Bewertung vorhanden");
                review.Publication = ReviewPublication.Hidden;
                review.PublishedAtUtc = null;
                review.PublicComment = null;
            }
            review.Revision++;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Ok(Describe(review));
        }
        catch (Exception ex) when (WriteConflict(ex))
        {
            if (review is not null) db.Entry(review).State = EntityState.Detached;
            return Conflict("Bewertung wurde gleichzeitig geändert");
        }
    }

    public async Task<WorkflowResult> PublicAsync(EvaluationPageParams p, CancellationToken ct)
    {
        if (!Page(p.PageNumber, p.PageSize)) return Invalid("Ungültige Seitengröße");
        var q = db.SiteEvaluations.AsNoTracking().Where(x => x.Publication == ReviewPublication.Published &&
            x.CustomerUserId != null);
        // One aggregate and one bounded page. No identities, site names, private text,
        // per-site selectors, or customer/employee information in this anonymous API.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var aggregate = await q.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Average = g.Average(x => (decimal)x.Stars) })
            .SingleOrDefaultAsync(ct);
        var items = await q.OrderByDescending(x => x.PublishedAtUtc).ThenByDescending(x => x.Id)
            .Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)
            .Select(x => new PublicReviewDTO(x.PeriodStart, x.Stars, x.PublicComment)).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { pageNumber = p.PageNumber, pageSize = p.PageSize, totalCount = aggregate?.Count ?? 0,
            averageStars = aggregate is null ? (decimal?)null : Math.Round(aggregate.Average, 2), data = items });
    }

    private static bool WriteConflict(Exception ex)
    {
        var pg = ex as PostgresException ?? ex.InnerException as PostgresException;
        return ex is DbUpdateConcurrencyException || pg?.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected ||
            (pg?.SqlState == PostgresErrorCodes.UniqueViolation && pg.ConstraintName == "IX_SiteEvaluations_Site_Period") ||
            (pg?.SqlState == PostgresErrorCodes.ForeignKeyViolation && pg.ConstraintName is "FK_SiteEvaluations_Customer" or "FK_SiteEvaluations_Location");
    }
}
