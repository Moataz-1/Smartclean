using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Application.Services.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.MarketIntelligence;

public sealed partial class MarketIntelligenceRepository(
    AppDbContext context, MarketSettings settings, IMarketAnalysisProvider provider, IMarketDataSource? dataSource = null) : IMarketIntelligence
{
    private MarketSettings WorkflowSettings => settings;
    private IMarketDataSource WorkflowSource => dataSource ?? new SyntheticMarketDataSource();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string Fields = """["name","sector","website","service","label","city","region"]""";

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(context.Database.GetConnectionString());
        try { await connection.OpenAsync(ct); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static NpgsqlCommand Command(NpgsqlConnection c, NpgsqlTransaction? tx, string sql,
        params (string Name, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, c, tx) { CommandTimeout = 15 };
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static async Task<object?> Scalar(NpgsqlConnection c, NpgsqlTransaction? tx,
        string sql, CancellationToken ct, params (string, object)[] parameters)
    {
        await using var q = Command(c, tx, sql, parameters);
        return await q.ExecuteScalarAsync(ct);
    }

    private static async Task<int> Execute(NpgsqlConnection c, NpgsqlTransaction? tx,
        string sql, CancellationToken ct, params (string, object)[] parameters)
    {
        await using var q = Command(c, tx, sql, parameters);
        return await q.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<T>> Query<T>(NpgsqlConnection c, NpgsqlTransaction? tx,
        string sql, Func<NpgsqlDataReader, T> map, CancellationToken ct, params (string, object)[] parameters)
    {
        await using var q = Command(c, tx, sql, parameters);
        await using var reader = await q.ExecuteReaderAsync(ct);
        List<T> result = [];
        while (await reader.ReadAsync(ct)) result.Add(map(reader));
        return result;
    }

    private static string? NullableString(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static MarketFailure Conflict(string message) => new(409, message);
    private static MarketFailure Missing() => new(404, "Datensatz nicht gefunden.");
    private static MarketFailure Forbidden() => new(403, "Quelle oder Funktion nicht freigegeben.");

    private bool SourceEnabled(string code) => code switch
    {
        "synthetic" => settings.AllowSyntheticImport,
        "manual" => settings.AllowManualImport,
        _ => false
    };

    private static void ValidateActor(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 450) throw Forbidden();
    }

    public async Task<MarketCatalog> GetCatalogAsync(CancellationToken ct)
    {
        await using var c = await OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var regions = await Query(c, tx, """
            SELECT code,name,priority FROM marketintelligence.regions WHERE enabled ORDER BY priority
            """, r => new MarketRegion(r.GetString(0), r.GetString(1), r.GetInt32(2)), ct);
        var sectors = await Query(c, tx, """
            SELECT code,name,targeted FROM marketintelligence.sectors ORDER BY code
            """, r => new MarketSector(r.GetString(0), r.GetString(1), r.GetBoolean(2)), ct);
        var sources = await Query(c, tx, """
            SELECT s.code,s.name,s.enabled AND p.decision='approved' AND p.valid_until_utc>now(),
                p.decision,p.valid_until_utc
            FROM marketintelligence.sources s
            JOIN LATERAL (SELECT * FROM marketintelligence.source_policies
                WHERE source_id=s.id ORDER BY version DESC LIMIT 1) p ON true
            ORDER BY s.code
            """, r => new MarketSource(r.GetString(0), r.GetString(1),
                !r.IsDBNull(2) && r.GetBoolean(2) && SourceEnabled(r.GetString(0)), r.GetString(3),
                r.IsDBNull(4) ? null : r.GetDateTime(4)), ct);
        await tx.CommitAsync(ct);
        return new(regions, sectors, sources);
    }

    public async Task SetPolicyAsync(string sourceCode, MarketPolicyRequest request, string actor, CancellationToken ct)
    {
        ValidateActor(actor);
        if (sourceCode is not ("manual" or "synthetic") ||
            (request.AllowDerivedAnalysis && sourceCode != "synthetic") ||
            (request.Approved && (!SourceEnabled(sourceCode) || !request.ConfirmSourceRights)))
            throw Forbidden();
        if (request.RetentionDays is < 1 or > 90) throw new MarketFailure(400, "Aufbewahrung: 1 bis 90 Tage.");
        var terms = MarketInput.Clean(request.TermsReference, 700)!;
        await using var c = await OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var id = await Scalar(c, tx, """
            SELECT id FROM marketintelligence.sources WHERE code=@code FOR UPDATE
            """, ct, ("code",sourceCode));
        if (id is not int sourceId) throw Missing();
        await Execute(c, tx, """
            INSERT INTO marketintelligence.source_policies
                (source_id,version,decision,allow_collection,allow_storage,allow_derived_analysis,max_retention_days,
                 permitted_fields,terms_reference,reviewed_at_utc,reviewed_by,valid_until_utc)
            SELECT @id,max(version)+1,CASE WHEN @approved THEN 'approved' ELSE 'blocked' END,
                @approved,@approved,(@approved AND @derived),CASE WHEN @approved THEN @days ELSE NULL END,
                CASE WHEN @approved THEN CAST(@fields AS jsonb) ELSE '[]'::jsonb END,
                @terms,now(),@actor,now()+make_interval(days=>@days)
            FROM marketintelligence.source_policies WHERE source_id=@id;
            UPDATE marketintelligence.sources SET enabled=@approved WHERE id=@id;
            """, ct, ("id",sourceId),("approved",request.Approved),("days",request.RetentionDays),
            ("fields",request.AllowDerivedAnalysis ? WorkflowFields : Fields),("derived",request.AllowDerivedAnalysis),("terms",terms),("actor",actor));
        await tx.CommitAsync(ct);
    }

    private sealed record Policy(int SourceId, long PolicyId, int RetentionDays);

    public Task<MarketImportResult> ImportAsync(MarketImportRequest request, string actor, CancellationToken ct) =>
        ImportCoreAsync(request, actor, true, ct);

    public Task<MarketImportResult> ImportLeadsAsync(MarketImportRequest request, string actor, CancellationToken ct)
    {
        RequireSyntheticWorkflow();
        if (request.SourceCode != "synthetic") throw Forbidden();
        return ImportCoreAsync(request, actor, false, ct);
    }

    private async Task<MarketImportResult> ImportCoreAsync(MarketImportRequest request, string actor, bool competitor, CancellationToken ct)
    {
        ValidateActor(actor);
        request = MarketInput.Validate(request);
        if (!SourceEnabled(request.SourceCode)) throw Forbidden();
        await using var c = await OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        // Same lock as policy changes; bounded import batches are atomic.
        var id = await Scalar(c,tx,"""
            SELECT id FROM marketintelligence.sources WHERE code=@code AND enabled FOR UPDATE
            """,ct,("code",request.SourceCode));
        if (id is not int sourceId) throw Forbidden();
        var policies = await Query(c,tx,"""
            SELECT source_id,id,max_retention_days FROM (
              SELECT * FROM marketintelligence.source_policies WHERE source_id=@id ORDER BY version DESC LIMIT 1
            ) p WHERE decision='approved' AND allow_collection AND allow_storage
                AND valid_until_utc>now() AND (@competitor OR allow_derived_analysis) AND permitted_fields @> CAST(@fields AS jsonb)
            """,r=>new Policy(r.GetInt32(0),r.GetInt64(1),r.GetInt32(2)),ct,("id",sourceId),("fields",Fields),("competitor",competitor));
        if (policies.Count != 1) throw Forbidden();
        var policy = policies[0];
        var regions = (await Query(c,tx,"SELECT code,id FROM marketintelligence.regions WHERE enabled",
            r=>(r.GetString(0),r.GetInt32(1)),ct)).ToDictionary(x=>x.Item1,x=>x.Item2,StringComparer.Ordinal);
        var sectors = (await Query(c,tx,"SELECT code FROM marketintelligence.sectors WHERE @competitor OR targeted",
            r=>r.GetString(0),ct,("competitor",competitor))).ToHashSet(StringComparer.Ordinal);
        int created=0, repeated=0;
        // One source lock prevents concurrent source-identity or record duplication;
        // cross-source candidate races are also serialized by a transaction-scoped lock.
        await Scalar(c,tx,"SELECT pg_advisory_xact_lock(182761,1)",ct);
        foreach (var row in request.Rows)
        {
            if (!regions.TryGetValue(row.RegionCode,out var regionId) || !sectors.Contains(row.SectorCode))
                throw new MarketFailure(400,"Unbekannte Region oder Branche.");
            if (!competitor && row.Website is not null &&
                !new Uri(row.Website).Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase))
                throw new MarketFailure(400,"Für synthetische Akquise nur fiktive .invalid-Webseiten.");
            var normalized = MarketInput.NormalizeName(row.Name);
            if (normalized.Length is 0 or > 250) throw new MarketFailure(400,"Ungültiger Firmenname.");
            var facts = JsonSerializer.Serialize(row, JsonOptions);
            var recordKey = row.RecordKey.ToString("D");
            var externalKey = row.OrganizationKey.ToString("D");
            var previous = await Scalar(c,tx,"""
                SELECT facts=CAST(@facts AS jsonb) AND source_policy_id=@policy
                    AND expires_at_utc>now() AND status='verified' AND kind='business_fact'
                    AND ((@competitor AND EXISTS(SELECT 1 FROM marketintelligence.competitors cp WHERE cp.organization_id=evidence.organization_id))
                         OR (NOT @competitor AND EXISTS(SELECT 1 FROM marketintelligence.leads ld WHERE ld.site_id=evidence.site_id)))
                FROM marketintelligence.evidence WHERE source_id=@source AND record_key=@record
                """,ct,("facts",facts),("policy",policy.PolicyId),("source",sourceId),("record",recordKey),("competitor",competitor));
            if (previous is bool equal)
            {
                if (!equal) throw Conflict("Datensatzkennung bereits verwendet. Für eine neue Prüfung eine neue Kennung verwenden.");
                repeated++; continue;
            }
            var organization = await Scalar(c,tx,"""
                SELECT organization_id FROM marketintelligence.source_identities
                WHERE source_id=@source AND external_key=@key
                """,ct,("source",sourceId),("key",externalKey));
            long orgId;
            if (organization is long known)
            {
                orgId=known;
                // The organization identity is explicit; a new record can correct facts.
                await Execute(c,tx,"""
                    UPDATE marketintelligence.organizations SET name=@name,normalized_name=@normalized,
                        sector_code=@sector,website=NULLIF(@website,''),verification_state='verified',
                        verified_at_utc=now(),revision=revision+1 WHERE id=@org;
                    UPDATE marketintelligence.source_identities SET source_policy_id=@policy,
                        expires_at_utc=now()+make_interval(days=>@days)
                        WHERE source_id=@source AND external_key=@key;
                    """,ct,("name",row.Name),("normalized",normalized),("sector",row.SectorCode),("website",row.Website ?? ""),
                    ("org",orgId),("policy",policy.PolicyId),("days",policy.RetentionDays),("source",sourceId),("key",externalKey));
            }
            else
            {
                var candidate = await Scalar(c,tx,"""
                    SELECT EXISTS(SELECT 1 FROM marketintelligence.current_organizations o
                    JOIN marketintelligence.current_sites st ON st.organization_id=o.id
                    WHERE o.normalized_name=@name AND lower(st.city)=lower(@city))
                    """,ct,("name",normalized),("city",row.City));
                if (candidate is true) throw Conflict("Mögliche Dublette. Vor dem Import die Unternehmenskennung prüfen.");
                orgId=(long)(await Scalar(c,tx,"""
                    INSERT INTO marketintelligence.organizations
                        (name,normalized_name,sector_code,website,verification_state,verified_at_utc)
                    VALUES (@name,@normalized,@sector,NULLIF(@website,''),'verified',now()) RETURNING id
                    """,ct,("name",row.Name),("normalized",normalized),("sector",row.SectorCode),("website",row.Website ?? "")))!;
                await Execute(c,tx,"""
                    INSERT INTO marketintelligence.source_identities
                        (source_id,external_key,source_policy_id,organization_id,expires_at_utc)
                    VALUES (@source,@key,@policy,@org,now()+make_interval(days=>@days));
                        """,ct,("source",sourceId),("key",externalKey),("policy",policy.PolicyId),("org",orgId),("days",policy.RetentionDays));
            }
            if (competitor && await Scalar(c,tx,"SELECT EXISTS(SELECT 1 FROM marketintelligence.leads WHERE organization_id=@org)",
                ct,("org",orgId)) is true) throw Conflict("Akquise-Kandidat wird nicht automatisch als Wettbewerber aufgenommen.");
            if (competitor)
                await Execute(c,tx,"INSERT INTO marketintelligence.competitors(organization_id) VALUES(@org) ON CONFLICT DO NOTHING",
                    ct,("org",orgId));
            else if (await Scalar(c,tx,"SELECT EXISTS(SELECT 1 FROM marketintelligence.competitors WHERE organization_id=@org)",
                ct,("org",orgId)) is true) throw Conflict("Wettbewerber wird nicht automatisch als Akquise-Kandidat aufgenommen.");
            var allowedSite = await Scalar(c,tx,"""
                SELECT EXISTS(SELECT 1 FROM marketintelligence.organization_sites WHERE organization_id=@org AND site_key=@key)
                    OR (SELECT count(*) FROM marketintelligence.organization_sites WHERE organization_id=@org)<100
                """,ct,("org",orgId),("key",row.SiteKey));
            if (allowedSite is not true) throw Conflict("Maximal 100 Standorte je Wettbewerber.");
            var siteId=(long)(await Scalar(c,tx,"""
                INSERT INTO marketintelligence.organization_sites (organization_id,region_id,site_key,label,city,verified_at_utc)
                VALUES (@org,@region,@key,@label,@city,now())
                ON CONFLICT (organization_id,site_key) DO UPDATE SET region_id=EXCLUDED.region_id,
                    label=EXCLUDED.label,city=EXCLUDED.city,verified_at_utc=now() RETURNING id
                """,ct,("org",orgId),("region",regionId),("key",row.SiteKey),("label",row.SiteLabel),("city",row.City)))!;
            var evidenceId=(long)(await Scalar(c,tx,"""
                INSERT INTO marketintelligence.evidence
                    (organization_id,site_id,source_id,source_policy_id,kind,record_key,source_reference,
                     imported_by,expires_at_utc,status,facts)
                VALUES (@org,@site,@source,@policy,'business_fact',@record,@reference,@actor,
                    now()+make_interval(days=>@days),'verified',CAST(@facts AS jsonb)) RETURNING id
                """,ct,("org",orgId),("site",siteId),("source",sourceId),("policy",policy.PolicyId),("record",recordKey),
                ("reference",row.SourceReference),("actor",actor),("days",policy.RetentionDays),("facts",facts)))!;
            await Execute(c,tx,"""
                INSERT INTO marketintelligence.field_evidence(organization_id,site_id,evidence_id,field_key)
                SELECT @org,NULL,@id,field FROM unnest(ARRAY['name','sector','website','service']) AS field
                UNION ALL
                SELECT @org,@site,@id,field FROM unnest(ARRAY['label','city','region']) AS field
                """,ct,("org",orgId),("site",siteId),("id",evidenceId));
            if (!competitor)
            {
                var leadId=await Scalar(c,tx,"""
                    INSERT INTO marketintelligence.leads(organization_id,site_id) VALUES(@org,@site)
                    ON CONFLICT(site_id) DO NOTHING RETURNING id
                    """,ct,("org",orgId),("site",siteId));
                if (leadId is long lead)
                    await Execute(c,tx,"""
                        INSERT INTO marketintelligence.lead_events(lead_id,revision,status,contact_blocked,reason,actor)
                        VALUES(@lead,0,'new',false,'Geprüfte synthetische Erfassung',@actor)
                        """,ct,("lead",lead),("actor",actor));
            }
            created++;
        }
        await tx.CommitAsync(ct);
        return new(created,repeated);
    }

    private static void ValidatePage(int page,int size)
    {
        if (page is < 1 or > 10000 || size is < 1 or > 50)
            throw new MarketFailure(400,"Ungültige Seitengröße oder Seitennummer.");
    }

    public async Task<MarketPage<MarketCompetitor>> GetCompetitorsAsync(string? regionCode,bool? active,int page,int size,CancellationToken ct)
    {
        ValidatePage(page,size);
        if (regionCode is not null) MarketInput.Clean(regionCode,40);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        const string from="""
            FROM marketintelligence.current_organizations o
            JOIN marketintelligence.competitors a ON a.organization_id=o.id
            JOIN marketintelligence.current_evidence e ON e.id=o.evidence_id
            JOIN marketintelligence.sources src ON src.id=e.source_id
            JOIN LATERAL (
                SELECT count(*)::int AS sites,min(r.priority) AS priority FROM marketintelligence.current_sites st
                JOIN marketintelligence.regions r ON r.id=st.region_id AND r.enabled
                WHERE st.organization_id=o.id AND (@region='' OR r.code=@region)
            ) st ON st.sites>0
            WHERE (@active=-1 OR a.active=(@active=1))
                AND ((src.code='manual' AND @manual) OR (src.code='synthetic' AND @synthetic))
            """;
        (string,object)[] parameters=[("region",regionCode ?? ""),("active",active is null?-1:active.Value?1:0),
            ("manual",settings.AllowManualImport),("synthetic",settings.AllowSyntheticImport),("limit",size),("offset",(page-1)*size)];
        var total=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,parameters))!;
        var rows=await Query(c,tx,"""
            SELECT o.id,o.name,o.sector_code,o.website,e.facts->>'services',a.active,a.revision,st.sites,
                o.evidence_id,o.source_reference,o.expires_at_utc
            """+" "+from+" ORDER BY st.priority,o.normalized_name,o.id LIMIT @limit OFFSET @offset",
            r=>new MarketCompetitor(r.GetInt64(0),r.GetString(1),r.GetString(2),NullableString(r,3),NullableString(r,4),
            r.GetBoolean(5),r.GetInt32(6),r.GetInt32(7),r.GetInt64(8),r.GetString(9),r.GetDateTime(10)),ct,parameters);
        await tx.CommitAsync(ct);
        return new(page,size,total,rows);
    }

    private async Task<bool> IsVisible(NpgsqlConnection c,NpgsqlTransaction tx,long id,CancellationToken ct) =>
        await Scalar(c,tx,"""
            SELECT EXISTS(SELECT 1 FROM marketintelligence.current_organizations o
            JOIN marketintelligence.current_evidence e ON e.id=o.evidence_id
            JOIN marketintelligence.sources s ON s.id=e.source_id
            WHERE o.id=@id AND ((s.code='manual' AND @manual) OR (s.code='synthetic' AND @synthetic)))
            """,ct,("id",id),("manual",settings.AllowManualImport),("synthetic",settings.AllowSyntheticImport)) is true;

    public async Task<MarketPage<MarketSite>?> GetSitesAsync(long id,int page,int size,CancellationToken ct)
    {
        ValidatePage(page,size);
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        if (!await IsVisible(c,tx,id,ct)) return null;
        const string from="""
            FROM marketintelligence.current_sites st JOIN marketintelligence.regions r ON r.id=st.region_id AND r.enabled
            WHERE st.organization_id=@id
            """;
        var total=(long)(await Scalar(c,tx,"SELECT count(*) "+from,ct,("id",id)))!;
        var rows=await Query(c,tx,"SELECT st.id,st.label,st.city,r.code,st.evidence_id,st.source_reference,st.expires_at_utc "+from+
            " ORDER BY r.priority,st.label,st.id LIMIT @limit OFFSET @offset",
            r=>new MarketSite(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetInt64(4),r.GetString(5),r.GetDateTime(6)),
            ct,("id",id),("limit",size),("offset",(page-1)*size));
        await tx.CommitAsync(ct);
        return new(page,size,total,rows);
    }

    public async Task SetActiveAsync(long id,MarketCompetitorStatus request,CancellationToken ct)
    {
        await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(ct);
        if (!await IsVisible(c,tx,id,ct)) throw Missing();
        var changed=await Execute(c,tx,"""
            UPDATE marketintelligence.competitors SET active=@active,revision=revision+1
            WHERE organization_id=@id AND revision=@revision
            """,ct,("id",id),("active",request.Active),("revision",request.Revision));
        if (changed!=1) throw Conflict("Datensatz wurde zwischenzeitlich geändert.");
        await tx.CommitAsync(ct);
    }

    public async Task<MarketAiResult> AnalyzeFixtureAsync(Guid key,CancellationToken ct)
    {
        if (key==Guid.Empty) throw new MarketFailure(400,"Anfragekennung erforderlich.");
        if (provider.Code!="synthetic" || settings.SyntheticDailyLimit is <1 or >1000)
            throw Forbidden();
        await using var c=await OpenAsync(ct);
        await using (var tx=await c.BeginTransactionAsync(ct))
        {
            await Scalar(c,tx,"SELECT pg_advisory_xact_lock(hashtextextended(@key,0))",ct,("key",key.ToString("D")));
            var existing=await Query(c,tx,"""
                SELECT status,result::text FROM marketintelligence.ai_runs WHERE idempotency_key=@key
                """,r=>new MarketAiResult(r.GetString(0),r.IsDBNull(1)?null:SyntheticMarketAnalysisProvider.ValidateResult(r.GetString(1))),
                ct,("key",key));
            if (existing.Count==1) return existing[0];
            // All reservations, including provider errors and interrupted requests, count towards the limit.
            var date=DateOnly.ParseExact((string)(await Scalar(c,tx,"SELECT to_char(now() AT TIME ZONE 'Europe/Berlin','YYYY-MM-DD')",ct))!,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            await Execute(c,tx,"""
                INSERT INTO marketintelligence.ai_daily_quotas(provider,quota_date,request_limit)
                VALUES ('synthetic',@day,@limit) ON CONFLICT DO NOTHING
                """,ct,("day",date),("limit",settings.SyntheticDailyLimit));
            var changed=await Execute(c,tx,"""
                UPDATE marketintelligence.ai_daily_quotas SET reserved_requests=reserved_requests+1
                WHERE provider='synthetic' AND quota_date=@day AND reserved_requests<LEAST(request_limit,@limit)
                """,ct,("day",date),("limit",settings.SyntheticDailyLimit));
            if (changed!=1) throw new MarketFailure(429,"Tageslimit der synthetischen KI erreicht.");
            await Execute(c,tx,"""
                INSERT INTO marketintelligence.ai_runs(provider,quota_date,idempotency_key,model,prompt_version)
                VALUES ('synthetic',@day,@key,@model,'fixture-v1')
                """,ct,("day",date),("key",key),("model",provider.Model));
            await tx.CommitAsync(ct);
        }
        MarketAiFinding finding;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            finding=SyntheticMarketAnalysisProvider.ValidateResult(await provider.AnalyzeSyntheticFixtureAsync(timeout.Token));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await Execute(c,null,"UPDATE marketintelligence.ai_runs SET status='failed' WHERE idempotency_key=@key",
                ct,("key",key));
            throw new MarketFailure(503,"Synthetische KI-Auswertung fehlgeschlagen.");
        }
        await Execute(c,null,"""
            UPDATE marketintelligence.ai_runs SET status='completed',result=CAST(@result AS jsonb)
            WHERE idempotency_key=@key AND status='reserved'
            """,ct,("result",JsonSerializer.Serialize(finding,JsonOptions)),("key",key));
        return new("completed",finding);
    }
}
