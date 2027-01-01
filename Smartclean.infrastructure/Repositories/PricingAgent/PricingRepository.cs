using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces.PricingAgent;
using Smartclean.Application.Services.PricingAgent;
using Smartclean.Contracts.DTO.PricingAgent;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.PricingAgent;

public sealed class PricingRepository(AppDbContext context,PricingAgentSettings settings) : IPricingAgent
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static string Encode<T>(T value)=>JsonSerializer.Serialize(value,Json);
    private static T Decode<T>(string value)=>JsonSerializer.Deserialize<T>(value,Json)??throw new InvalidDataException("Invalid stored pricing data.");
    private static DateOnly Today()=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
    private void RequireEnabled(){if(!settings.Enabled)throw new PricingFailure(403,"Preiskalkulation nicht freigegeben.");}
    private static string Actor(string actor)=>string.IsNullOrWhiteSpace(actor)||actor.Length>450?throw new PricingFailure(403,"Benutzerkennung fehlt."):actor;
    private static PricingFailure Conflict(string message)=>new(409,message);
    private static PricingFailure Missing()=>new(404,"Datensatz nicht gefunden.");
    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection=new NpgsqlConnection(context.Database.GetConnectionString());
        try{await connection.OpenAsync(ct);return connection;}catch{await connection.DisposeAsync();throw;}
    }
    private static NpgsqlCommand Command(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,params (string Name,object Value)[] p)
    {
        var cmd=new NpgsqlCommand(sql,c,tx){CommandTimeout=20};
        foreach(var (name,value) in p)cmd.Parameters.AddWithValue(name,value);return cmd;
    }
    private static async Task<object?> Scalar(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,CancellationToken ct,params (string,object)[] p)
    {await using var cmd=Command(c,tx,sql,p);return await cmd.ExecuteScalarAsync(ct);}
    private static async Task<int> Execute(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,CancellationToken ct,params (string,object)[] p)
    {await using var cmd=Command(c,tx,sql,p);return await cmd.ExecuteNonQueryAsync(ct);}
    private static async Task<List<T>> Query<T>(NpgsqlConnection c,NpgsqlTransaction? tx,string sql,Func<NpgsqlDataReader,T> read,CancellationToken ct,params (string,object)[] p)
    {
        await using var cmd=Command(c,tx,sql,p);await using var reader=await cmd.ExecuteReaderAsync(ct);
        var list=new List<T>();while(await reader.ReadAsync(ct))list.Add(read(reader));return list;
    }
    private static async Task Lock(NpgsqlConnection c,NpgsqlTransaction tx,CancellationToken ct)=>
        _=await Scalar(c,tx,"SELECT pg_advisory_xact_lock(183953,1)",ct);
    private static async Task<PricingProfile> CurrentProfile(NpgsqlConnection c,NpgsqlTransaction? tx,CancellationToken ct)
    {
        var json=(string?)await Scalar(c,tx,"SELECT profile::text FROM pricingagent.profile_versions ORDER BY revision DESC LIMIT 1",ct);
        return json is null?throw Missing():Decode<PricingProfile>(json);
    }
    private static async Task<PricingProfile> FindProfile(NpgsqlConnection c,NpgsqlTransaction? tx,int revision,CancellationToken ct)
    {
        var json=(string?)await Scalar(c,tx,"SELECT profile::text FROM pricingagent.profile_versions WHERE revision=@revision",ct,("revision",revision));
        return json is null?throw Missing():Decode<PricingProfile>(json);
    }
    private static void CheckProfile(PricingProfile current,int revision)
    {if(current.Revision!=revision)throw Conflict("Kalkulationsprofil wurde geändert. Neue Revision verwenden.");}
    private const string CalcCols="id,scenario::text,result::text,decision,created_at_utc,decided_at_utc,decision_reason";
    private static PricingCalculation ReadCalc(NpgsqlDataReader r)=>new(r.GetGuid(0),Decode<PricingScenario>(r.GetString(1)),Decode<PricingResult>(r.GetString(2)),
        r.GetString(3),r.GetDateTime(4),r.IsDBNull(5)?null:r.GetDateTime(5),r.IsDBNull(6)?null:r.GetString(6));
    private static async Task<PricingCalculation?> FindCalc(NpgsqlConnection c,NpgsqlTransaction? tx,Guid id,CancellationToken ct)=>
        (await Query(c,tx,"SELECT "+CalcCols+" FROM pricingagent.calculations WHERE id=@id",ReadCalc,ct,("id",id))).SingleOrDefault();

    public async Task<PricingProfile> ProfileAsync(CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);return await CurrentProfile(c,null,ct);
    }
    public async Task<PricingProfile> SetProfileAsync(PricingProfileRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        var profile=PricingRules.ValidateProfile(request,Today());
        if(settings.SyntheticOnly&&profile.WageEvidenceReference is string evidence&&!evidence.StartsWith("test-",StringComparison.Ordinal))
            throw new PricingFailure(400,"Nur synthetische Lohnnachweise.");
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var current=await CurrentProfile(c,tx,ct);CheckProfile(current,request.Revision);
        var saved=profile with {Revision=checked(current.Revision+1)};
        await Execute(c,tx,"INSERT INTO pricingagent.profile_versions(revision,profile,created_by) VALUES(@rev,CAST(@json AS jsonb),@actor)",
            ct,("rev",saved.Revision),("json",Encode(saved)),("actor",actor));
        await tx.CommitAsync(ct);return saved;
    }
    public async Task<PricingResult> PreviewAsync(PricingScenario scenario,CancellationToken ct)
    {
        RequireEnabled();scenario=PricingRules.ValidateScenario(scenario,settings.SyntheticOnly);
        await using var c=await OpenAsync(ct);var profile=await CurrentProfile(c,null,ct);CheckProfile(profile,scenario.ProfileRevision);
        return PricingRules.Calculate(profile,scenario,Today());
    }
    public async Task<PricingCalculation> SaveAsync(PricingScenario scenario,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);scenario=PricingRules.ValidateScenario(scenario,settings.SyntheticOnly);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var existing=await FindCalc(c,tx,scenario.RecordKey,ct);
        var serialized=Encode(scenario);
        if(existing is not null)
        {
            if(await Scalar(c,tx,"SELECT scenario=CAST(@json AS jsonb) FROM pricingagent.calculations WHERE id=@id",ct,
                ("json",serialized),("id",scenario.RecordKey)) is not true)throw Conflict("Kalkulationskennung bereits verwendet.");
            return existing;
        }
        var profile=await CurrentProfile(c,tx,ct);CheckProfile(profile,scenario.ProfileRevision);
        var result=PricingRules.Calculate(profile,scenario,Today());
        var saved=await Query(c,tx,"""
            INSERT INTO pricingagent.calculations(id,profile_revision,scenario,result,created_by)
            VALUES(@id,@revision,CAST(@scenario AS jsonb),CAST(@result AS jsonb),@actor)
            RETURNING id,scenario::text,result::text,decision,created_at_utc,decided_at_utc,decision_reason
            """,ReadCalc,ct,("id",scenario.RecordKey),("revision",profile.Revision),("scenario",serialized),("result",Encode(result)),("actor",actor));
        await tx.CommitAsync(ct);return saved.Single();
    }
    public async Task<PricingCalculation> GetAsync(Guid id,CancellationToken ct)
    {RequireEnabled();await using var c=await OpenAsync(ct);return await FindCalc(c,null,id,ct)??throw Missing();}
    public async Task<PricingPage<PricingCalculation>> ListAsync(int page,int size,CancellationToken ct)
    {
        RequireEnabled();PricingRules.ValidatePage(page,size);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var total=(long)(await Scalar(c,tx,"SELECT count(*) FROM pricingagent.calculations",ct))!;
        var rows=await Query(c,tx,"SELECT "+CalcCols+" FROM pricingagent.calculations ORDER BY created_at_utc DESC,id LIMIT @size OFFSET @offset",
            ReadCalc,ct,("size",size),("offset",(page-1)*size));
        await tx.CommitAsync(ct);return new(page,size,total,rows);
    }
    public async Task<PricingCalculation> DecideAsync(Guid id,PricingDecisionRequest request,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);
        if(request.Decision is not ("approved" or "rejected"))throw new PricingFailure(400,"Unbekannte Entscheidung.");
        var reason=PricingRules.Clean(request.Reason,250);
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var existing=await FindCalc(c,tx,id,ct)??throw Missing();
        if(existing.Decision==request.Decision)return existing;
        if(existing.Decision!="draft")throw Conflict("Kalkulation bereits entschieden.");
        if(request.Decision=="approved")
        {
            var profile=await CurrentProfile(c,tx,ct);CheckProfile(profile,existing.Result.ProfileRevision);
            var evaluated=PricingRules.Calculate(profile,existing.Scenario,Today());
            if(existing.Result.State!="ready"||evaluated.State!="ready"||Encode(existing.Result)!=Encode(evaluated))
                throw Conflict("Unvollständige, veraltete oder unwirtschaftliche Kalkulation; neu berechnen.");
        }
        var rows=await Query(c,tx,"""
            UPDATE pricingagent.calculations SET decision=@decision,decided_by=@actor,decided_at_utc=now(),decision_reason=@reason WHERE id=@id
            RETURNING id,scenario::text,result::text,decision,created_at_utc,decided_at_utc,decision_reason
            """,ReadCalc,ct,("id",id),("decision",request.Decision),("actor",actor),("reason",reason));
        await tx.CommitAsync(ct);return rows.Single();
    }

    private const string OfferCols="offer::text,withdrawn,created_at_utc";
    private static CompetitorOfferView ReadOffer(NpgsqlDataReader r)=>new(Decode<CompetitorOffer>(r.GetString(0)),r.GetBoolean(1),r.GetDateTime(2));
    private static async Task<CompetitorOfferView?> FindOffer(NpgsqlConnection c,NpgsqlTransaction? tx,Guid id,CancellationToken ct)=>
        (await Query(c,tx,"SELECT "+OfferCols+" FROM pricingagent.offers WHERE id=@id",ReadOffer,ct,("id",id))).SingleOrDefault();
    public async Task<CompetitorOfferView> StoreOfferAsync(CompetitorOffer offer,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);offer=PricingRules.ValidateOffer(offer,settings.SyntheticOnly,Today());
        await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var existing=await FindOffer(c,tx,offer.RecordKey,ct);var json=Encode(offer);
        if(existing is not null)
        {
            if(existing.Withdrawn||await Scalar(c,tx,"SELECT offer=CAST(@json AS jsonb) FROM pricingagent.offers WHERE id=@id",ct,
                ("json",json),("id",offer.RecordKey)) is not true)throw Conflict("Angebotskennung bereits verwendet oder zurückgezogen.");
            return existing;
        }
        var rows=await Query(c,tx,"""
            INSERT INTO pricingagent.offers(id,company_key,region,service,scope_key,observed_on,offer,created_by)
            VALUES(@id,@company,@region,@service,@scope,@date,CAST(@json AS jsonb),@actor)
            RETURNING offer::text,withdrawn,created_at_utc
            """,ReadOffer,ct,("id",offer.RecordKey),("company",offer.CompanyKey),("region",offer.Region),("service",offer.Service),("scope",offer.ScopeKey),
            ("date",offer.ObservedOn),("json",json),("actor",actor));
        await tx.CommitAsync(ct);return rows.Single();
    }
    public async Task<CompetitorOfferView> GetOfferAsync(Guid id,CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);return await FindOffer(c,null,id,ct)??throw Missing();
    }
    public async Task<PricingPage<CompetitorOfferView>> OffersAsync(int page,int size,CancellationToken ct)
    {
        RequireEnabled();PricingRules.ValidatePage(page,size);await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var total=(long)(await Scalar(c,tx,"SELECT count(*) FROM pricingagent.offers",ct))!;
        var rows=await Query(c,tx,"SELECT "+OfferCols+" FROM pricingagent.offers ORDER BY created_at_utc DESC,id LIMIT @size OFFSET @offset",ReadOffer,ct,
            ("size",size),("offset",(page-1)*size));
        await tx.CommitAsync(ct);return new(page,size,total,rows);
    }
    public async Task WithdrawOfferAsync(Guid id,string actor,CancellationToken ct)
    {
        RequireEnabled();Actor(actor);await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(ct);await Lock(c,tx,ct);
        var existing=await FindOffer(c,tx,id,ct)??throw Missing();
        if(!existing.Withdrawn)await Execute(c,tx,"UPDATE pricingagent.offers SET withdrawn=true,withdrawn_by=@actor,withdrawn_at_utc=now() WHERE id=@id",
            ct,("actor",actor),("id",id));
        await tx.CommitAsync(ct);
    }
    private static async Task<MarketComparison> CompareCore(NpgsqlConnection c,NpgsqlTransaction? tx,MarketComparisonRequest q,CancellationToken ct)
    {
        q=PricingRules.ValidateComparison(q);
        // Select latest evidence first, including withdrawals. A withdrawn or expired latest offer cannot revive an earlier price.
        var rows=await Query(c,tx,"""
            SELECT offer::text,withdrawn,created_at_utc
            FROM (
                SELECT DISTINCT ON(company_key) company_key,offer,withdrawn,created_at_utc,observed_on,id
                FROM pricingagent.offers WHERE region=@region AND service=@service AND scope_key=@scope
                ORDER BY company_key,observed_on DESC,created_at_utc DESC,id
            ) latest
            ORDER BY company_key LIMIT 501
            """,ReadOffer,ct,("region",q.Region),("service",q.Service),("scope",q.ScopeKey));
        if(rows.Count>500)throw new PricingFailure(409,"Vergleich zu groß; präziseren Leistungsumfang verwenden.");
        return PricingRules.Compare(rows,q,Today());
    }
    public async Task<MarketComparison> CompareAsync(MarketComparisonRequest request,CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var result=await CompareCore(c,tx,request,ct);await tx.CommitAsync(ct);return result;
    }
    public async Task<PricingRecommendation> RecommendAsync(Guid calculationId,int maxAgeDays,CancellationToken ct)
    {
        RequireEnabled();await using var c=await OpenAsync(ct);await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var calc=await FindCalc(c,tx,calculationId,ct)??throw Missing();var current=await CurrentProfile(c,tx,ct);
        var previous=await FindProfile(c,tx,calc.Result.ProfileRevision,ct);
        var refreshed=PricingRules.Calculate(previous,calc.Scenario,Today());
        var q=new MarketComparisonRequest(calc.Scenario.Region,calc.Scenario.Service,calc.Scenario.ScopeKey,
            calc.Scenario.MaterialsIncluded,calc.Scenario.TravelIncluded,maxAgeDays);
        var market=await CompareCore(c,tx,q,ct);
        var result=PricingRules.Recommend(calc with {Result=refreshed},market,current.Revision);
        await tx.CommitAsync(ct);return result;
    }
}
