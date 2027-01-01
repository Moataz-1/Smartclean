using System.Data;
using System.Text.Json;
using Npgsql;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.infrastructure.Repositories.MarketIntelligence;

public sealed partial class MarketIntelligenceRepository
{
    private const string WorkflowFields = """
        ["name","sector","website","service","label","city","region","review_stars","review_categories","offer","lead_assessment","email","phone"]
        """;

    private void RequireSyntheticWorkflow()
    {
        if (!WorkflowSettings.AllowSyntheticImport) throw Forbidden();
    }

    private static string Region(string? region) => MarketInput.Clean(region,40,optional:true) ?? "";
    private static DateTime UtcNow() => DateTime.UtcNow;
    private static async Task ValidateRegion(NpgsqlConnection c,NpgsqlTransaction tx,string region,CancellationToken ct)
    {
        if (region.Length>0 && await Scalar(c,tx,"SELECT EXISTS(SELECT 1 FROM marketintelligence.regions WHERE code=@region AND enabled)",
            ct,("region",region)) is not true) throw new MarketFailure(400,"Unbekannte Region.");
    }

    private async Task<MarketRecordedEvidence> RecordEvidenceAsync(
        MarketEvidenceRequest e,string kind,string field,string facts,string actor,long? leadId,
        Func<NpgsqlConnection,NpgsqlTransaction,long,Task> insert,CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        ValidateActor(actor);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(ct);
        var source=await Scalar(c,tx,"SELECT id FROM marketintelligence.sources WHERE code='synthetic' AND enabled FOR UPDATE",ct);
        if (source is not int sourceId) throw Forbidden();
        var policies=await Query(c,tx,"""
            SELECT source_id,id,max_retention_days FROM
                (SELECT * FROM marketintelligence.source_policies WHERE source_id=@source ORDER BY version DESC LIMIT 1) p
            WHERE decision='approved' AND allow_collection AND allow_storage AND allow_derived_analysis
                AND valid_until_utc>now() AND permitted_fields @> CAST(@fields AS jsonb)
            """,r=>new Policy(r.GetInt32(0),r.GetInt64(1),r.GetInt32(2)),ct,("source",sourceId),
            ("fields",JsonSerializer.Serialize(field.Split(','))));
        if (policies.Count!=1) throw Forbidden();
        var policy=policies[0];
        await Scalar(c,tx,"SELECT pg_advisory_xact_lock(182761,1)",ct);
        var visible=await Scalar(c,tx,"""
            SELECT EXISTS(
                SELECT 1 FROM marketintelligence.current_sites st
                JOIN marketintelligence.current_organizations o ON o.id=st.organization_id
                JOIN marketintelligence.current_evidence ev ON ev.id=st.evidence_id AND ev.source_id=@source
                WHERE st.id=@site AND o.id=@org
                AND ((@lead=0 AND EXISTS(SELECT 1 FROM marketintelligence.competitors cp WHERE cp.organization_id=o.id))
                  OR (@lead>0 AND EXISTS(SELECT 1 FROM marketintelligence.leads ld WHERE ld.id=@lead AND ld.site_id=st.id))))
            """,ct,("site",e.SiteId),("org",e.OrganizationId),("source",sourceId),("lead",leadId??0L));
        if (visible is not true) throw Missing();
        var existing=await Query(c,tx,"""
            SELECT id, facts=CAST(@facts AS jsonb) AND source_policy_id=@policy AND kind=@kind
                AND organization_id=@org AND site_id=@site AND status='verified' AND expires_at_utc>now()
            FROM marketintelligence.evidence WHERE source_id=@source AND record_key=@key
            """,r=>(Id:r.GetInt64(0),Equal:r.GetBoolean(1)),ct,("facts",facts),("policy",policy.PolicyId),("kind",kind),
            ("org",e.OrganizationId),("site",e.SiteId),("source",sourceId),("key",e.RecordKey.ToString("D")));
        if (existing.Count>0)
        {
            if (!existing[0].Equal) throw Conflict("Belegkennung bereits mit anderen Daten verwendet.");
            return new(existing[0].Id,true);
        }
        var id=(long)(await Scalar(c,tx,"""
            INSERT INTO marketintelligence.evidence
            (organization_id,site_id,source_id,source_policy_id,kind,imported_by,record_key,source_reference,observed_at_utc,expires_at_utc,status,facts)
            VALUES(@org,@site,@source,@policy,@kind,@actor,@key,@reference,@observed,
                now()+make_interval(days=>@days),'verified',CAST(@facts AS jsonb)) RETURNING id
            """,ct,("org",e.OrganizationId),("site",e.SiteId),("source",sourceId),("policy",policy.PolicyId),
            ("kind",kind),("actor",actor),("key",e.RecordKey.ToString("D")),("reference",e.SourceReference),
            ("observed",e.ObservedAt.UtcDateTime),("days",policy.RetentionDays),("facts",facts)))!;
        await insert(c,tx,id);
        await tx.CommitAsync(ct);
        return new(id,false);
    }

