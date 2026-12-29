using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Application.Services.CleanCheck;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Enums;
using Smartclean.infrastructure.Data;
using System.Data;
using System.Text.Json;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

public sealed class MonthlyOperationsRepository(AppDbContext db,TimeProvider clock,IEvaluationWorkflow evaluations)
    : IMonthlyOperations,IReportMailSource
{
    private DateOnly Today => EvaluationCalendar.Today(clock);
    private DateTime Now { get { var n=clock.GetUtcNow().UtcDateTime; return new(n.Ticks - n.Ticks % 10,DateTimeKind.Utc); } }
    private static bool Admin(CleanCheckActor a) => a.Role is AppRoles.Admin or AppRoles.SuperAdmin;
    private static WorkflowResult Ok(object data) => new(200,data);
    private static WorkflowResult Fail(int status,string text) => new(status,Message:text);
    private static WorkflowResult Forbidden() => Fail(403,"Zugriff verweigert");
    private static WorkflowResult Missing() => Fail(404,"Datensatz nicht gefunden");
    private static WorkflowResult Conflict(string message="Gleichzeitige Änderung erkannt") => Fail(409,message);
    private static bool Page(EvaluationPageParams p) => p.PageNumber is >=1 and <=10000 && p.PageSize is >=1 and <=50;
    private static object ResultPage<T>(EvaluationPageParams p,int total,IReadOnlyList<T> rows) =>
        new { pageNumber=p.PageNumber,pageSize=p.PageSize,totalCount=total,data=rows };

    private Task<bool> Current(CleanCheckActor a,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(a.UserId) || a.Role is not (AppRoles.Admin or AppRoles.SuperAdmin or AppRoles.Customer or AppRoles.Employee))
            return Task.FromResult(false);
        var now=clock.GetUtcNow();
        return db.Users.AnyAsync(u=>u.Id==a.UserId && u.IsApproved && u.EmailConfirmed && u.PasswordHash!=null && u.PasswordHash!="" &&
            (!u.LockoutEnabled || u.LockoutEnd==null || u.LockoutEnd<=now) &&
            db.UserRoles.Any(ur=>ur.UserId==u.Id && db.Roles.Any(r=>r.Id==ur.RoleId && r.Name==a.Role)),ct);
    }
    private IQueryable<CleaningLocation> Sites(CleanCheckActor a)
    {
        var q=db.CleaningLocations.AsQueryable();
        if(Admin(a)) return q;
        if(a.Role==AppRoles.Customer) return q.Where(x=>db.CustomerLocationAccesses.Any(r=>r.CompanyId==x.CompanyId &&
            r.LocationId==x.Id && r.CompanyCustomer.CustomerUserId==a.UserId));
        return q.Where(_=>false);
    }
    private IQueryable<SiteMonthlyReport> Reports(CleanCheckActor a,int c) => db.SiteMonthlyReports.Where(x=>x.CompanyId==c &&
        Sites(a).Any(s=>s.Id==x.LocationId && s.CompanyId==x.CompanyId));
    private static bool ConflictException(Exception ex)
    {
        for(Exception? e=ex;e!=null;e=e.InnerException)
            if(e is DbUpdateConcurrencyException || e is PostgresException pg && pg.SqlState is
                PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation) return true;
        return false;
    }
    private async Task<WorkflowResult> Write(Func<Task<WorkflowResult>> action,CancellationToken ct)
    {
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var result=await action();
            if(result.StatusCode is >=200 and <300) await tx.CommitAsync(ct);
            return result;
        }
        catch(Exception ex) when(ConflictException(ex))
        { db.ChangeTracker.Clear(); return Conflict(); }
    }

    private sealed record DateRange(DateOnly Start,DateOnly End);
    private static DateOnly Max(DateOnly a,DateOnly b)=>a>b?a:b;
    private static DateOnly Min(DateOnly a,DateOnly b)=>a<b?a:b;
    private async Task<List<DateRange>> Coverage(int c,int l,DateOnly month,CancellationToken ct)
    {
        var end=month.AddMonths(1).AddDays(-1);
        var q=await db.ContractLocations.AsNoTracking().Where(x=>x.CompanyId==c && x.LocationId==l &&
            (x.Contract.Status==ContractStatus.Active || x.Contract.ActualEndDate!=null) && x.StartDate<=end && (x.EndDate==null || x.EndDate>=month) &&
            x.Contract.StartDate<=end && (x.Contract.EndDate==null || x.Contract.EndDate>=month))
            .Select(x=>new { x.StartDate,x.EndDate,ContractStart=x.Contract.StartDate,ContractEnd=x.Contract.EndDate,ActualEnd=x.Contract.ActualEndDate }).ToListAsync(ct);
        return q.Select(x=>new DateRange(Max(month,Max(x.StartDate,x.ContractStart)),Min(end,Min(x.EndDate??end,Min(x.ContractEnd??end,x.ActualEnd??end)))))
            .Where(x=>x.Start<=x.End).ToList();
    }

    // At most two plan queries plus one bounded set of executions; no per-day DB reads.
    private async Task<List<BonusDay>> Days(int c,int l,DateOnly month,IReadOnlyList<DateRange> coverage,CancellationToken ct)
    {
        var end=month.AddMonths(1);
        var plans=db.CleaningPlans.AsNoTracking().Where(x=>x.CompanyId==c && x.LocationId==l && x.ApprovedAtUtc!=null && x.EffectiveFrom!=null);
        var previous=await plans.Where(x=>x.EffectiveFrom<month).OrderByDescending(x=>x.EffectiveFrom).Include(x=>x.Items).FirstOrDefaultAsync(ct);
        var current=await plans.Where(x=>x.EffectiveFrom>=month && x.EffectiveFrom<end).Include(x=>x.Items).ToListAsync(ct);
        if(previous!=null) current.Add(previous);
        var runs=await db.CleaningExecutions.AsNoTracking().Where(x=>x.CompanyId==c && x.LocationId==l && x.WorkDate>=month && x.WorkDate<end)
            .Select(x=>new {x.WorkDate,x.PlanId,x.CompletedAtUtc,x.CompletedOnTime,
                Checked=x.Checks.Count(i=>i.CheckedAtUtc!=null),
                Participants=x.Participants.Where(p=>p.SignedAtUtc!=null).OrderBy(p=>p.Id).Select(p=>p.Id).ToArray()}).ToListAsync(ct);
        var byDate=runs.ToDictionary(x=>x.WorkDate);
        var days=new List<BonusDay>();
        for(var date=month;date<end;date=date.AddDays(1))
        {
            if(!coverage.Any(x=>x.Start<=date && x.End>=date)) continue;
            var plan=current.Where(x=>x.EffectiveFrom<=date).OrderByDescending(x=>x.EffectiveFrom).ThenByDescending(x=>x.Version).FirstOrDefault();
            if(plan is null) continue;
            var tasks=plan.Items.Count(x=>CleaningSchedule.IsDue(plan.WorkdayMask,x.Frequency,x.Day,date));
            if(tasks==0) continue;
            byDate.TryGetValue(date,out var run);
            var valid=run!=null && run.PlanId==plan.Id;
            days.Add(new(date,tasks,valid?Math.Min(tasks,run!.Checked):0,
                valid && run!.CompletedAtUtc!=null && run.Checked==tasks && run.Participants.Length>0,
                plan.Deadline!=null,valid && run!.CompletedOnTime==true,valid?run!.Participants:[]));
        }
        return days;
    }

    public async Task<WorkflowResult> ReportsAsync(CleanCheckActor a,int c,EvaluationPageParams p,CancellationToken ct)
    {
        if(!(Admin(a)||a.Role==AppRoles.Customer)||!await Current(a,ct)) return Forbidden();
        if(!Page(p)) return Fail(400,"Ungültige Seitengröße");
        if(!await Sites(a).AnyAsync(s=>s.CompanyId==c,ct)) return Missing();
        var q=Reports(a,c).AsNoTracking();
        var total=await q.CountAsync(ct);
        var rows=await q.OrderByDescending(x=>x.Month).ThenBy(x=>x.LocationId).ThenBy(x=>x.Id)
            .Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize)
            .Select(x=>new ReportHeader(x.Id,x.CompanyId,x.LocationId,x.Month,x.CreatedAtUtc)).ToListAsync(ct);
        return Ok(ResultPage(p,total,rows));
    }

    public async Task<WorkflowResult> ReportAsync(CleanCheckActor a,int c,int id,bool pdf,CancellationToken ct)
    {
        if(!(Admin(a)||a.Role==AppRoles.Customer)||!await Current(a,ct)) return Forbidden();
        var q=Reports(a,c).AsNoTracking().Where(x=>x.Id==id);
        if(pdf)
        {
            var bytes=await q.Select(x=>x.Pdf).SingleOrDefaultAsync(ct);
            return bytes==null?Missing():Ok(bytes);
        }
        var report=await q.Select(x=>new{x.Id,x.CompanyId,x.LocationId,x.Month,x.CreatedAtUtc,x.SnapshotJson}).SingleOrDefaultAsync(ct);
        return report==null?Missing():Ok(new {report.Id,report.CompanyId,report.LocationId,report.Month,report.CreatedAtUtc,
            report=JsonSerializer.Deserialize<MonthReportSnapshot>(report.SnapshotJson)});
    }

    private static DateTime GermanMidnight(DateOnly day)=>TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue),TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

    public Task<WorkflowResult> CreateReportAsync(CleanCheckActor a,int c,int l,ReportMonthDTO d,CancellationToken ct)=>Write(async()=>
    {
        if(!Admin(a)||!await Current(a,ct)) return Forbidden();
        if(EvaluationCalendar.Resolve(EvaluationKind.Monthly,d.Month,Today)==null || d.Month is null)
            return Fail(400,"Abgeschlossener Monat erforderlich");
        var month=d.Month.Value;
        var site=await Sites(a).Where(x=>x.CompanyId==c && x.Id==l).Select(x=>new{x.Name,Company=x.Company.Name}).SingleOrDefaultAsync(ct);
        if(site==null) return Missing();
        if(await db.SiteMonthlyReports.AnyAsync(x=>x.CompanyId==c && x.LocationId==l && x.Month==month,ct)) return Conflict("Monatsbericht bereits archiviert");
        var coverage=await Coverage(c,l,month,ct);
        if(coverage.Count==0) return Conflict("Kein Vertrag im Berichtsmonat");
        var eval=await db.SiteEvaluations.AsNoTracking().SingleOrDefaultAsync(x=>x.CompanyId==c && x.LocationId==l && x.Kind==EvaluationKind.Monthly && x.PeriodStart==month,ct);
        if(eval==null) return Conflict("Pflicht-Monatsbewertung fehlt");
        var end=month.AddMonths(1);
        // A recoverable, fully checked run with a genuine signer must not be
        // irreversibly archived while another participant still needs resolution.
        if (await db.CleaningExecutions.AnyAsync(e => e.CompanyId == c && e.LocationId == l &&
            e.WorkDate >= month && e.WorkDate < end && e.CompletedAtUtc == null &&
            e.Checks.Any() && e.Checks.All(check => check.CheckedAtUtc != null) &&
            e.Participants.Any(p => p.SignedAtUtc != null) &&
            e.Participants.Any(p => p.SignedAtUtc == null && p.ExcusedAtUtc == null), ct))
            return Conflict("Offene Mitarbeiterbestätigungen vor Archivierung klären");
        var previous=await db.SiteEvaluations.Where(x=>x.CompanyId==c && x.LocationId==l && x.Kind==EvaluationKind.Monthly && x.PeriodStart==month.AddMonths(-1))
            .Select(x=>(int?)x.Stars).SingleOrDefaultAsync(ct);
        var days=await Days(c,l,month,coverage,ct);
        var startUtc=GermanMidnight(month);var endUtc=GermanMidnight(end);var now=Now;
        var complaints=await db.CleaningComplaints.AsNoTracking().Where(x=>x.CompanyId==c && x.LocationId==l && x.CreatedAtUtc>=startUtc && x.CreatedAtUtc<endUtc)
            .OrderBy(x=>x.CreatedAtUtc).Select(x=>new ReportComplaintSummary(x.Category,x.Title,x.Status,x.RequiresVisit,x.VisitCompletedAtUtc!=null,
                (x.FirstResponseAtUtc??now)>x.ResponseDueAtUtc,x.ResolvedAtUtc)).ToListAsync(ct);
        var office=await db.OfficeInspectionItems.AsNoTracking().Where(x=>x.Inspection.CompanyId==c && x.Inspection.LocationId==l && x.Inspection.Month==month)
            .OrderBy(x=>x.Area).Select(x=>new ReportOfficeSummary(x.Area,x.Condition,x.Observation,x.Recommendation)).ToListAsync(ct);
        var weekly=await db.SiteEvaluations.Where(x=>x.CompanyId==c && x.LocationId==l && x.Kind==EvaluationKind.Weekly && x.PeriodEnd>=month && x.PeriodEnd<end)
            .OrderBy(x=>x.PeriodStart).Select(x=>new ReportWeeklyScore(x.PeriodStart,x.Stars)).ToListAsync(ct);
        var snap=new MonthReportSnapshot(site.Company,site.Name,month,eval.Stars,eval.CleanlinessStars,eval.ThoroughnessStars,eval.ChecklistStars,eval.Comment,previous,
            days.Count,days.Count(x=>x.Completed),days.Sum(x=>x.Tasks),days.Sum(x=>x.Checked),days.Count(x=>x.HasDeadline),
            days.Count(x=>x.HasDeadline && x.Completed && x.OnTime),complaints,office,weekly);
        var pdf=MonthlyReportPdf.Render(ReportLines(snap));
        if(pdf.Length>5000000) return Conflict("Bericht überschreitet das Größenlimit");
        var report=new SiteMonthlyReport{CompanyId=c,LocationId=l,Month=month,SnapshotJson=JsonSerializer.Serialize(snap),Pdf=pdf,CreatedAtUtc=now,CreatedByUserId=a.UserId};
        db.SiteMonthlyReports.Add(report);
        await db.SaveChangesAsync(ct);
        await NotificationFanout.Customers(db,c,l,$"report:{report.Id}","Ihr Monatsbericht steht im Programm bereit.",now,ct);

        var subscriptions=await db.ReportEmailPreferences.Where(x=>x.Enabled && x.CompanyCustomer.CompanyId==c &&
            db.CustomerLocationAccesses.Any(s=>s.CompanyCustomerId==x.CompanyCustomerId && s.CompanyId==c && s.LocationId==l))
            .Select(x=>new{x.CompanyCustomerId,x.CompanyCustomer.CustomerUserId}).ToListAsync(ct);
        foreach(var sub in subscriptions)
        {
            var job=new EmailJob{Type=EmailJobType.MonthlyReport,UserId=sub.CustomerUserId,CreatedAtUtc=now,NextAttemptAtUtc=now};
            db.EmailJobs.Add(job);
            db.ReportEmailDeliveries.Add(new(){ReportId=report.Id,CompanyCustomerId=sub.CompanyCustomerId,JobId=job.Id});
        }
        await db.SaveChangesAsync(ct);
        return new WorkflowResult(201,new ReportHeader(report.Id,c,l,month,now));
    },ct);

    private static IEnumerable<string> ReportLines(MonthReportSnapshot s)
    {
        yield return "SMARTCLEAN | MONATSBERICHT";
        yield return s.CompanyName+" - "+s.LocationName;
        yield return $"Berichtsmonat: {s.Month:MM.yyyy}";
        yield return "";
        yield return $"Kundenbewertung: {s.Stars}/5; Sauberkeit: {s.CleanlinessStars}/5; Gründlichkeit: {s.ThoroughnessStars}/5; Checkliste: {s.ChecklistStars}/5";
        yield return s.PreviousStars.HasValue?$"Vormonat: {s.PreviousStars}/5; Veränderung: {s.Stars-s.PreviousStars.Value:+0;-0;0}":"Kein Vergleichsmonat vorhanden.";
        if(s.Comment!=null) yield return "Kommentar: "+s.Comment;
        yield return $"Reinigungstage vereinbart/abgeschlossen: {s.ScheduledDays}/{s.CompletedDays}";
        if(s.ScheduledDays==0) yield return "Keine genehmigten fälligen Reinigungsaufgaben im Berichtsmonat dokumentiert.";
        yield return $"Aufgaben erledigt/vereinbart: {s.Checked}/{s.Tasks}";
        yield return s.DeadlineDays==0?"Keine feste Endzeit vereinbart.":$"Pünktliche Abschlüsse: {s.OnTimeDays}/{s.DeadlineDays}";
        yield return "";
        yield return "WOCHENBEWERTUNGEN";
        foreach(var w in s.WeeklyEvaluations) yield return $"{w.PeriodStart:dd.MM.yyyy}: {w.Stars}/5";
        yield return "REKLAMATIONEN";
        if(s.Complaints.Count==0) yield return "Keine Reklamationen erfasst.";
        foreach(var x in s.Complaints)
            yield return $"{x.Title} | {StatusLabel(x.Status)} | Antwort überfällig: {(x.ResponseLate?"Ja":"Nein")} | Kontrollbesuch: {(x.VisitCompleted?"Erfolgt":x.RequiresVisit?"Offen":"Nicht erforderlich")}";
        yield return "BÜRO-ZUSTANDSPRÜFUNG";
        if(s.OfficeCheck.Count==0) yield return "Keine Büroprüfung erfasst.";
        foreach(var x in s.OfficeCheck)
        {
            yield return $"{AreaLabel(x.Area)}: {ConditionLabel(x.Condition)}";
            if(x.Observation!=null) yield return "Beobachtung: "+x.Observation;
            if(x.Recommendation!=null) yield return "Empfehlung: "+x.Recommendation;
        }
    }
    private static string StatusLabel(ComplaintStatus s)=>s switch {ComplaintStatus.Open=>"Offen",ComplaintStatus.Acknowledged=>"Bestätigt",ComplaintStatus.InProgress=>"In Bearbeitung",ComplaintStatus.Resolved=>"Gelöst",ComplaintStatus.Closed=>"Geschlossen",_=>"Wiedereröffnet"};
    private static string AreaLabel(OfficeArea a)=>a switch {OfficeArea.Sanitary=>"Sanitär",OfficeArea.Kitchen=>"Küche",OfficeArea.Office=>"Büro",OfficeArea.Floors=>"Boden",OfficeArea.Entrance=>"Eingang",_=>"Verbrauchsmaterial"};
    private static string ConditionLabel(OfficeCondition c)=>c switch {OfficeCondition.Good=>"Gut",OfficeCondition.Attention=>"Handlungsbedarf",_=>"Dringend"};

    public Task<WorkflowResult> PreferenceAsync(CleanCheckActor a,int c,bool? enabled,CancellationToken ct)=>Write(async()=>
    {
        if(a.Role!=AppRoles.Customer||!await Current(a,ct)) return Forbidden();
        var member=await db.CompanyCustomers.Where(x=>x.CompanyId==c && x.CustomerUserId==a.UserId).Select(x=>(int?)x.Id).SingleOrDefaultAsync(ct);
        if(member==null) return Missing();
        var pref=await db.ReportEmailPreferences.AsTracking().SingleOrDefaultAsync(x=>x.CompanyCustomerId==member,ct);
        if(enabled.HasValue)
        {
            if(pref==null) { pref=new(){CompanyCustomerId=member.Value};db.ReportEmailPreferences.Add(pref); }
            pref.Enabled=enabled.Value;
            await db.SaveChangesAsync(ct);
        }
        return Ok(new {emailEnabled=pref?.Enabled==true});
    },ct);

    public async Task<EmailDTO?> PrepareAsync(Guid jobId,string sender,CancellationToken ct)
    {
        var delivery=await db.ReportEmailDeliveries.AsNoTracking().Where(x=>x.JobId==jobId &&
            db.ReportEmailPreferences.Any(p=>p.CompanyCustomerId==x.CompanyCustomerId && p.Enabled) &&
            x.CompanyCustomer.CompanyId==x.Report.CompanyId &&
            db.CustomerLocationAccesses.Any(s=>s.CompanyCustomerId==x.CompanyCustomerId && s.CompanyId==x.Report.CompanyId && s.LocationId==x.Report.LocationId))
            .Select(x=>new{UserId=x.CompanyCustomer.CustomerUserId,x.Report.Month,x.Report.Pdf}).SingleOrDefaultAsync(ct);
        if(delivery==null || !await Current(new(delivery.UserId,AppRoles.Customer),ct)) return null;
        var email=await db.Users.Where(x=>x.Id==delivery.UserId && x.EmailConfirmed).Select(x=>x.Email).SingleOrDefaultAsync(ct);
        if(string.IsNullOrWhiteSpace(email)) return null;
        return new EmailDTO(email,sender,"SmartClean - Ihr Monatsbericht","<p>Ihr Monatsbericht liegt als PDF bei und steht im Kundenbereich zur Verfügung.</p>")
        { AttachmentBytes=delivery.Pdf,AttachmentName=$"SmartClean-{delivery.Month:yyyy-MM}.pdf" };
    }

    private IQueryable<MonthlyBonus> Bonuses(int c)=>db.MonthlyBonuses.Where(x=>x.Report.CompanyId==c);
    private async Task<BonusDetailDTO?> BonusDetail(int c,int id,CancellationToken ct)=>await Bonuses(c).AsNoTracking()
        .Where(x=>x.Id==id).Select(x=>new BonusDetailDTO(x.Id,x.FinanceId,x.ReportId,x.MaximumCents,x.AwardedCents,x.QualityBasisPoints,
            x.ScheduledDays,x.CompletedDays,x.ApprovedAtUtc,x.Shares.OrderBy(s=>s.Participant.Execution.WorkDate).ThenBy(s=>s.ParticipantId)
            .Select(s=>new BonusShareDTO(s.ParticipantId,s.Participant.Execution.WorkDate,s.Participant.EmployeeUserId,s.AmountCents)).ToList())).SingleOrDefaultAsync(ct);

    public Task<WorkflowResult> CreateBonusAsync(CleanCheckActor a,int c,int financeId,CancellationToken ct)=>Write(async()=>
    {
        if(!Admin(a)||!await Current(a,ct)) return Forbidden();
        var finance=await db.ContractLocationMonths.AsNoTracking().Where(x=>x.Id==financeId && x.ContractLocation.CompanyId==c)
            .Select(x=>new { x.Id,x.ContractLocation.LocationId,x.ContractMonth.Month,x.ContractMonth.Status,
                x.ContractLocation.StartDate,x.ContractLocation.EndDate,ContractStart=x.ContractLocation.Contract.StartDate,ContractEnd=x.ContractLocation.Contract.EndDate,ActualEnd=x.ContractLocation.Contract.ActualEndDate,ContractStatus=x.ContractLocation.Contract.Status,
                Profit=x.RevenueNet-x.EmployeeCosts-x.EmployerCosts-x.MaterialCosts-x.TransportCosts-x.OtherAllocatedCosts }).SingleOrDefaultAsync(ct);
        if(finance==null) return Missing();
        if(finance.ContractStatus!=ContractStatus.Active && finance.ActualEnd==null) return Conflict("Kein wirksamer Vertrag im Finanzmonat");
        if(finance.Status!=ContractMonthStatus.Closed || finance.Month>=new DateOnly(Today.Year,Today.Month,1)) return Conflict("Finanzmonat muss abgeschlossen sein");
        if(await db.MonthlyBonuses.AnyAsync(x=>x.FinanceId==financeId,ct)) return Conflict("Prämie bereits berechnet");
        var report=await db.SiteMonthlyReports.Where(x=>x.CompanyId==c && x.LocationId==finance.LocationId && x.Month==finance.Month)
            .Select(x=>new{x.Id,x.SnapshotJson}).SingleOrDefaultAsync(ct);
        if(report==null) return Conflict("Monatsbericht und Pflichtbewertung fehlen");
        var snapshot=JsonSerializer.Deserialize<MonthReportSnapshot>(report.SnapshotJson)!;
        var end=finance.Month.AddMonths(1).AddDays(-1);
        var coverage=new DateRange(Max(finance.Month,Max(finance.StartDate,finance.ContractStart)),Min(end,Min(finance.EndDate??end,Min(finance.ContractEnd??end,finance.ActualEnd??end))));
        var days=await Days(c,finance.LocationId,finance.Month,[coverage],ct);
        if(days.Count==0) return Conflict("Keine genehmigten fälligen Reinigungstage");
        var result=MonthlyBonusCalculator.Calculate(finance.Profit,snapshot.Stars,snapshot.Complaints.Count,days);
        var bonus=new MonthlyBonus {FinanceId=financeId,ReportId=report.Id,MaximumCents=result.MaximumCents,AwardedCents=result.AwardedCents,
            QualityBasisPoints=result.QualityBasisPoints,ScheduledDays=result.ScheduledDays,CompletedDays=result.CompletedDays,CreatedAtUtc=Now,CreatedByUserId=a.UserId,
            Shares=result.Shares.Select(x=>new MonthlyBonusShare{ParticipantId=x.Key,AmountCents=x.Value}).ToList()};
        db.MonthlyBonuses.Add(bonus);
        await db.SaveChangesAsync(ct);
        return new WorkflowResult(201,await BonusDetail(c,bonus.Id,ct));
    },ct);

    public async Task<WorkflowResult> BonusAsync(CleanCheckActor a,int c,int id,CancellationToken ct)
    {
        if(!Admin(a)||!await Current(a,ct)) return Forbidden();
        var detail=await BonusDetail(c,id,ct);
        return detail==null?Missing():Ok(detail);
    }

    public Task<WorkflowResult> ApproveBonusAsync(CleanCheckActor a,int c,int id,CancellationToken ct)=>Write(async()=>
    {
        if(!Admin(a)||!await Current(a,ct)) return Forbidden();
        var bonus=await Bonuses(c).AsTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(bonus==null) return Missing();
        if(bonus.ApprovedAtUtc.HasValue) return Conflict("Prämie bereits genehmigt");
        var report=await db.SiteMonthlyReports.Where(x=>x.Id==bonus.ReportId).Select(x=>new{x.CompanyId,x.LocationId}).SingleAsync(ct);
        var participants=await db.MonthlyBonusShares.Where(x=>x.BonusId==id && x.AmountCents>0 && x.Participant.EmployeeUserId!=null)
            .Select(x=>x.Participant.EmployeeUserId!).Distinct().ToListAsync(ct);
        var workers=await (from u in db.Users join ur in db.UserRoles on u.Id equals ur.UserId join r in db.Roles on ur.RoleId equals r.Id
                           where participants.Contains(u.Id) && r.Name==AppRoles.Employee && u.IsApproved && u.EmailConfirmed select u.Id).Distinct().ToListAsync(ct);
        bonus.ApprovedAtUtc=Now;bonus.ApprovedByUserId=a.UserId;
        db.CleanCheckNotifications.AddRange(workers.Select(w=>NotificationFanout.New(w,AppRoles.Employee,report.CompanyId,report.LocationId,
            $"bonus:{id}:approved","Ihre Prämie wurde genehmigt.",bonus.ApprovedAtUtc.Value)));
        await db.SaveChangesAsync(ct);
        return Ok((await BonusDetail(c,id,ct))!);
    },ct);

    public async Task<WorkflowResult> MyBonusesAsync(CleanCheckActor a,EvaluationPageParams p,CancellationToken ct)
    {
        if(a.Role!=AppRoles.Employee||!await Current(a,ct)) return Forbidden();
        if(!Page(p)) return Fail(400,"Ungültige Seitengröße");
        // Only own approved amount and dates, never financial inputs, quality weights or other employees' shares.
        var q=db.MonthlyBonusShares.AsNoTracking().Where(x=>x.Participant.EmployeeUserId==a.UserId && x.Bonus.ApprovedAtUtc!=null)
            .GroupBy(x=>new{x.BonusId,x.Bonus.Report.Month,x.Bonus.Report.LocationId,x.Bonus.Report.CompanyId,x.Bonus.ApprovedAtUtc})
            .Select(g=>new{g.Key.BonusId,g.Key.Month,g.Key.CompanyId,g.Key.LocationId,g.Key.ApprovedAtUtc,AmountCents=g.Sum(x=>x.AmountCents),WorkedDays=g.Count()});
        var total=await q.CountAsync(ct);
        var data=await q.OrderByDescending(x=>x.Month).ThenBy(x=>x.BonusId).Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize).ToListAsync(ct);
        return Ok(ResultPage(p,total,data));
    }

    private IQueryable<CleanCheckNotification> Notifications(CleanCheckActor a)
    {
        var q=db.CleanCheckNotifications.Where(x=>x.RecipientUserId==a.UserId && x.RecipientRole==a.Role);
        if(a.Role==AppRoles.Customer) q=q.Where(x=>Sites(a).Any(s=>s.CompanyId==x.CompanyId && s.Id==x.LocationId));
        return q;
    }
    public async Task<WorkflowResult> NotificationsAsync(CleanCheckActor a,EvaluationPageParams p,CancellationToken ct)
    {
        if(!await Current(a,ct)) return Forbidden();
        if(!Page(p)) return Fail(400,"Ungültige Seitengröße");
        var q=Notifications(a).AsNoTracking();
        var total=await q.CountAsync(ct);
        var rows=await q.OrderByDescending(x=>x.CreatedAtUtc).ThenByDescending(x=>x.Id)
            .Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize)
            .Select(x=>new{x.Id,x.CompanyId,x.LocationId,x.Message,x.CreatedAtUtc,x.ReadAtUtc}).ToListAsync(ct);
        object? monthlySchedule=null;
        if(a.Role==AppRoles.Customer)
        {
            var reminder=await evaluations.ScheduleAsync(a,new(){PageNumber=p.PageNumber,PageSize=p.PageSize,Kind=EvaluationKind.Monthly},ct);
            if(reminder.StatusCode==200) monthlySchedule=reminder.Data;
        }
        return Ok(new{pageNumber=p.PageNumber,pageSize=p.PageSize,totalCount=total,data=rows,monthlyEvaluationSchedule=monthlySchedule});
    }
    public Task<WorkflowResult> MarkReadAsync(CleanCheckActor a,int id,CancellationToken ct)=>Write(async()=>
    {
        if(!await Current(a,ct)) return Forbidden();
        var notification=await Notifications(a).AsTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(notification==null) return Missing();
        if(notification.ReadAtUtc==null) {notification.ReadAtUtc=Now;await db.SaveChangesAsync(ct);}
        return Ok(new {notification.Id,notification.ReadAtUtc});
    },ct);
}
