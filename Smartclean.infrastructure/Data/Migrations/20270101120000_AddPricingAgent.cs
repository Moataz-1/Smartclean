using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

// SQL-owned, independent module; existing EF model remains unchanged.
public partial class AddPricingAgent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("pricingagent");
        migrationBuilder.Sql("""
            CREATE TABLE pricingagent.profile_versions (
                revision integer PRIMARY KEY CHECK(revision>=0),
                profile jsonb NOT NULL CHECK(jsonb_typeof(profile)='object' AND octet_length(profile::text)<=10000),
                created_by varchar(450) NOT NULL,created_at_utc timestamptz NOT NULL DEFAULT now(),
                CHECK((profile->>'revision')::integer=revision)
            );
            INSERT INTO pricingagent.profile_versions(revision,profile,created_by) VALUES(0,'{"revision":0}','system');
            CREATE TABLE pricingagent.calculations (
                id uuid PRIMARY KEY,profile_revision integer NOT NULL REFERENCES pricingagent.profile_versions(revision),
                scenario jsonb NOT NULL CHECK(jsonb_typeof(scenario)='object' AND octet_length(scenario::text)<=60000),
                result jsonb NOT NULL CHECK(jsonb_typeof(result)='object' AND octet_length(result::text)<=100000),
                decision varchar(16) NOT NULL DEFAULT 'draft' CHECK(decision IN ('draft','approved','rejected')),
                created_by varchar(450) NOT NULL,created_at_utc timestamptz NOT NULL DEFAULT now(),
                decided_by varchar(450),decided_at_utc timestamptz,decision_reason varchar(250),
                CHECK((scenario->>'recordKey')::uuid=id),
                CHECK((scenario->>'profileRevision')::integer=profile_revision),
                CHECK((result->>'profileRevision')::integer=profile_revision),
                CHECK((decision='draft' AND decided_by IS NULL AND decided_at_utc IS NULL AND decision_reason IS NULL) OR
                    (decision<>'draft' AND decided_by IS NOT NULL AND decided_at_utc IS NOT NULL AND decision_reason IS NOT NULL))
            );
            CREATE INDEX ix_pricing_calculations_created ON pricingagent.calculations(created_at_utc DESC,id);
            CREATE TABLE pricingagent.offers (
                id uuid PRIMARY KEY,company_key varchar(100) NOT NULL,region varchar(40) NOT NULL,service varchar(40) NOT NULL,
                scope_key varchar(100) NOT NULL,observed_on date NOT NULL,offer jsonb NOT NULL
                    CHECK(jsonb_typeof(offer)='object' AND octet_length(offer::text)<=60000),
                created_by varchar(450) NOT NULL,created_at_utc timestamptz NOT NULL DEFAULT now(),
                withdrawn boolean NOT NULL DEFAULT false,withdrawn_by varchar(450),withdrawn_at_utc timestamptz,
                CHECK((offer->>'recordKey')::uuid=id),CHECK(offer->>'companyKey'=company_key),
                CHECK(offer->>'region'=region),CHECK(offer->>'service'=service),CHECK(offer->>'scopeKey'=scope_key),
                CHECK((offer->>'observedOn')::date=observed_on),
                CHECK((NOT withdrawn AND withdrawn_by IS NULL AND withdrawn_at_utc IS NULL) OR
                    (withdrawn AND withdrawn_by IS NOT NULL AND withdrawn_at_utc IS NOT NULL))
            );
            CREATE INDEX ix_pricing_offers_comparison ON pricingagent.offers(region,service,scope_key,company_key,observed_on DESC) WHERE NOT withdrawn;
            CREATE INDEX ix_pricing_offers_created ON pricingagent.offers(created_at_utc DESC,id);
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE pricingagent.offers,pricingagent.calculations,pricingagent.profile_versions;
            DROP SCHEMA pricingagent;
            """);
    }
}