    public Task<MarketRecordedEvidence> RecordReviewAsync(MarketReviewRequest request,string actor,CancellationToken ct)
    {
        request=MarketWorkflow.Validate(request);
        return RecordEvidenceAsync(request.Evidence,"review","review_stars,review_categories",JsonSerializer.Serialize(request,JsonOptions),actor,null,
            async (c,tx,id)=>{ await Execute(c,tx,"""
                INSERT INTO marketintelligence.review_signals(evidence_id,stars,categories) VALUES(@id,@stars,@categories)
                """,ct,("id",id),("stars",request.Stars),("categories",request.Categories.ToArray())); },ct);
    }

    public Task<MarketRecordedEvidence> RecordOfferAsync(MarketOfferRequest request,string actor,CancellationToken ct)
    {
        request=MarketWorkflow.Validate(request);
        return RecordEvidenceAsync(request.Evidence,"offer","offer",JsonSerializer.Serialize(request,JsonOptions),actor,null,
            async (c,tx,id)=>{ await Execute(c,tx,"""
                INSERT INTO marketintelligence.offer_observations
                (evidence_id,service,amount,currency,tax_basis,price_basis,interval_code,area_square_meters,contract_months)
                VALUES(@id,@service,NULLIF(@amount,0),@currency,@tax,@basis,@interval,NULLIF(@area,0),NULLIF(@months,0))
                """,ct,("id",id),("service",request.Service),("amount",request.Amount??0m),("currency",request.Currency),
                ("tax",request.TaxBasis),("basis",request.PriceBasis),("interval",request.Interval),
                ("area",request.AreaSquareMeters??0m),("months",request.ContractMonths??0)); },ct);
    }

    public Task<MarketRecordedEvidence> RecordAssessmentAsync(long leadId,MarketLeadAssessmentRequest request,string actor,CancellationToken ct)
    {
        request=MarketWorkflow.Validate(request);
        return RecordEvidenceAsync(request.Evidence,"market_fact",request.PublicBusinessEmail is not null || request.PublicBusinessPhone is not null ? "lead_assessment,email,phone" : "lead_assessment",JsonSerializer.Serialize(new { leadId,request },JsonOptions),actor,leadId,
            async (c,tx,id)=>{ await Execute(c,tx,"""
                INSERT INTO marketintelligence.lead_assessments(evidence_id,lead_id,need,capacity_fit,public_business_email,public_business_phone)
                VALUES(@id,@lead,@need,@fit,NULLIF(@email,''),NULLIF(@phone,''))
                """,ct,("id",id),("lead",leadId),("need",request.Need),("fit",request.CapacityFit),
                ("email",request.PublicBusinessEmail??""),("phone",request.PublicBusinessPhone??"")); },ct);
    }

