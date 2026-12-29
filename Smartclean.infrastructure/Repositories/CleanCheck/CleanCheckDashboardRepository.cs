using Microsoft.EntityFrameworkCore;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class CleanCheckDashboardRepository(AppDbContext db, TimeProvider clock) : ICleanCheckDashboard
{
    private static bool Admin(CleanCheckActor a)=>a.Role is AppRoles.Admin or AppRoles.SuperAdmin;
    private static bool Page(int number,int size)=>number is >=1 and <=10000 && size is >=1 and <=50;
    private static WorkflowResult Ok(object data)=>new(200,data);
    private static WorkflowResult Invalid()=>new(400,Message:"Ungültiger Filter oder Zeitraum");
    private static WorkflowResult Forbidden()=>new(403,Message:"Zugriff verweigert");
    private static WorkflowResult Missing()=>new(404,Message:"Unternehmen oder Standort nicht gefunden");

    private Task<bool> Current(CleanCheckActor a,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(a.UserId)||a.Role is not(AppRoles.Admin or AppRoles.SuperAdmin or AppRoles.Customer or AppRoles.Employee))
            return Task.FromResult(false);
        var now=clock.GetUtcNow();
        return db.Users.AsNoTracking().AnyAsync(u=>u.Id==a.UserId && u.IsApproved && u.EmailConfirmed &&
            u.PasswordHash!=null && u.PasswordHash!="" && (!u.LockoutEnabled || u.LockoutEnd==null || u.LockoutEnd<=now) &&
            db.UserRoles.Any(ur=>ur.UserId==u.Id && db.Roles.Any(r=>r.Id==ur.RoleId && r.Name==a.Role)),ct);
    }

    private IQueryable<CleaningLocation> Sites(CleanCheckActor a,DateOnly today)
    {
        var q=db.CleaningLocations.AsNoTracking().Where(x=>x.IsActive && x.Company.IsActive);
        if(Admin(a)) return q;
        if(a.Role==AppRoles.Customer) return q.Where(x=>db.CustomerLocationAccesses.Any(r=>r.CompanyId==x.CompanyId &&
            r.LocationId==x.Id && r.CompanyCustomer.CustomerUserId==a.UserId));
        return q.Where(x=>db.EmployeeLocationAssignments.Any(r=>r.CompanyId==x.CompanyId && r.LocationId==x.Id &&
            r.EmployeeUserId==a.UserId && r.StartDate<=today && (r.EndDate==null || r.EndDate>=today)));
    }

    public async Task<WorkflowResult> DashboardAsync(CleanCheckActor a,DashboardParams p,CancellationToken ct)
    {
        if(!await Current(a,ct)) return Forbidden();
        if(!Page(p.PageNumber,p.PageSize)||p.CompanyId is <=0) return Invalid();
        var today=EvaluationCalendar.Today(clock);
        var sites=Sites(a,today);
        if(p.CompanyId.HasValue)
        {
            sites=sites.Where(x=>x.CompanyId==p.CompanyId);
            // Do not distinguish a foreign company from a missing resource.
            if(Admin(a))
            {
                if(!await db.Companies.AnyAsync(x=>x.Id==p.CompanyId,ct))return Missing();
            }
            else if(!await sites.AnyAsync(ct)) return Missing();
        }
        var siteIds=sites.Select(x=>x.Id);
        var runs=db.CleaningExecutions.AsNoTracking().Where(x=>siteIds.Contains(x.LocationId) && x.WorkDate==today);
        var complaints=db.CleaningComplaints.AsNoTracking().Where(x=>siteIds.Contains(x.LocationId) &&
            x.Status!=ComplaintStatus.Resolved && x.Status!=ComplaintStatus.Closed);
        var reviews=db.SiteEvaluations.AsNoTracking().Where(x=>siteIds.Contains(x.LocationId) && x.Kind==EvaluationKind.Monthly);
        if(a.Role==AppRoles.Employee)
        {
            complaints=complaints.Where(x=>x.AssignedEmployeeUserId==a.UserId);
            reviews=reviews.Where(x=>db.CleaningExecutions.Any(e=>e.CompanyId==x.CompanyId && e.LocationId==x.LocationId &&
                e.CompletedAtUtc!=null && e.WorkDate>=x.PeriodStart && e.WorkDate<=x.PeriodEnd &&
                e.Participants.Any(r=>r.EmployeeUserId==a.UserId && r.SignedAtUtc!=null)));
        }
        var notifications=db.CleanCheckNotifications.AsNoTracking().Where(x=>x.RecipientUserId==a.UserId &&
            x.RecipientRole==a.Role && x.ReadAtUtc==null);
        if(p.CompanyId.HasValue) notifications=notifications.Where(x=>x.CompanyId==p.CompanyId);
        if(a.Role==AppRoles.Customer) notifications=notifications.Where(x=>siteIds.Contains(x.LocationId));

        // SQL projections and set aggregates. The number of queries is fixed
        // regardless of the number of sites or the chosen page size.
        var total=await sites.CountAsync(ct);
        var companyCount=await sites.Select(x=>x.CompanyId).Distinct().CountAsync(ct);
        var completedToday=await runs.CountAsync(x=>x.CompletedAtUtc!=null,ct);
        var openComplaints=await complaints.CountAsync(ct);
        var unread=await notifications.CountAsync(ct);
        var rows=await sites.OrderBy(x=>x.Company.Name).ThenBy(x=>x.Name).ThenBy(x=>x.Id)
            .Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize)
            .Select(x=>new {
                x.CompanyId,CompanyName=x.Company.Name,LocationId=x.Id,LocationName=x.Name,
                HasActiveContract=db.ContractLocations.Any(l=>l.CompanyId==x.CompanyId && l.LocationId==x.Id &&
                    l.Contract.Status==ContractStatus.Active && l.Contract.StartDate<=today && (l.Contract.EndDate==null || l.Contract.EndDate>=today) &&
                    l.StartDate<=today && (l.EndDate==null || l.EndDate>=today)),
                PlanId=db.CleaningPlans.Where(q=>q.CompanyId==x.CompanyId && q.LocationId==x.Id && q.ApprovedAtUtc!=null && q.EffectiveFrom<=today)
                    .OrderByDescending(q=>q.EffectiveFrom).ThenByDescending(q=>q.Version).Select(q=>(int?)q.Id).FirstOrDefault(),
                ExecutionId=runs.Where(r=>r.LocationId==x.Id).Select(r=>(int?)r.Id).FirstOrDefault(),
                CompletedAtUtc=runs.Where(r=>r.LocationId==x.Id).Select(r=>r.CompletedAtUtc).FirstOrDefault(),
                CompletedOnTime=runs.Where(r=>r.LocationId==x.Id).Select(r=>r.CompletedOnTime).FirstOrDefault(),
                OpenComplaints=complaints.Count(q=>q.LocationId==x.Id),
                LatestMonthlyStars=reviews.Where(q=>q.LocationId==x.Id).OrderByDescending(q=>q.PeriodStart).Select(q=>(int?)q.Stars).FirstOrDefault(),
                LatestMonthlyPeriod=reviews.Where(q=>q.LocationId==x.Id).OrderByDescending(q=>q.PeriodStart).Select(q=>(DateOnly?)q.PeriodStart).FirstOrDefault()
            }).ToListAsync(ct);
        // Keep finance fields entirely absent from non-admin responses.
        if(!Admin(a)) return Ok(new{date=today,companyCount,completedToday,openComplaints,unreadNotifications=unread,
            pageNumber=p.PageNumber,pageSize=p.PageSize,totalCount=total,data=rows});

        var month=new DateOnly(today.Year,today.Month,1).AddMonths(-1);
        var finances=db.ContractLocationMonths.AsNoTracking().Where(x=>x.ContractMonth.Status==ContractMonthStatus.Closed && x.ContractMonth.Month==month);
        if(p.CompanyId.HasValue) finances=finances.Where(x=>x.ContractLocation.CompanyId==p.CompanyId);
        var financial=await finances.GroupBy(_=>1).Select(g=>new{
            ClosedLocationPeriods=g.Count(),RevenueNet=g.Sum(x=>x.RevenueNet),
            Costs=g.Sum(x=>x.EmployeeCosts+x.EmployerCosts+x.MaterialCosts+x.TransportCosts+x.OtherAllocatedCosts)
        }).SingleOrDefaultAsync(ct);
        var assignments=db.EmployeeLocationAssignments.Where(x=>siteIds.Contains(x.LocationId) && x.StartDate<=today &&
            (x.EndDate==null || x.EndDate>=today));
        var activeEmployees=await assignments.Select(x=>x.EmployeeUserId).Distinct().CountAsync(ct);
        var activeContracts=await db.ContractLocations.Where(l=>siteIds.Contains(l.LocationId) && l.Contract.Status==ContractStatus.Active &&
            l.Contract.StartDate<=today && (l.Contract.EndDate==null || l.Contract.EndDate>=today) &&
            l.StartDate<=today && (l.EndDate==null || l.EndDate>=today)).Select(l=>l.ContractId).Distinct().CountAsync(ct);
        return Ok(new{date=today,companyCount,completedToday,openComplaints,unreadNotifications=unread,activeEmployees,activeContracts,
            finance=new{month,closedLocationPeriods=financial?.ClosedLocationPeriods??0,revenueNet=financial?.RevenueNet??0m,
                costs=financial?.Costs??0m,profitBeforeTaxAndBonus=(financial?.RevenueNet??0m)-(financial?.Costs??0m)},
            pageNumber=p.PageNumber,pageSize=p.PageSize,totalCount=total,data=rows});
    }

    private static DateTime Midnight(DateOnly day)=>TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue),TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

    public async Task<WorkflowResult> HistoryAsync(CleanCheckActor a,int companyId,AuditHistoryParams p,CancellationToken ct)
    {
        if(!Admin(a)||!await Current(a,ct)) return Forbidden();
        if(!Page(p.PageNumber,p.PageSize)||p.LocationId is <=0) return Invalid();
        var today=EvaluationCalendar.Today(clock);
        var to=p.ToDate??today;
        if(to<new DateOnly(2000,1,1) || to>today || to==DateOnly.MaxValue) return Invalid();
        var from=p.FromDate??to.AddDays(-29);
        if(from<new DateOnly(2000,1,1)||from>to||to.DayNumber-from.DayNumber>365) return Invalid();
        if(!await db.Companies.AnyAsync(x=>x.Id==companyId,ct)) return Missing();
        if(p.LocationId.HasValue && !await db.CleaningLocations.AnyAsync(x=>x.CompanyId==companyId && x.Id==p.LocationId,ct)) return Missing();
        var start=Midnight(from); var end=Midnight(to.AddDays(1));
        var l=p.LocationId;
        // Project documented historical events, not a reconstruction of edits
        // that were never logged. Filter at source before UNION ALL.
        var plans=db.CleaningPlans.AsNoTracking().Where(x=>x.CompanyId==companyId && (!l.HasValue||x.LocationId==l));
        var runs=db.CleaningExecutions.AsNoTracking().Where(x=>x.CompanyId==companyId && (!l.HasValue||x.LocationId==l));
        var reviews=db.SiteEvaluations.AsNoTracking().Where(x=>x.CompanyId==companyId && (!l.HasValue||x.LocationId==l));
        var complaints=db.ComplaintEvents.AsNoTracking().Where(x=>x.Complaint.CompanyId==companyId && (!l.HasValue||x.Complaint.LocationId==l));
        var inspections=db.OfficeInspections.AsNoTracking().Where(x=>x.CompanyId==companyId && (!l.HasValue||x.LocationId==l));
        var reports=db.SiteMonthlyReports.AsNoTracking().Where(x=>x.CompanyId==companyId && (!l.HasValue||x.LocationId==l));
        var bonuses=db.MonthlyBonuses.AsNoTracking().Where(x=>x.Report.CompanyId==companyId && (!l.HasValue||x.Report.LocationId==l));
        var finances=db.ContractMonths.AsNoTracking().Where(x=>x.Contract.CompanyId==companyId && !l.HasValue);
        // Stable ordering, including a tie breaker when events have identical timestamps.
        var events=plans.Where(x=>x.CreatedAtUtc>=start && x.CreatedAtUtc<end)
            .Select(x=>new{AtUtc=x.CreatedAtUtc,Type="Reinigungsplan erstellt",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.CreatedByUserId,State=(int?)null})
            .Concat(plans.Where(x=>x.ApprovedAtUtc>=start && x.ApprovedAtUtc<end)
                .Select(x=>new{AtUtc=x.ApprovedAtUtc!.Value,Type="Reinigungsplan genehmigt",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.ApprovedByUserId,State=(int?)null}))
            .Concat(runs.Where(x=>x.StartedAtUtc>=start && x.StartedAtUtc<end)
                .Select(x=>new{AtUtc=x.StartedAtUtc,Type="Reinigung begonnen",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=(string?)null,State=(int?)null}))
            .Concat(runs.Where(x=>x.CompletedAtUtc>=start && x.CompletedAtUtc<end)
                .Select(x=>new{AtUtc=x.CompletedAtUtc!.Value,Type="Reinigung abgeschlossen",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=(string?)null,State=(int?)null}))
            .Concat(db.CleaningExecutionParticipants.AsNoTracking().Where(x=>runs.Any(r=>r.Id==x.ExecutionId) && x.SignedAtUtc>=start && x.SignedAtUtc<end)
                .Select(x=>new{AtUtc=x.SignedAtUtc!.Value,Type="Reinigung bestätigt",LocationId=(int?)x.Execution.LocationId,EntityId=x.ExecutionId,EventId=x.Id,Actor=x.EmployeeUserId,State=(int?)null}))
            .Concat(db.CleaningExecutionParticipants.AsNoTracking().Where(x=>runs.Any(r=>r.Id==x.ExecutionId) && x.ExcusedAtUtc>=start && x.ExcusedAtUtc<end)
                .Select(x=>new{AtUtc=x.ExcusedAtUtc!.Value,Type="Teilnahme entschuldigt",LocationId=(int?)x.Execution.LocationId,EntityId=x.ExecutionId,EventId=x.Id,Actor=x.ExcusedByUserId,State=(int?)null}))
            .Concat(reviews.Where(x=>x.SubmittedAtUtc>=start && x.SubmittedAtUtc<end)
                .Select(x=>new{AtUtc=x.SubmittedAtUtc,Type="Bewertung abgegeben",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.CustomerUserId,State=(int?)x.Kind}))
            .Concat(complaints.Where(x=>x.CreatedAtUtc>=start && x.CreatedAtUtc<end)
                .Select(x=>new{AtUtc=x.CreatedAtUtc,Type="Reklamationsereignis",LocationId=(int?)x.Complaint.LocationId,EntityId=x.ComplaintId,EventId=x.Id,Actor=x.ActorUserId,State=(int?)x.Status}))
            .Concat(inspections.Where(x=>x.InspectedAtUtc>=start && x.InspectedAtUtc<end)
                .Select(x=>new{AtUtc=x.InspectedAtUtc,Type="Büro-Zustandsprüfung",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.InspectorUserId,State=(int?)null}))
            .Concat(finances.Where(x=>x.ClosedAtUtc>=start && x.ClosedAtUtc<end)
                .Select(x=>new{AtUtc=x.ClosedAtUtc!.Value,Type="Finanzmonat geschlossen",LocationId=(int?)null,EntityId=x.Id,EventId=x.Id,Actor=x.ClosedByUserId,State=(int?)null}))
            .Concat(reports.Where(x=>x.CreatedAtUtc>=start && x.CreatedAtUtc<end)
                .Select(x=>new{AtUtc=x.CreatedAtUtc,Type="Monatsbericht archiviert",LocationId=(int?)x.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.CreatedByUserId,State=(int?)null}))
            .Concat(bonuses.Where(x=>x.CreatedAtUtc>=start && x.CreatedAtUtc<end)
                .Select(x=>new{AtUtc=x.CreatedAtUtc,Type="Prämie berechnet",LocationId=(int?)x.Report.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.CreatedByUserId,State=(int?)null}))
            .Concat(bonuses.Where(x=>x.ApprovedAtUtc>=start && x.ApprovedAtUtc<end)
                .Select(x=>new{AtUtc=x.ApprovedAtUtc!.Value,Type="Prämie genehmigt",LocationId=(int?)x.Report.LocationId,EntityId=x.Id,EventId=x.Id,Actor=x.ApprovedByUserId,State=(int?)null}));
        var total=await events.CountAsync(ct);
        var data=await events.OrderByDescending(x=>x.AtUtc).ThenBy(x=>x.Type).ThenByDescending(x=>x.EventId)
            .Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize).ToListAsync(ct);
        return Ok(new{companyId,fromDate=from,toDate=to,pageNumber=p.PageNumber,pageSize=p.PageSize,totalCount=total,data});
    }
}
