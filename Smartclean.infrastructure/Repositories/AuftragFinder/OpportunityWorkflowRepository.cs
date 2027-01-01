using System.Data;
using System.Text.Json;
using Npgsql;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Application.Services.AuftragFinder;
using Smartclean.Contracts.DTO.AuftragFinder;

namespace Smartclean.infrastructure.Repositories.AuftragFinder;

public sealed partial class OpportunityRepository
{
    private const string VisibleAlerts=" FROM auftragfinder.alerts a JOIN auftragfinder.scored_opportunities o ON o.id=a.opportunity_id AND o.evidence_id=a.evidence_id WHERE o.eligibility<>'excluded'";
    public async Task<OpportunitySummary> SummaryAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var counts=await Query(c,tx,"""
            SELECT count(*),count(*) FILTER(WHERE eligibility='eligible'),count(*) FILTER(WHERE eligibility='review'),
            count(*) FILTER(WHERE eligibility='excluded'),
            count(*) FILTER(WHERE eligibility<>'excluded' AND deadline_utc>now() AND deadline_utc<=now()+interval '7 days')
            FROM auftragfinder.scored_opportunities
            """,r=>(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetInt64(3),r.GetInt64(4)),ct);
        var (total,eligible,review,excluded,deadlines)=counts.Single();
        var unread=(long)(await Scalar(c,tx,"SELECT count(*)"+VisibleAlerts+" AND NOT a.seen",ct))!;
        await tx.CommitAsync(ct);return new(total,eligible,review,excluded,deadlines,unread);
    }
    public async Task<OpportunityPage<OpportunityAlert>> AlertsAsync(bool? seen,int page,int size,CancellationToken ct)
    {
        RequireEnabled();OpportunityRules.ValidatePage(page,size);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var from=VisibleAlerts+" AND (@filter=false OR a.seen=@seen)";
        (string,object)[] p=[("filter",seen.HasValue),("seen",seen??false),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*)"+from,ct,p))!;
        var rows=await Query(c,tx,"SELECT a.id,a.opportunity_id,a.evidence_id,o.title,a.type,a.created_at_utc,a.seen"+from+
            " ORDER BY a.id DESC LIMIT @limit OFFSET @offset",
            r=>new OpportunityAlert(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3),r.GetString(4),r.GetDateTime(5),r.GetBoolean(6)),ct,p);
        await tx.CommitAsync(ct);return new(page,size,total,rows);
    }
    public async Task AcknowledgeAsync(long alertId,CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        if(await Execute(c,tx,"""
            UPDATE auftragfinder.alerts a SET seen=true FROM auftragfinder.scored_opportunities o
            WHERE a.id=@id AND a.opportunity_id=o.id AND a.evidence_id=o.evidence_id AND o.eligibility<>'excluded'
            """,ct,("id",alertId))!=1)throw Missing();
        await tx.CommitAsync(ct);
    }
    private const string DraftColumns="d.id,d.opportunity_id,d.evidence_id,d.opportunity_revision,d.criteria_revision,d.text,d.decision,d.created_at_utc";
    private const string VisibleDrafts=" FROM auftragfinder.drafts d JOIN auftragfinder.scored_opportunities o ON o.id=d.opportunity_id AND o.evidence_id=d.evidence_id AND o.revision=d.opportunity_revision AND o.criteria_revision=d.criteria_revision WHERE o.eligibility='eligible' AND o.status='shortlisted'";
    private static OpportunityDraft ReadDraft(NpgsqlDataReader r)=>new(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetInt32(3),r.GetInt32(4),r.GetString(5),r.GetString(6),r.GetDateTime(7));
    public async Task<OpportunityDraft> PrepareDraftAsync(long id,OpportunityDraftRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var row=await Current(c,tx,id,ct);CheckRevision(row,request.EvidenceId,request.Revision);
        if(row.Score.Eligibility!="eligible"||row.Status!="shortlisted")throw Conflict("Nur geeignete, vorgemerkte Ausschreibungen.");
        await Execute(c,tx,"""
            INSERT INTO auftragfinder.drafts(opportunity_id,evidence_id,opportunity_revision,criteria_revision,text,created_by)
            VALUES(@id,@evidence,@rev,@criteria,@text,@actor) ON CONFLICT(evidence_id,opportunity_revision,criteria_revision) DO NOTHING
            """,ct,("id",id),("evidence",row.EvidenceId),("rev",row.Revision),("criteria",row.CriteriaRevision),("text",OpportunityRules.DraftText(row)),("actor",actor));
        var result=await Query(c,tx,"SELECT "+DraftColumns+VisibleDrafts+" AND d.opportunity_id=@id",ReadDraft,ct,("id",id));
        await tx.CommitAsync(ct);return result.Single();
    }
    public async Task<OpportunityDraft> DecideDraftAsync(long draftId,OpportunityDraftDecisionRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        if(request.Decision is not ("approved" or "rejected"))throw Invalid("Ungültige Entscheidung.");
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var rows=await Query(c,tx,"SELECT "+DraftColumns+VisibleDrafts+" AND d.id=@id",ReadDraft,ct,("id",draftId));
        var row=rows.SingleOrDefault()??throw Missing();
        if(row.Decision!=request.Decision)
        {
            if(row.Decision!="draft")throw Conflict("Entwurf bereits entschieden.");
            await Execute(c,tx,"UPDATE auftragfinder.drafts SET decision=@decision,decided_by=@actor,decided_at_utc=now() WHERE id=@id",
                ct,("decision",request.Decision),("actor",actor),("id",draftId));
        }
        await tx.CommitAsync(ct);return row with {Decision=request.Decision};
    }
    public async Task<OpportunityPage<OpportunityDraft>> DraftsAsync(long id,int page,int size,CancellationToken ct)
    {
        RequireEnabled();OpportunityRules.ValidatePage(page,size);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await Current(c,tx,id,ct);
        var from=VisibleDrafts+" AND d.opportunity_id=@id";
        (string,object)[] p=[("id",id),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*)"+from,ct,p))!;
        var rows=await Query(c,tx,"SELECT "+DraftColumns+from+" ORDER BY d.id DESC LIMIT @limit OFFSET @offset",ReadDraft,ct,p);
        await tx.CommitAsync(ct);return new(page,size,total,rows);
    }
    public async Task<OpportunityAiResult> AnalyzeAsync(long id,OpportunityAiRequest request,CancellationToken ct)
    {
        RequireEnabled();if(AnalysisProvider.Code!="synthetic"||Settings.SyntheticDailyAiLimit is <1 or >1000)throw Forbidden();
        if(request.IdempotencyKey==Guid.Empty)throw Invalid("Idempotenzkennung erforderlich.");
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var row=await Current(c,tx,id,ct);
        if(row.EvidenceId!=request.EvidenceId)throw Conflict("Beleg geändert.");
        var previous=await Query(c,tx,"SELECT opportunity_id,evidence_id,opportunity_revision,criteria_revision,result::text FROM auftragfinder.ai_runs WHERE idempotency_key=@key",
            r=>(Id:r.GetInt64(0),Evidence:r.GetInt64(1),Revision:r.GetInt32(2),Criteria:r.GetInt32(3),Result:r.GetString(4)),ct,("key",request.IdempotencyKey));
        if(previous.Count!=0)
        {
            var p=previous.Single();
            if(p.Id!=id||p.Evidence!=row.EvidenceId||p.Revision!=row.Revision||p.Criteria!=row.CriteriaRevision)
                throw Conflict("Analysekennung ist nicht für diese Revision gültig.");
            try {return OpportunityRules.ValidateAiResult(p.Result,row);}
            catch(InvalidDataException){throw Conflict("Bewertung geändert; neue Analysekennung erforderlich.");}
        }
        var day=(await Query(c,tx,"SELECT (now() AT TIME ZONE 'Europe/Berlin')::date",r=>r.GetFieldValue<DateOnly>(0),ct)).Single();
        await Execute(c,tx,"INSERT INTO auftragfinder.ai_quotas(day) VALUES(@day) ON CONFLICT DO NOTHING",ct,("day",day));
        if(await Execute(c,tx,"UPDATE auftragfinder.ai_quotas SET reserved=reserved+1 WHERE day=@day AND reserved<@limit",ct,("day",day),("limit",Settings.SyntheticDailyAiLimit))!=1)
            throw new OpportunityFailure(429,"Tageslimit der synthetischen Analyse erreicht.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var json=await AnalysisProvider.AnalyzeSyntheticAsync(row,timeout.Token);
        OpportunityAiResult result;
        try {result=OpportunityRules.ValidateAiResult(json,row);}
        catch(Exception ex) when(ex is JsonException or InvalidDataException)
        {throw new OpportunityFailure(502,"Ungültige synthetische Analyse.");}
        await Execute(c,tx,"""
            INSERT INTO auftragfinder.ai_runs(idempotency_key,opportunity_id,evidence_id,opportunity_revision,criteria_revision,day,result)
            VALUES(@key,@id,@evidence,@revision,@criteria,@day,CAST(@json AS jsonb))
            """,ct,("key",request.IdempotencyKey),("id",id),("evidence",row.EvidenceId),("revision",row.Revision),("criteria",row.CriteriaRevision),("day",day),("json",json));
        await tx.CommitAsync(ct);return result;
    }
    public async Task<OpportunitySchedule> ScheduleAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);
        return (await Query(c,null,"SELECT enabled,hour FROM auftragfinder.schedule",r=>new OpportunitySchedule(r.GetBoolean(0),r.GetInt32(1)),ct)).Single();
    }
    public async Task SetScheduleAsync(OpportunityScheduleRequest request,CancellationToken ct)
    {
        RequireEnabled();if(request.Hour is <0 or >23)throw Invalid("Ungültige Stunde.");
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        await Execute(c,tx,"UPDATE auftragfinder.schedule SET enabled=@enabled,hour=@hour",ct,("enabled",request.Enabled),("hour",request.Hour));
        await tx.CommitAsync(ct);
    }
    public async Task<OpportunityRun?> RunDailyAsync(DateTime utcNow,CancellationToken ct)
    {
        RequireEnabled();if(Source.Code!="synthetic")throw Forbidden();
        var local=TimeZoneInfo.ConvertTimeFromUtc(utcNow,TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        var day=DateOnly.FromDateTime(local);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);
        await Scalar(c,tx,"SELECT pg_advisory_xact_lock(183952,2)",ct);
        var schedule=await ScheduleAsync(ct);
        if(!schedule.Enabled||local.Hour<schedule.Hour)return null;
        var existing=await Query(c,tx,"SELECT day,status,processed,completed_at_utc FROM auftragfinder.runs WHERE day=@day",
            r=>new OpportunityRun(r.GetFieldValue<DateOnly>(0),r.GetString(1),r.GetInt32(2),r.GetDateTime(3)),ct,("day",day));
        if(existing.Count!=0)return existing.Single();
        await RetainAsync(ct);
        var policy=await CurrentPolicy(c,tx,ct);
        var processed=0;var status="local_checks_completed";
        if(policy is not null)
        {
            var batch=await Source.CollectSyntheticDayAsync(day,policy.PolicyId,ct);
            var result=await ImportAsync(batch,"synthetic-scheduler",ct);
            processed=result.Created+result.Updated+result.Repeated;status="synthetic_collection_completed";
        }
        await Lock(c,tx,ct);
        await Execute(c,tx,"""
            INSERT INTO auftragfinder.alerts(opportunity_id,evidence_id,type)
            SELECT id,evidence_id,'deadline' FROM auftragfinder.scored_opportunities
            WHERE eligibility<>'excluded' AND deadline_utc>now() AND deadline_utc<=now()+interval '7 days'
            ON CONFLICT(evidence_id,type) DO NOTHING
            """,ct);
        var saved=await Query(c,tx,"INSERT INTO auftragfinder.runs(day,status,processed) VALUES(@day,@status,@processed) RETURNING day,status,processed,completed_at_utc",
            r=>new OpportunityRun(r.GetFieldValue<DateOnly>(0),r.GetString(1),r.GetInt32(2),r.GetDateTime(3)),ct,("day",day),("status",status),("processed",processed));
        await tx.CommitAsync(ct);return saved.Single();
    }
    public async Task<OpportunityRetentionResult> RetainAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        const string count="SELECT count(*) FROM auftragfinder.evidence e JOIN auftragfinder.sources s ON s.id=e.source_id WHERE s.code='synthetic'";
        var before=(long)(await Scalar(c,tx,count,ct))!;
        var removed=await Execute(c,tx,"""
            DELETE FROM auftragfinder.opportunities o USING auftragfinder.sources s WHERE s.id=o.source_id AND s.code='synthetic'
            AND NOT EXISTS(SELECT 1 FROM auftragfinder.current_opportunities c WHERE c.id=o.id)
            """,ct);
        await Execute(c,tx,"""
            DELETE FROM auftragfinder.evidence e USING auftragfinder.sources s WHERE s.id=e.source_id AND s.code='synthetic'
            AND NOT EXISTS(SELECT 1 FROM auftragfinder.current_evidence c WHERE c.id=e.id)
            """,ct);
        var after=(long)(await Scalar(c,tx,count,ct))!;
        await tx.CommitAsync(ct);return new(removed,checked((int)(before-after)));
    }
}