    private const string EvidenceFrom = """
        FROM marketintelligence.analysis_evidence e
        JOIN marketintelligence.sources src ON src.id=e.source_id AND src.code='synthetic'
        JOIN marketintelligence.current_sites st ON st.id=e.site_id
        JOIN marketintelligence.regions r ON r.id=st.region_id AND r.enabled
        """;
    private const string RegionFilter = " WHERE (@region='' OR r.code=@region) ";
    private const string DateFilter = """
        AND e.observed_at_utc >= (CAST(@from AS date)::timestamp AT TIME ZONE 'Europe/Berlin')
        AND e.observed_at_utc < (CAST(@to AS date)::timestamp AT TIME ZONE 'Europe/Berlin')
        """;

    public async Task<MarketPage<MarketReviewSignal>> ReviewsAsync(string? region,int page,int size,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); ValidatePage(page,size);
        string code=Region(region);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await ValidateRegion(c,tx,code,ct);
        var from=EvidenceFrom+" JOIN marketintelligence.review_signals rs ON rs.evidence_id=e.id "+RegionFilter;
        (string,object)[] p=[("region",code),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,p))!;
        var rows=await Query(c,tx,"""
            SELECT e.id,e.organization_id,e.site_id,rs.stars,rs.categories,e.observed_at_utc,e.source_reference,e.expires_at_utc
            """+" "+from+" ORDER BY e.observed_at_utc DESC,e.id DESC LIMIT @limit OFFSET @offset",
            r=>new MarketReviewSignal(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetInt32(3),r.GetFieldValue<string[]>(4),
                r.GetDateTime(5),r.GetString(6),r.GetDateTime(7)),ct,p);
        await tx.CommitAsync(ct);
        return new(page,size,total,rows);
    }

    public async Task<MarketPage<MarketOfferObservation>> OffersAsync(string? region,int page,int size,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); ValidatePage(page,size);
        string code=Region(region);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await ValidateRegion(c,tx,code,ct);
        var from=EvidenceFrom+" JOIN marketintelligence.offer_observations ob ON ob.evidence_id=e.id "+RegionFilter;
        (string,object)[] p=[("region",code),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,p))!;
        var rows=await Query(c,tx,"""
            SELECT e.id,e.organization_id,e.site_id,ob.service,ob.amount,ob.currency,ob.tax_basis,ob.price_basis,ob.interval_code,
                ob.area_square_meters,ob.contract_months,e.observed_at_utc,e.source_reference,e.expires_at_utc
            """+" "+from+" ORDER BY e.observed_at_utc DESC,e.id DESC LIMIT @limit OFFSET @offset",
            r=>new MarketOfferObservation(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3),
                r.IsDBNull(4)?null:r.GetDecimal(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8),
                r.IsDBNull(9)?null:r.GetDecimal(9),r.IsDBNull(10)?null:r.GetInt32(10),
                r.GetDateTime(11),r.GetString(12),r.GetDateTime(13)),ct,p);
        await tx.CommitAsync(ct);
        return new(page,size,total,rows);
    }

    private static async Task<MarketAnalysis> Analysis(NpgsqlConnection c,NpgsqlTransaction tx,string region,DateOnly from,
        DateOnly to,CancellationToken ct)
    {
        var sql=EvidenceFrom+" JOIN marketintelligence.review_signals rs ON rs.evidence_id=e.id "+RegionFilter+DateFilter;
        (string,object)[] p=[("region",region),("from",from),("to",to)];
        var counts=await Query(c,tx,"SELECT count(*),count(DISTINCT e.organization_id) "+sql,
            r=>(Sample:r.GetInt64(0),Companies:r.GetInt64(1)),ct,p);
        var categories=await Query(c,tx,"SELECT category,count(*),array_agg(id ORDER BY id DESC) FILTER(WHERE row_number<=50) FROM (SELECT id,category,row_number() OVER(PARTITION BY category ORDER BY id DESC) AS row_number FROM (SELECT e.id,unnest(rs.categories) AS category "+sql+
            ") raw) x GROUP BY category ORDER BY count(*) DESC, category",
            r=>new MarketCategoryCount(r.GetString(0),r.GetInt64(1),MarketWorkflow.Recommendation(r.GetString(0)),r.GetFieldValue<long[]>(2)),ct,p);
        return new(region,from,to,counts[0].Sample,counts[0].Companies,categories,UtcNow());
    }

    public async Task<MarketAnalysis> AnalyzeMarketAsync(string? region,DateOnly from,DateOnly toExclusive,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); MarketWorkflow.ValidateWindow(from,toExclusive);
        var code=Region(region);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await ValidateRegion(c,tx,code,ct);
        var result=await Analysis(c,tx,code,from,toExclusive,ct);
        await tx.CommitAsync(ct); return result;
    }

    // One score per site; latest assessment is selected before checking its validity (no stale fallback).
    private const string ScoredLeads = """
        WITH base AS (
            SELECT ld.id,ld.organization_id,ld.site_id,o.name,st.city,r.code region_code,CASE WHEN NOT ld.contact_blocked THEN o.website END website,ld.status,ld.contact_blocked,
                ld.revision,st.evidence_id business_evidence_id,ld.created_at_utc,
                CASE WHEN sec.targeted THEN 25 ELSE 0 END sector,
                CASE r.priority WHEN 1 THEN 20 WHEN 2 THEN 15 WHEN 3 THEN 10 WHEN 4 THEN 5 ELSE 0 END geography,
                CASE WHEN ae.id IS NOT NULL AND assessment.need='confirmed' THEN 25 ELSE 0 END need,
                CASE WHEN ae.id IS NOT NULL AND assessment.capacity_fit='fit' THEN 15 ELSE 0 END capacity,
                CASE WHEN be.retrieved_at_utc>=now()-interval '30 days' THEN 15
                     WHEN be.retrieved_at_utc>=now()-interval '60 days' THEN 10 ELSE 5 END freshness,
                ae.id assessment_evidence_id,
                CASE WHEN ae.id IS NOT NULL AND NOT ld.contact_blocked THEN assessment.public_business_email END public_business_email,
                CASE WHEN ae.id IS NOT NULL AND NOT ld.contact_blocked THEN assessment.public_business_phone END public_business_phone,
                CASE WHEN ae.id IS NOT NULL THEN assessment.need ELSE 'unknown' END need_status,
                CASE WHEN ae.id IS NOT NULL THEN assessment.capacity_fit ELSE 'unknown' END capacity_status,
                be.source_reference business_reference,ae.source_reference assessment_reference
            FROM marketintelligence.leads ld
            JOIN marketintelligence.current_organizations o ON o.id=ld.organization_id
            JOIN marketintelligence.current_sites st ON st.id=ld.site_id
            JOIN marketintelligence.current_evidence be ON be.id=st.evidence_id
            JOIN marketintelligence.source_policies bp ON bp.id=be.source_policy_id AND bp.allow_derived_analysis
            JOIN marketintelligence.sources src ON src.id=be.source_id AND src.code='synthetic'
            JOIN marketintelligence.regions r ON r.id=st.region_id AND r.enabled
            JOIN marketintelligence.sectors sec ON sec.code=o.sector_code AND sec.targeted
            LEFT JOIN LATERAL (SELECT a.* FROM marketintelligence.lead_assessments a
                WHERE a.lead_id=ld.id ORDER BY a.evidence_id DESC LIMIT 1) assessment ON true
            LEFT JOIN marketintelligence.analysis_evidence ae ON ae.id=assessment.evidence_id
            WHERE (@region='' OR r.code=@region)
                AND NOT EXISTS(SELECT 1 FROM marketintelligence.competitors cp WHERE cp.organization_id=o.id)
        ), scored AS (
            SELECT *,sector+geography+need+capacity+freshness total FROM base
        )
        """;

    public async Task<MarketLeadPage> LeadsAsync(string? region,int page,int size,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); ValidatePage(page,size); var code=Region(region);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await ValidateRegion(c,tx,code,ct);
        (string,object)[] p=[("region",code),("limit",size),("offset",(page-1)*size)];
        var counts=await Query(c,tx,ScoredLeads+" SELECT count(*),count(DISTINCT organization_id) FROM scored",
            r=>(Sites:r.GetInt64(0),Companies:r.GetInt64(1)),ct,p);
        var rows=await Query(c,tx,ScoredLeads+"""
             SELECT id,organization_id,site_id,name,city,region_code,website,status,contact_blocked,revision,
                    sector,geography,need,capacity,freshness,total,business_evidence_id,assessment_evidence_id,
                    public_business_email,public_business_phone,need_status,capacity_status,business_reference,assessment_reference
             FROM scored ORDER BY contact_blocked, total DESC,geography DESC,id LIMIT @limit OFFSET @offset
            """,r=>new MarketLead(r.GetInt64(0),r.GetInt64(1),r.GetInt64(2),r.GetString(3),r.GetString(4),r.GetString(5),
                NullableString(r,6),r.GetString(7),r.GetBoolean(8),r.GetInt32(9),
                new MarketLeadScore("v1",r.GetInt32(10),r.GetInt32(11),r.GetInt32(12),r.GetInt32(13),r.GetInt32(14),
                    r.GetInt32(15),r.GetBoolean(8)?"blocked":r.GetInt32(15)>=80?"high":r.GetInt32(15)>=60?"medium":"low",r.GetInt64(16),
                    r.IsDBNull(17)?null:r.GetInt64(17)),NullableString(r,18),NullableString(r,19),r.GetString(20),r.GetString(21),
                    r.GetString(22),NullableString(r,23)),ct,p);
        await tx.CommitAsync(ct);
        return new(page,size,counts[0].Sites,counts[0].Companies,rows);
    }

    private static async Task<bool> IsLeadVisible(NpgsqlConnection c,NpgsqlTransaction tx,long id,CancellationToken ct) =>
        await Scalar(c,tx,ScoredLeads+" SELECT EXISTS(SELECT 1 FROM scored WHERE id=@id)",ct,("region",""),("id",id)) is true;

    public async Task ChangeLeadStatusAsync(long leadId,MarketLeadStatusRequest request,string actor,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); ValidateActor(actor); request=MarketWorkflow.Validate(request);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(ct);
        await Scalar(c,tx,"SELECT id FROM marketintelligence.sources WHERE code='synthetic' FOR UPDATE",ct);
        if (!await IsLeadVisible(c,tx,leadId,ct)) throw Missing();
        var rows=await Query(c,tx,"SELECT status,contact_blocked,revision FROM marketintelligence.leads WHERE id=@id FOR UPDATE",
            r=>(Status:r.GetString(0),Blocked:r.GetBoolean(1),Revision:r.GetInt32(2)),ct,("id",leadId));
        if (rows.Count!=1) throw Missing();
        var row=rows[0];
        if (row.Revision!=request.Revision) throw Conflict("Akquisestatus wurde zwischenzeitlich geändert.");
        MarketWorkflow.ValidateTransition(row.Status,row.Blocked,request);
        await Execute(c,tx,"""
            UPDATE marketintelligence.leads SET status=@status,contact_blocked=@blocked,revision=revision+1 WHERE id=@id;
            INSERT INTO marketintelligence.lead_events(lead_id,revision,status,contact_blocked,reason,actor)
                VALUES(@id,@revision+1,@status,@blocked,@reason,@actor);
            """,ct,("status",request.Status),("blocked",request.ContactBlocked),("id",leadId),("revision",request.Revision),
            ("reason",request.Reason),("actor",actor));
        await tx.CommitAsync(ct);
    }

    public async Task<MarketPage<MarketLeadEvent>> LeadHistoryAsync(long leadId,int page,int size,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); ValidatePage(page,size);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        if (!await IsLeadVisible(c,tx,leadId,ct)) throw Missing();
        (string,object)[] p=[("id",leadId),("limit",size),("offset",(page-1)*size)];
        var count=(long)(await Scalar(c,tx,"SELECT count(*) FROM marketintelligence.lead_events WHERE lead_id=@id",ct,p))!;
        var rows=await Query(c,tx,"""
            SELECT revision,status,contact_blocked,reason,created_at_utc FROM marketintelligence.lead_events
            WHERE lead_id=@id ORDER BY revision DESC LIMIT @limit OFFSET @offset
            """,r=>new MarketLeadEvent(r.GetInt32(0),r.GetString(1),r.GetBoolean(2),r.GetString(3),r.GetDateTime(4)),ct,p);
        await tx.CommitAsync(ct); return new(page,size,count,rows);
    }

    public async Task<MarketReport> ReportAsync(string period,DateOnly start,string? region,CancellationToken ct)
    {
        RequireSyntheticWorkflow(); var end=MarketWorkflow.ReportEnd(period,start); var code=Region(region);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await ValidateRegion(c,tx,code,ct);
        (string,object)[] p=[("region",code),("from",start),("to",end)];
        var leadCounts=await Query(c,tx,ScoredLeads+"""
            SELECT count(DISTINCT organization_id),
                count(DISTINCT organization_id) FILTER(WHERE created_at_utc >= (CAST(@from AS date)::timestamp AT TIME ZONE 'Europe/Berlin')
                    AND created_at_utc < (CAST(@to AS date)::timestamp AT TIME ZONE 'Europe/Berlin')),
                count(DISTINCT organization_id) FILTER(WHERE status NOT IN ('won','lost') AND NOT contact_blocked),
                count(DISTINCT organization_id) FILTER(WHERE total>=80 AND status NOT IN ('won','lost') AND NOT contact_blocked)
            FROM scored
            """,r=>(All:r.GetInt64(0),New:r.GetInt64(1),Open:r.GetInt64(2),High:r.GetInt64(3)),ct,p);
        var analysis=await Analysis(c,tx,code,start,end,ct);
        // Only comparable, complete price bases are aggregated; unknown values remain in the individual list.
        var offers=await Query(c,tx,"""
            SELECT ob.service,ob.currency,ob.tax_basis,ob.price_basis,ob.interval_code,ob.area_square_meters,ob.contract_months,
                count(*),min(ob.amount),max(ob.amount),round(avg(ob.amount),2)
            """+" "+EvidenceFrom+" JOIN marketintelligence.offer_observations ob ON ob.evidence_id=e.id "+RegionFilter+DateFilter+"""
             AND ob.amount IS NOT NULL AND ob.tax_basis<>'unknown' AND ob.price_basis<>'unknown' AND ob.interval_code<>'unknown'
             GROUP BY ob.service,ob.currency,ob.tax_basis,ob.price_basis,ob.interval_code,ob.area_square_meters,ob.contract_months
             ORDER BY count(*) DESC,ob.service,ob.currency,ob.tax_basis,ob.price_basis,ob.interval_code,ob.area_square_meters,ob.contract_months
             LIMIT 100
            """,r=>new MarketOfferComparison(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),
                r.IsDBNull(5)?null:r.GetDecimal(5),r.IsDBNull(6)?null:r.GetInt32(6),r.GetInt64(7),r.GetDecimal(8),r.GetDecimal(9),r.GetDecimal(10)),
                ct,p);
        await tx.CommitAsync(ct);
        var counts=leadCounts[0];
        return new(period,start,end,code,counts.All,counts.New,counts.Open,counts.High,analysis,offers,UtcNow());
    }

    public async Task<MarketRetentionResult> RetainAsync(CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(ct);
        var source=await Scalar(c,tx,"SELECT id FROM marketintelligence.sources WHERE code='synthetic' FOR UPDATE",ct);
        if (source is not int sourceId) throw Missing();
        await Scalar(c,tx,"SELECT pg_advisory_xact_lock(182761,1)",ct);
        // Capture candidates before deletion. Delete expired/revoked evidence and older records that would
        // otherwise become visible when the latest business fact/assessment is removed.
        await Execute(c,tx,"""
            CREATE TEMP TABLE mi_synthetic_orgs ON COMMIT DROP AS
            SELECT DISTINCT organization_id AS id FROM marketintelligence.evidence WHERE source_id=@source
            UNION SELECT organization_id FROM marketintelligence.source_identities WHERE source_id=@source;
            CREATE TEMP TABLE mi_purge ON COMMIT DROP AS
            SELECT e.id FROM marketintelligence.evidence e WHERE e.source_id=@source AND
            (NOT EXISTS(SELECT 1 FROM marketintelligence.current_evidence ce WHERE ce.id=e.id)
             OR NOT EXISTS(SELECT 1 FROM marketintelligence.current_organizations o WHERE o.id=e.organization_id)
             OR (e.site_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM marketintelligence.current_sites s WHERE s.id=e.site_id))
             OR (e.kind<>'business_fact' AND NOT EXISTS(SELECT 1 FROM marketintelligence.analysis_evidence ae WHERE ae.id=e.id))
             OR EXISTS(SELECT 1 FROM marketintelligence.lead_assessments a
                WHERE a.evidence_id=e.id AND EXISTS(SELECT 1 FROM marketintelligence.lead_assessments newer
                  WHERE newer.lead_id=a.lead_id AND newer.evidence_id>a.evidence_id AND
                  NOT EXISTS(SELECT 1 FROM marketintelligence.analysis_evidence ae WHERE ae.id=newer.evidence_id))));
            DELETE FROM marketintelligence.field_evidence WHERE evidence_id IN(SELECT id FROM mi_purge);
            """,ct,("source",sourceId));
        var evidence=await Execute(c,tx,"DELETE FROM marketintelligence.evidence WHERE id IN(SELECT id FROM mi_purge)",ct);
        // The orphaned sites contain no evidence. Leads and their internal history cascade with the site.
        var sites=await Execute(c,tx,"""
            DELETE FROM marketintelligence.organization_sites st WHERE st.organization_id IN(SELECT id FROM mi_synthetic_orgs)
            AND NOT EXISTS(SELECT 1 FROM marketintelligence.evidence e WHERE e.site_id=st.id)
            AND NOT EXISTS(SELECT 1 FROM marketintelligence.field_evidence f WHERE f.site_id=st.id)
            """,ct);
        await Execute(c,tx,"""
            DELETE FROM marketintelligence.source_identities i WHERE i.source_id=@source AND
              (i.expires_at_utc<=now() OR NOT EXISTS(SELECT 1 FROM marketintelligence.current_organizations o WHERE o.id=i.organization_id));
            DELETE FROM marketintelligence.competitors cp WHERE cp.organization_id IN(SELECT id FROM mi_synthetic_orgs)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.evidence e WHERE e.organization_id=cp.organization_id)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.organization_sites st WHERE st.organization_id=cp.organization_id)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.source_identities i WHERE i.organization_id=cp.organization_id);
            """,ct,("source",sourceId));
        var orgs=await Execute(c,tx,"""
            DELETE FROM marketintelligence.organizations o WHERE o.id IN(SELECT id FROM mi_synthetic_orgs)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.evidence e WHERE e.organization_id=o.id)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.organization_sites st WHERE st.organization_id=o.id)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.source_identities i WHERE i.organization_id=o.id)
              AND NOT EXISTS(SELECT 1 FROM marketintelligence.competitors cp WHERE cp.organization_id=o.id)
            """,ct);
        await tx.CommitAsync(ct);
        return new(evidence,sites,orgs);
    }

    public async Task<MarketSchedule> GetScheduleAsync(CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        await using var c=await OpenAsync(ct);
        var result=await Query(c,null,"SELECT enabled,weekday,hour FROM marketintelligence.schedule",
            r=>new MarketSchedule(r.GetBoolean(0),r.GetInt32(1),r.GetInt32(2)),ct);
        return result.Single();
    }

    public async Task SetScheduleAsync(MarketScheduleRequest request,CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        if (request.Weekday is <0 or >6 || request.Hour is <0 or >23) throw new MarketFailure(400,"Ungültiger Wochenplan.");
        await using var c=await OpenAsync(ct);
        await Execute(c,null,"UPDATE marketintelligence.schedule SET enabled=@enabled,weekday=@day,hour=@hour",
            ct,("enabled",request.Enabled),("day",request.Weekday),("hour",request.Hour));
    }

    public async Task<MarketCollectionRun?> RunWeeklyAsync(DateTime utcNow,CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        var local=TimeZoneInfo.ConvertTimeFromUtc(utcNow,TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        var date=DateOnly.FromDateTime(local); var start=MarketWorkflow.WeekStart(date);
        var schedule=await GetScheduleAsync(ct);
        var dayOffset=((schedule.Weekday+6)%7);
        var due=start.AddDays(dayOffset).ToDateTime(new TimeOnly(schedule.Hour,0));
        if (!schedule.Enabled || local<due) return null;
        // Local synthetic collection only. Stable fixture keys, transactional retention,
        // and a unique completion event make interrupted runs safe to retry.
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(ct);
        await Scalar(c,tx,"SELECT pg_advisory_xact_lock(182761,2)",ct);
        var existing=await Query(c,tx,"SELECT week_start,status,completed_at_utc,processed_records FROM marketintelligence.collection_runs WHERE week_start=@week",
            r=>new MarketCollectionRun(r.GetFieldValue<DateOnly>(0),r.GetString(1),r.GetDateTime(2),r.GetInt32(3)),ct,("week",start));
        if (existing.Count>0) return existing[0];
        await RetainAsync(ct);
        int processed=0;
        var sourceReady=await Scalar(c,tx,"""
            SELECT EXISTS(SELECT 1 FROM marketintelligence.sources s
                JOIN LATERAL (SELECT * FROM marketintelligence.source_policies p WHERE p.source_id=s.id ORDER BY version DESC LIMIT 1) p ON true
                WHERE s.code='synthetic' AND s.enabled AND p.decision='approved' AND p.allow_storage
                AND p.allow_collection AND p.allow_derived_analysis AND p.valid_until_utc>now())
            """,ct);
        if (sourceReady is true)
        {
            if (WorkflowSource.Code!="synthetic") throw Forbidden();
            var fixture=await WorkflowSource.CollectSyntheticWeekAsync(start,ct);
            if (fixture.SourceCode!="synthetic") throw Forbidden();
            // The import transaction re-checks source rights under lock; if revoked, the run is not recorded.
            var result=await ImportLeadsAsync(fixture,"synthetic-weekly-worker",ct);
            processed=result.CreatedRecords+result.RepeatedRecords;
        }
        // Generate local weekly report from current approved evidence; no stored stale derived snapshot.
        await ReportAsync("week",start.AddDays(-7),null,ct);
        var rows=await Query(c,tx,"""
            INSERT INTO marketintelligence.collection_runs(week_start,status,processed_records) VALUES(@week,@status,@processed)
            RETURNING week_start,status,completed_at_utc,processed_records
            """,r=>new MarketCollectionRun(r.GetFieldValue<DateOnly>(0),r.GetString(1),r.GetDateTime(2),r.GetInt32(3)),
            ct,("week",start),("status",processed>0?"synthetic_collection_completed":"local_checks_completed"),("processed",processed));
        await tx.CommitAsync(ct); return rows.Single();
    }
}
