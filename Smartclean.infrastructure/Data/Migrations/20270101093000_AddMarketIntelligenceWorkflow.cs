using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

// SQL-owned extension. Existing EF model remains unchanged.
public partial class AddMarketIntelligenceWorkflow : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE marketintelligence.review_signals (
                evidence_id bigint PRIMARY KEY REFERENCES marketintelligence.evidence(id) ON DELETE CASCADE,
                stars integer NOT NULL CHECK (stars BETWEEN 1 AND 4),
                categories text[] NOT NULL CHECK (cardinality(categories) BETWEEN 1 AND 7),
                CHECK (categories <@ ARRAY['quality','punctuality','availability','communication','reliability','price','staff_turnover']::text[])
            );
            CREATE TABLE marketintelligence.offer_observations (
                evidence_id bigint PRIMARY KEY REFERENCES marketintelligence.evidence(id) ON DELETE CASCADE,
                service varchar(250) NOT NULL CHECK (btrim(service) <> ''),
                amount numeric(14,2) CHECK(amount > 0),
                currency varchar(3) NOT NULL CHECK (currency ~ '^[A-Z]{3}$'),
                tax_basis varchar(16) NOT NULL CHECK(tax_basis IN ('net','gross','unknown')),
                price_basis varchar(16) NOT NULL CHECK(price_basis IN ('hour','month','visit','square_meter','fixed','unknown')),
                interval_code varchar(20) NOT NULL CHECK(interval_code IN ('once','daily','weekly','monthly','yearly','unknown')),
                area_square_meters numeric(14,2) CHECK(area_square_meters > 0),
                contract_months integer CHECK(contract_months BETWEEN 1 AND 120)
            );
            CREATE TABLE marketintelligence.leads (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                organization_id bigint NOT NULL,
                site_id bigint NOT NULL UNIQUE,
                status varchar(24) NOT NULL DEFAULT 'new' CHECK(status IN ('new','verified','contact_planned','contacted','offer_created','negotiating','won','lost')),
                contact_blocked boolean NOT NULL DEFAULT false,
                revision integer NOT NULL DEFAULT 0 CHECK(revision>=0),
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                FOREIGN KEY(organization_id,site_id) REFERENCES marketintelligence.organization_sites(organization_id,id) ON DELETE CASCADE
            );
            CREATE INDEX ix_leads_org ON marketintelligence.leads(organization_id,id);
            CREATE TABLE marketintelligence.lead_events (
                lead_id bigint NOT NULL REFERENCES marketintelligence.leads(id) ON DELETE CASCADE,
                revision integer NOT NULL CHECK(revision>=0),
                status varchar(24) NOT NULL CHECK(status IN ('new','verified','contact_planned','contacted','offer_created','negotiating','won','lost')),
                contact_blocked boolean NOT NULL,
                reason varchar(250) NOT NULL CHECK(btrim(reason)<>''),
                actor varchar(450) NOT NULL CHECK(btrim(actor)<>''),
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                PRIMARY KEY(lead_id,revision)
            );
            CREATE TABLE marketintelligence.lead_assessments (
                evidence_id bigint PRIMARY KEY REFERENCES marketintelligence.evidence(id) ON DELETE CASCADE,
                lead_id bigint NOT NULL REFERENCES marketintelligence.leads(id) ON DELETE CASCADE,
                need varchar(16) NOT NULL CHECK(need IN ('confirmed','none','unknown')),
                capacity_fit varchar(16) NOT NULL CHECK(capacity_fit IN ('fit','not_fit','unknown')),
                public_business_email varchar(254),
                public_business_phone varchar(60)
            );
            CREATE INDEX ix_assessment_lead ON marketintelligence.lead_assessments(lead_id,evidence_id DESC);
            CREATE TABLE marketintelligence.schedule (
                singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
                enabled boolean NOT NULL DEFAULT false,
                weekday integer NOT NULL DEFAULT 1 CHECK(weekday BETWEEN 0 AND 6),
                hour integer NOT NULL DEFAULT 9 CHECK(hour BETWEEN 0 AND 23)
            );
            INSERT INTO marketintelligence.schedule DEFAULT VALUES;
            CREATE TABLE marketintelligence.collection_runs (
                week_start date PRIMARY KEY CHECK(extract(isodow FROM week_start)=1),
                status varchar(40) NOT NULL CHECK(status IN ('local_checks_completed','synthetic_collection_completed')),
                completed_at_utc timestamptz NOT NULL DEFAULT now(),
                processed_records integer NOT NULL DEFAULT 0 CHECK(processed_records BETWEEN 0 AND 50)
            );

            -- Review/offer evidence must never replace a company's verified business facts.
            CREATE OR REPLACE VIEW marketintelligence.current_organizations AS
            SELECT o.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organizations o
            JOIN LATERAL (
                SELECT id FROM marketintelligence.evidence
                WHERE organization_id=o.id AND kind='business_fact' ORDER BY id DESC LIMIT 1
            ) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            CREATE OR REPLACE VIEW marketintelligence.current_sites AS
            SELECT st.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organization_sites st
            JOIN LATERAL (
                SELECT id FROM marketintelligence.evidence
                WHERE site_id=st.id AND kind='business_fact' ORDER BY id DESC LIMIT 1
            ) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            CREATE VIEW marketintelligence.analysis_evidence AS
            SELECT e.* FROM marketintelligence.current_evidence e
            JOIN marketintelligence.source_policies p ON p.id=e.source_policy_id AND p.allow_derived_analysis
            JOIN marketintelligence.current_organizations o ON o.id=e.organization_id
            JOIN marketintelligence.current_sites st ON st.id=e.site_id
            WHERE e.kind IN ('review','offer','market_fact');

            CREATE INDEX ix_market_observed ON marketintelligence.evidence(kind, observed_at_utc, site_id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP VIEW marketintelligence.analysis_evidence;
            DROP INDEX marketintelligence.ix_market_observed;
            DROP TABLE marketintelligence.collection_runs;
            DROP TABLE marketintelligence.schedule;
            DROP TABLE marketintelligence.lead_assessments;
            DROP TABLE marketintelligence.lead_events;
            DROP TABLE marketintelligence.leads;
            DROP TABLE marketintelligence.offer_observations;
            DROP TABLE marketintelligence.review_signals;
            DELETE FROM marketintelligence.evidence WHERE kind IN ('review','offer','market_fact');
            CREATE OR REPLACE VIEW marketintelligence.current_organizations AS
            SELECT o.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organizations o
            JOIN LATERAL (SELECT id FROM marketintelligence.evidence WHERE organization_id=o.id ORDER BY id DESC LIMIT 1) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            CREATE OR REPLACE VIEW marketintelligence.current_sites AS
            SELECT st.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organization_sites st
            JOIN LATERAL (SELECT id FROM marketintelligence.evidence WHERE site_id=st.id ORDER BY id DESC LIMIT 1) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            """);
    }
}
