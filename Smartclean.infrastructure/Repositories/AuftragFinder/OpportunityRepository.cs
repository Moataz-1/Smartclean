using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.AuftragFinder;
using Smartclean.Application.Services.AuftragFinder;
using Smartclean.Contracts.DTO.AuftragFinder;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.AuftragFinder;

public sealed partial class OpportunityRepository(AppDbContext context,OpportunitySettings settings,
    IOpportunityDataSource source,IOpportunityAnalysisProvider analysisProvider) : IOpportunityFinder
{
    private OpportunitySettings Settings=>settings;
    private IOpportunityDataSource Source=>source;
    private IOpportunityAnalysisProvider AnalysisProvider=>analysisProvider;
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web);
    private void RequireEnabled()
    {
        if(!settings.AllowSynthetic)throw Forbidden();
    }
    private static OpportunityFailure Forbidden()=>new(403,"Synthetische Auftragssuche nicht freigegeben.");
    private static OpportunityFailure Missing()=>new(404,"Ausschreibung oder Beleg nicht gefunden.");
    private static OpportunityFailure Conflict(string message)=>new(409,message);
    private static OpportunityFailure Invalid(string message)=>new(400,message);
    private static void Actor(string actor)
    {
        if(string.IsNullOrWhiteSpace(actor)||actor.Length>450)throw Forbidden();
    }
    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection=new NpgsqlConnection(context.Database.GetConnectionString());
        try {await connection.OpenAsync(ct);return connection;}
        catch {await connection.DisposeAsync();throw;}
    }
    private static NpgsqlCommand Command(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,params (string Name,object Value)[] p)
    {
        var cmd=new NpgsqlCommand(sql,c,tx){CommandTimeout=20};
        foreach(var (name,value) in p)cmd.Parameters.AddWithValue(name,value);
        return cmd;
    }
    private static async Task<object?> Scalar(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,CancellationToken ct,params (string,object)[] p)
    {
        await using var q=Command(c,tx,sql,p);return await q.ExecuteScalarAsync(ct);
    }
    private static async Task<int> Execute(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,CancellationToken ct,params (string,object)[] p)
    {
        await using var q=Command(c,tx,sql,p);return await q.ExecuteNonQueryAsync(ct);
    }
    private static async Task<List<T>> Query<T>(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,Func<NpgsqlDataReader,T> read,
        CancellationToken ct,params (string,object)[] p)
    {
        await using var q=Command(c,tx,sql,p);await using var reader=await q.ExecuteReaderAsync(ct);
        var list=new List<T>();while(await reader.ReadAsync(ct))list.Add(read(reader));return list;
    }
    private static string? NullableString(NpgsqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetString(i);
    private static async Task Lock(NpgsqlConnection c,NpgsqlTransaction tx,CancellationToken ct)=>
        _=await Scalar(c,tx,"SELECT pg_advisory_xact_lock(183952,1)",ct);
    private const string Columns="""
        id,evidence_id,external_key,procurement_reference,title,issuer,region_code,city,sector_code,cpv_code,
        deadline_utc,contract_months,weekly_hours,requirements_known,requirements,published_budget,currency,tax_basis,budget_basis,
        source_code,source_url,source_reference,observed_at_utc,expires_at_utc,qualification,status,contact_blocked,revision,criteria_revision,
        region_points,service_points,duration_points,capacity_points,deadline_points,total,eligibility,reasons
        """;
    private static OpportunityView ReadView(NpgsqlDataReader r)=>new(r.GetInt64(0),r.GetInt64(1),r.GetString(2),NullableString(r,3),
        r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8),NullableString(r,9),
        r.IsDBNull(10)?null:r.GetDateTime(10),r.IsDBNull(11)?null:r.GetInt32(11),r.IsDBNull(12)?null:r.GetDecimal(12),
        r.GetBoolean(13),r.GetFieldValue<string[]>(14),r.IsDBNull(15)?null:r.GetDecimal(15),NullableString(r,16),r.GetString(17),r.GetString(18),
        r.GetString(19),r.GetString(20),r.GetString(21),r.GetDateTime(22),r.GetDateTime(23),r.GetString(24),r.GetString(25),
        r.GetBoolean(26),r.GetInt32(27),r.GetInt32(28),
        new OpportunityScore("v1",r.GetInt32(29),r.GetInt32(30),r.GetInt32(31),r.GetInt32(32),r.GetInt32(33),r.GetInt32(34),
            r.GetString(35),r.GetFieldValue<string[]>(36),"not_calculated"));
    private static async Task<OpportunityView> Current(NpgsqlConnection c,NpgsqlTransaction? tx,long id,CancellationToken ct)
    {
        var rows=await Query(c,tx,"SELECT "+Columns+" FROM auftragfinder.scored_opportunities WHERE id=@id",ReadView,ct,("id",id));
        return rows.Count==1?rows[0]:throw Missing();
    }
    private static void CheckRevision(OpportunityView current,long evidenceId,int revision)
    {
        if(current.EvidenceId!=evidenceId||current.Revision!=revision)throw Conflict("Ausschreibung wurde zwischenzeitlich geändert.");
    }

    public async Task<OpportunityCatalog> CatalogAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var regions=await Query(c,tx,"SELECT code,name,priority FROM auftragfinder.regions ORDER BY priority",
            r=>new OpportunityRegion(r.GetString(0),r.GetString(1),r.GetInt32(2)),ct);
        var sources=await Query(c,tx,"""
            SELECT s.code,s.name,s.enabled AND p.decision='approved' AND p.valid_until_utc>now(),p.decision,p.valid_until_utc
            FROM auftragfinder.sources s
            JOIN LATERAL(SELECT * FROM auftragfinder.source_policies WHERE source_id=s.id ORDER BY version DESC LIMIT 1) p ON true
            ORDER BY s.code
            """,r=>new OpportunitySource(r.GetString(0),r.GetString(1),r.GetString(0)=="synthetic"&&!r.IsDBNull(2)&&r.GetBoolean(2),
                r.GetString(3),r.IsDBNull(4)?null:r.GetDateTime(4)),ct);
        await tx.CommitAsync(ct);return new(regions,sources,OpportunityRules.CpvCodes,OpportunityRules.TargetSectors);
    }

    public async Task<OpportunityCriteria> CriteriaAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);
        var rows=await Query(c,null,"SELECT max_contract_months,max_weekly_hours,min_deadline_days,revision FROM auftragfinder.criteria",
            r=>new OpportunityCriteria(r.GetInt32(0),r.IsDBNull(1)?null:r.GetDecimal(1),r.GetInt32(2),r.GetInt32(3)),ct);
        return rows.Single();
    }
    public async Task SetCriteriaAsync(OpportunityCriteriaRequest request,CancellationToken ct)
    {
        RequireEnabled();OpportunityRules.ValidateCriteria(request);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        if(await Execute(c,tx,"""
            UPDATE auftragfinder.criteria SET max_contract_months=@months,max_weekly_hours=NULLIF(@hours,0),
                min_deadline_days=@days,revision=revision+1 WHERE revision=@revision
            """,ct,("months",request.MaxContractMonths),("hours",request.MaxWeeklyHours??0m),("days",request.MinDeadlineDays),
            ("revision",request.Revision))!=1)throw Conflict("Filtereinstellungen wurden zwischenzeitlich geändert.");
        await tx.CommitAsync(ct);
    }

    public async Task SetPolicyAsync(string sourceCode,OpportunityPolicyRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        if(sourceCode!="synthetic"||request.Approved&&!request.ConfirmSourceRights)throw Forbidden();
        if(request.RetentionDays is <1 or >90)throw Invalid("Aufbewahrung: 1–90 Tage.");
        var terms=OpportunityRules.Clean(request.TermsReference,500);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var id=(int)(await Scalar(c,tx,"SELECT id FROM auftragfinder.sources WHERE code='synthetic'",ct))!;
        await Execute(c,tx,"""
            INSERT INTO auftragfinder.source_policies(source_id,version,decision,allow_storage,retention_days,terms_reference,
                reviewed_by,reviewed_at_utc,valid_until_utc)
            SELECT @id,max(version)+1,CASE WHEN @approved THEN 'approved' ELSE 'blocked' END,@approved,
                CASE WHEN @approved THEN @days ELSE NULL END,@terms,@actor,now(),now()+make_interval(days=>@days)
            FROM auftragfinder.source_policies WHERE source_id=@id;
            UPDATE auftragfinder.sources SET enabled=@approved WHERE id=@id;
            """,ct,("id",id),("approved",request.Approved),("days",request.RetentionDays),("terms",terms),("actor",actor));
        await tx.CommitAsync(ct);
    }
    private sealed record Policy(int SourceId,long PolicyId,int Days);
    private static async Task<Policy?> CurrentPolicy(NpgsqlConnection c,NpgsqlTransaction tx,CancellationToken ct)
    {
        var rows=await Query(c,tx,"""
            SELECT s.id,p.id,p.retention_days FROM auftragfinder.sources s
            JOIN LATERAL(SELECT * FROM auftragfinder.source_policies WHERE source_id=s.id ORDER BY version DESC LIMIT 1) p ON true
            WHERE s.code='synthetic' AND s.enabled AND p.decision='approved' AND p.allow_storage AND p.valid_until_utc>now()
            """,r=>new Policy(r.GetInt32(0),r.GetInt64(1),r.GetInt32(2)),ct);
        return rows.SingleOrDefault();
    }

    public async Task<OpportunityImportResult> ImportAsync(OpportunityImportRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);request=OpportunityRules.Validate(request);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var policy=await CurrentPolicy(c,tx,ct)??throw Forbidden();
        int created=0,updated=0,repeated=0;
        foreach(var row in request.Rows)
        {
            var facts=JsonSerializer.Serialize(row,JsonOptions);
            var prior=await Scalar(c,tx,"""
                SELECT facts=CAST(@facts AS jsonb) AND source_policy_id=@policy AND expires_at_utc>now()
                FROM auftragfinder.evidence WHERE source_id=@source AND record_key=@key
                """,ct,("facts",facts),("policy",policy.PolicyId),("source",policy.SourceId),("key",row.RecordKey));
            if(prior is bool equal)
            {
                if(!equal)throw Conflict("Datensatzkennung bereits verwendet; für neue Belege neue Kennung verwenden.");
                repeated++;continue;
            }
            var matches=await Query(c,tx,"""
                SELECT id,procurement_reference FROM auftragfinder.opportunities WHERE source_id=@source AND external_key=@key
                """,r=>(Id:r.GetInt64(0),Reference:NullableString(r,1)),ct,("source",policy.SourceId),("key",row.ExternalKey));
            var existing=matches.Count==1?matches[0].Id:0L;
            var reference=row.ProcurementReference??"";
            if(existing!=0&&matches[0].Reference is string oldReference&&oldReference!=reference)
                throw Conflict("Vergabekennung geändert. Identität manuell prüfen.");
            string fingerprint=OpportunityRules.Fingerprint(row);
            var duplicate=await Scalar(c,tx,"""
                SELECT EXISTS(SELECT 1 FROM auftragfinder.opportunities WHERE id<>@existing AND
                    ((@reference<>'' AND procurement_reference=@reference) OR
                    (fingerprint=@fingerprint AND (@reference='' OR procurement_reference IS NULL OR procurement_reference=@reference))))
                """,ct,("existing",existing),("reference",reference),("fingerprint",fingerprint));
            if(duplicate is true)throw Conflict("Mögliche Dublette; keine automatische Zusammenführung.");
            long id;
            if(existing==0)
            {
                id=(long)(await Scalar(c,tx,"""
                    INSERT INTO auftragfinder.opportunities(source_id,external_key,procurement_reference,fingerprint)
                    VALUES(@source,@key,NULLIF(@reference,''),@fingerprint) RETURNING id
                    """,ct,("source",policy.SourceId),("key",row.ExternalKey),("reference",reference),("fingerprint",fingerprint)))!;
                created++;
            }
            else
            {
                id=existing;
                await Execute(c,tx,"""
                    UPDATE auftragfinder.opportunities SET procurement_reference=NULLIF(@reference,''),fingerprint=@fingerprint,revision=revision+1
                    WHERE id=@id
                    """,ct,("reference",reference),("fingerprint",fingerprint),("id",id));updated++;
            }
            var evidence=(long)(await Scalar(c,tx,"""
                INSERT INTO auftragfinder.evidence(opportunity_id,source_id,source_policy_id,record_key,title,issuer,region_code,city,
                    sector_code,cpv_code,deadline_utc,contract_months,weekly_hours,requirements_known,requirements,
                    published_budget,currency,tax_basis,budget_basis,source_url,source_reference,expires_at_utc,imported_by,facts)
                VALUES(@id,@source,@policy,@key,@title,@issuer,@region,@city,@sector,NULLIF(@cpv,''),
                    CAST(NULLIF(@deadline,'') AS timestamptz),NULLIF(@months,0),NULLIF(@hours,0),@known,@requirements,
                    NULLIF(@budget,0),NULLIF(@currency,''),@tax,@basis,@url,@reference,now()+make_interval(days=>@days),@actor,CAST(@facts AS jsonb))
                RETURNING id
                """,ct,("id",id),("source",policy.SourceId),("policy",policy.PolicyId),("key",row.RecordKey),
                ("title",row.Title),("issuer",row.Issuer),("region",row.RegionCode),("city",row.City),("sector",row.SectorCode),
                ("cpv",row.CpvCode??""),("deadline",row.DeadlineUtc?.ToString("O",System.Globalization.CultureInfo.InvariantCulture)??""),
                ("months",row.ContractMonths??0),("hours",row.WeeklyHours??0m),("known",row.RequirementsKnown),("requirements",row.Requirements.ToArray()),
                ("budget",row.PublishedBudget??0m),("currency",row.Currency??""),("tax",row.TaxBasis),("basis",row.BudgetBasis),
                ("url",row.SourceUrl),("reference",row.SourceReference),("days",policy.Days),("actor",actor),("facts",facts)))!;
            await Execute(c,tx,"""
                INSERT INTO auftragfinder.events(opportunity_id,evidence_id,revision,event_type,status,qualification,contact_blocked,reason,actor)
                SELECT id,@evidence,revision,'import',status,'unknown',contact_blocked,'Geprüfter synthetischer Beleg',@actor FROM auftragfinder.opportunities WHERE id=@id;
                INSERT INTO auftragfinder.alerts(opportunity_id,evidence_id,type)
                SELECT id,evidence_id,@type FROM auftragfinder.scored_opportunities WHERE id=@id AND eligibility<>'excluded'
                ON CONFLICT(evidence_id,type) DO NOTHING;
                """,ct,("id",id),("evidence",evidence),("actor",actor),("type",existing==0?"new_opportunity":"updated_opportunity"));
        }
        await tx.CommitAsync(ct);return new(created,updated,repeated);
    }

    public async Task<OpportunityPage<OpportunityView>> ListAsync(string? region,string? eligibility,string? status,int page,int size,CancellationToken ct)
    {
        RequireEnabled();OpportunityRules.ValidatePage(page,size);
        string regionCode=OpportunityRules.Optional(region,40)??"";
        string fit=OpportunityRules.Optional(eligibility,20)??"";
        string state=OpportunityRules.Optional(status,24)??"";
        if(fit is not ("" or "eligible" or "review" or "excluded")||state is not ("" or "new" or "review" or "shortlisted" or "submitted" or "won" or "lost" or "ignored"))
            throw Invalid("Unbekannter Filter.");
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        if(regionCode!=""&&await Scalar(c,tx,"SELECT EXISTS(SELECT 1 FROM auftragfinder.regions WHERE code=@region)",ct,("region",regionCode)) is not true)
            throw Invalid("Unbekannte Region.");
        const string from="""
            FROM auftragfinder.scored_opportunities WHERE (@region='' OR region_code=@region)
                AND (@fit='' OR eligibility=@fit) AND (@state='' OR status=@state)
            """;
        (string,object)[] p=[("region",regionCode),("fit",fit),("state",state),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,p))!;
        var rows=await Query(c,tx,"SELECT "+Columns+" "+from+
            " ORDER BY CASE eligibility WHEN 'eligible' THEN 0 WHEN 'review' THEN 1 ELSE 2 END,total DESC,region_points DESC,deadline_utc NULLS LAST,id LIMIT @limit OFFSET @offset",
            ReadView,ct,p);
        await tx.CommitAsync(ct);return new(page,size,total,rows);
    }
    public async Task<OpportunityView> GetAsync(long id,CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);return await Current(c,null,id,ct);
    }

    public async Task QualifyAsync(long id,OpportunityQualificationRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        if(request.Qualification is not ("unknown" or "met" or "not_met")||request.Revision<0)throw Invalid("Ungültige Teilnahmeprüfung.");
        var reason=OpportunityRules.Clean(request.Reason,250);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var row=await Current(c,tx,id,ct);CheckRevision(row,request.EvidenceId,request.Revision);
        if(request.Qualification=="met"&&!row.RequirementsKnown)throw Conflict("Unbekannte Anforderungen zuerst anhand des Belegs klären.");
        await Execute(c,tx,"""
            INSERT INTO auftragfinder.qualifications(evidence_id,qualification,actor,reason) VALUES(@evidence,@qualification,@actor,@reason)
            ON CONFLICT(evidence_id) DO UPDATE SET qualification=EXCLUDED.qualification,actor=EXCLUDED.actor,reason=EXCLUDED.reason,updated_at_utc=now();
            UPDATE auftragfinder.opportunities SET revision=revision+1 WHERE id=@id;
            INSERT INTO auftragfinder.events(opportunity_id,evidence_id,revision,event_type,status,qualification,contact_blocked,reason,actor)
            SELECT id,@evidence,revision,'qualify',status,@qualification,contact_blocked,@reason,@actor FROM auftragfinder.opportunities WHERE id=@id
            """,ct,("id",id),("evidence",row.EvidenceId),("qualification",request.Qualification),("actor",actor),("reason",reason));
        await tx.CommitAsync(ct);
    }
    public async Task SetStatusAsync(long id,OpportunityStatusRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        var reason=OpportunityRules.Clean(request.Reason,250);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var row=await Current(c,tx,id,ct);CheckRevision(row,request.EvidenceId,request.Revision);OpportunityRules.ValidateTransition(row,request);
        await Execute(c,tx,"""
            UPDATE auftragfinder.opportunities SET status=@status,contact_blocked=@blocked,revision=revision+1 WHERE id=@id;
            INSERT INTO auftragfinder.events(opportunity_id,evidence_id,revision,event_type,status,qualification,contact_blocked,reason,actor)
            SELECT id,@evidence,revision,'status',status,@qualification,contact_blocked,@reason,@actor FROM auftragfinder.opportunities WHERE id=@id
            """,ct,("id",id),("evidence",row.EvidenceId),("status",request.Status),("blocked",request.ContactBlocked),
            ("qualification",row.Qualification),("reason",reason),("actor",actor));
        await tx.CommitAsync(ct);
    }
    public async Task<OpportunityPage<OpportunityEvent>> HistoryAsync(long id,int page,int size,CancellationToken ct)
    {
        RequireEnabled();OpportunityRules.ValidatePage(page,size);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await Current(c,tx,id,ct);
        const string from="""
            FROM auftragfinder.events ev JOIN auftragfinder.current_evidence e ON e.id=ev.evidence_id WHERE ev.opportunity_id=@id
            """;
        (string,object)[] p=[("id",id),("limit",size),("offset",(page-1)*size)];
        var count=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,p))!;
        var rows=await Query(c,tx,"SELECT ev.revision,ev.evidence_id,ev.event_type,ev.status,ev.qualification,ev.contact_blocked,ev.reason,ev.created_at_utc "+from+
            " ORDER BY ev.revision DESC LIMIT @limit OFFSET @offset",
            r=>new OpportunityEvent(r.GetInt32(0),r.GetInt64(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetBoolean(5),r.GetString(6),r.GetDateTime(7)),ct,p);
        await tx.CommitAsync(ct);return new(page,size,count,rows);
    }
}
