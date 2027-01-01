using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

// SQL-owned module: deliberately does not change the AppDbContext entity model.
public partial class AddMarketIntelligenceFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("marketintelligence");
        migrationBuilder.Sql("""
            CREATE TABLE marketintelligence.regions (
                id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                code varchar(40) NOT NULL UNIQUE,
                name varchar(100) NOT NULL CHECK (btrim(name) <> ''),
                priority integer NOT NULL CHECK (priority > 0),
                enabled boolean NOT NULL DEFAULT true,
                CONSTRAINT uq_region_priority UNIQUE (priority) DEFERRABLE INITIALLY IMMEDIATE
            );
            INSERT INTO marketintelligence.regions (code,name,priority) VALUES
                ('gifhorn','Gifhorn und Umgebung',1), ('wolfsburg','Wolfsburg',2),
                ('braunschweig','Braunschweig',3), ('hannover','Hannover',4);

            CREATE TABLE marketintelligence.sectors (
                code varchar(40) PRIMARY KEY,
                name varchar(100) NOT NULL,
                targeted boolean NOT NULL
            );
            INSERT INTO marketintelligence.sectors VALUES
                ('office','Büros',true), ('medical_practice','Arztpraxen',true),
                ('law_office','Kanzleien',true), ('insurance_office','Versicherungsbüros',true),
                ('car_dealer','Autohäuser',true), ('sme','Kleine und mittlere Unternehmen',true),
                ('property_management','Hausverwaltungen',true), ('restaurant','Restaurants',false),
                ('hotel','Hotels',false), ('large_contract','Nicht passende Großaufträge',false);

            CREATE TABLE marketintelligence.organizations (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                name varchar(250) NOT NULL CHECK (btrim(name) <> ''),
                normalized_name varchar(250) NOT NULL CHECK (btrim(normalized_name) <> ''),
                sector_code varchar(40) REFERENCES marketintelligence.sectors(code) ON DELETE RESTRICT,
                website varchar(500),
                verification_state varchar(16) NOT NULL DEFAULT 'pending'
                    CHECK (verification_state IN ('pending','verified','rejected','stale')),
                verified_at_utc timestamptz,
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                revision integer NOT NULL DEFAULT 0 CHECK (revision >= 0),
                CHECK (verification_state <> 'verified' OR verified_at_utc IS NOT NULL)
            );
            CREATE INDEX ix_org_name ON marketintelligence.organizations (normalized_name, id);
            CREATE INDEX ix_org_sector_state ON marketintelligence.organizations (sector_code, verification_state, id);

            CREATE TABLE marketintelligence.organization_sites (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                organization_id bigint NOT NULL REFERENCES marketintelligence.organizations(id) ON DELETE RESTRICT,
                region_id integer NOT NULL REFERENCES marketintelligence.regions(id) ON DELETE RESTRICT,
                label varchar(200) NOT NULL CHECK (btrim(label) <> ''),
                site_key uuid NOT NULL,
                UNIQUE (organization_id,site_key),
                street varchar(200),
                postal_code varchar(10),
                city varchar(100) NOT NULL CHECK (btrim(city) <> ''),
                public_business_email varchar(254),
                public_business_phone varchar(60),
                verified_at_utc timestamptz,
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                UNIQUE (organization_id,id)
            );
            CREATE INDEX ix_sites_region_org ON marketintelligence.organization_sites (region_id, organization_id, id);

            CREATE TABLE marketintelligence.competitors (
                organization_id bigint PRIMARY KEY REFERENCES marketintelligence.organizations(id) ON DELETE RESTRICT,
                active boolean NOT NULL DEFAULT true,
                revision integer NOT NULL DEFAULT 0 CHECK (revision >= 0),
                created_at_utc timestamptz NOT NULL DEFAULT now()
            );

            CREATE TABLE marketintelligence.sources (
                id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                code varchar(80) NOT NULL UNIQUE,
                name varchar(200) NOT NULL,
                enabled boolean NOT NULL DEFAULT false
            );
            INSERT INTO marketintelligence.sources (code,name) VALUES
             ('synthetic','Synthetische Testdaten'), ('manual','Geprüfte manuelle Geschäftsdaten'),
             ('authorized_offer','Freigegebene Angebote'), ('company_website','Unternehmenswebseite'),
             ('licensed_feed','Lizenzierter Anbieter (offen)'), ('osm_extract','OSM Regionalextrakt (offen)'),
             ('google_places','Google Places (gesperrt)');
            CREATE TABLE marketintelligence.source_policies (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                source_id integer NOT NULL REFERENCES marketintelligence.sources(id) ON DELETE RESTRICT,
                version integer NOT NULL CHECK (version > 0),
                decision varchar(12) NOT NULL DEFAULT 'pending' CHECK (decision IN ('pending','approved','blocked')),
                allow_collection boolean NOT NULL DEFAULT false,
                allow_automatic_fetch boolean NOT NULL DEFAULT false,
                allow_storage boolean NOT NULL DEFAULT false,
                allow_derived_analysis boolean NOT NULL DEFAULT false,
                allow_external_ai boolean NOT NULL DEFAULT false,
                max_retention_days integer CHECK (max_retention_days > 0 AND max_retention_days <= 3650),
                permitted_fields jsonb NOT NULL DEFAULT '[]'::jsonb CHECK (jsonb_typeof(permitted_fields) = 'array'),
                terms_reference varchar(700) NOT NULL CHECK (btrim(terms_reference) <> ''),
                reviewed_at_utc timestamptz,
                reviewed_by varchar(450),
                valid_until_utc timestamptz,
                UNIQUE (source_id,version),
                UNIQUE (id,source_id,allow_storage),
                CHECK (decision = 'approved' OR NOT (allow_collection OR allow_automatic_fetch OR allow_storage OR allow_derived_analysis OR allow_external_ai)),
                CHECK (NOT allow_automatic_fetch OR allow_collection),
                CHECK (NOT allow_storage OR (max_retention_days IS NOT NULL AND allow_collection)),
                CHECK (NOT allow_derived_analysis OR allow_collection),
                CHECK (NOT allow_external_ai OR allow_derived_analysis),
                CHECK (decision <> 'approved' OR (reviewed_at_utc IS NOT NULL AND reviewed_by IS NOT NULL
                    AND btrim(reviewed_by) <> '' AND valid_until_utc IS NOT NULL AND valid_until_utc > reviewed_at_utc))
            );
            -- All catalog entries are disabled and have no positive rights at design initialization.
            INSERT INTO marketintelligence.source_policies (source_id,version,decision,terms_reference)
            SELECT id,1,CASE WHEN code='google_places' THEN 'blocked' ELSE 'pending' END,
                'docs/market-intelligence/sources.md' FROM marketintelligence.sources;

            CREATE TABLE marketintelligence.source_identities (
                source_id integer NOT NULL REFERENCES marketintelligence.sources(id) ON DELETE RESTRICT,
                external_key varchar(300) NOT NULL CHECK (btrim(external_key) <> ''),
                source_policy_id bigint NOT NULL,
                storage_allowed boolean NOT NULL DEFAULT true CHECK (storage_allowed),
                organization_id bigint NOT NULL REFERENCES marketintelligence.organizations(id) ON DELETE RESTRICT,
                expires_at_utc timestamptz NOT NULL,
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                PRIMARY KEY (source_id,external_key),
                FOREIGN KEY (source_policy_id,source_id,storage_allowed) REFERENCES marketintelligence.source_policies (id,source_id,allow_storage) ON DELETE RESTRICT,
                CHECK (expires_at_utc > created_at_utc)
            );
            CREATE INDEX ix_source_identities_org ON marketintelligence.source_identities (organization_id);
            CREATE INDEX ix_source_identities_expiry ON marketintelligence.source_identities (expires_at_utc);

            CREATE TABLE marketintelligence.evidence (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                organization_id bigint NOT NULL REFERENCES marketintelligence.organizations(id) ON DELETE RESTRICT,
                site_id bigint,
                source_id integer NOT NULL REFERENCES marketintelligence.sources(id) ON DELETE RESTRICT,
                source_policy_id bigint NOT NULL,
                storage_allowed boolean NOT NULL DEFAULT true CHECK (storage_allowed),
                kind varchar(16) NOT NULL CHECK (kind IN ('business_fact','review','offer','market_fact')),
                imported_by varchar(450) NOT NULL CHECK (btrim(imported_by) <> ''),
                record_key varchar(300) NOT NULL CHECK (btrim(record_key) <> ''),
                source_reference varchar(700) NOT NULL CHECK (btrim(source_reference) <> ''),
                observed_at_utc timestamptz,
                retrieved_at_utc timestamptz NOT NULL DEFAULT now(),
                expires_at_utc timestamptz NOT NULL,
                status varchar(12) NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','verified','rejected','withdrawn')),
                -- Only approved structured facts; schema validation of allowed fields is a service responsibility.
                facts jsonb NOT NULL DEFAULT '{}'::jsonb
                    CHECK (jsonb_typeof(facts)='object' AND octet_length(facts::text) <= 16000),
                FOREIGN KEY (organization_id,site_id) REFERENCES marketintelligence.organization_sites (organization_id,id) ON DELETE RESTRICT,
                FOREIGN KEY (source_policy_id,source_id,storage_allowed) REFERENCES marketintelligence.source_policies (id,source_id,allow_storage) ON DELETE RESTRICT,
                UNIQUE (source_id,record_key),
                UNIQUE (id,organization_id),
                UNIQUE (id,kind),
                CHECK (expires_at_utc > retrieved_at_utc),
                CHECK (observed_at_utc IS NULL OR observed_at_utc <= retrieved_at_utc)
            );
            CREATE INDEX ix_evidence_org_state_time ON marketintelligence.evidence (organization_id,status,retrieved_at_utc DESC,id DESC);
            CREATE INDEX ix_evidence_policy_expiry ON marketintelligence.evidence (source_policy_id,expires_at_utc);
            CREATE INDEX ix_evidence_expiry ON marketintelligence.evidence (expires_at_utc,id);
            CREATE INDEX ix_evidence_site ON marketintelligence.evidence (organization_id,site_id);

            CREATE TABLE marketintelligence.field_evidence (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                organization_id bigint NOT NULL REFERENCES marketintelligence.organizations(id) ON DELETE RESTRICT,
                site_id bigint,
                evidence_id bigint NOT NULL,
                field_key varchar(40) NOT NULL CHECK (field_key IN
                  ('name','sector','website','service','label','street','postal_code','city','email','phone','region')),
                FOREIGN KEY (organization_id,site_id) REFERENCES marketintelligence.organization_sites (organization_id,id) ON DELETE RESTRICT,
                FOREIGN KEY (evidence_id,organization_id) REFERENCES marketintelligence.evidence (id,organization_id) ON DELETE RESTRICT,
                UNIQUE NULLS NOT DISTINCT (organization_id,site_id,field_key,evidence_id),
                CHECK ((site_id IS NULL AND field_key IN ('name','sector','website','service'))
                    OR (site_id IS NOT NULL AND field_key IN ('label','street','postal_code','city','email','phone','region')))
            );
            CREATE INDEX ix_field_evidence_reference ON marketintelligence.field_evidence (evidence_id,organization_id);

            CREATE TABLE marketintelligence.ai_daily_quotas (
                provider varchar(40) NOT NULL,
                quota_date date NOT NULL,
                request_limit integer NOT NULL DEFAULT 0 CHECK (request_limit BETWEEN 0 AND 10000),
                reserved_requests integer NOT NULL DEFAULT 0 CHECK (reserved_requests >= 0 AND reserved_requests <= request_limit),
                PRIMARY KEY (provider,quota_date)
            );
            CREATE TABLE marketintelligence.ai_runs (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                provider varchar(40) NOT NULL,
                quota_date date NOT NULL,
                idempotency_key uuid NOT NULL UNIQUE,
                model varchar(100) NOT NULL,
                prompt_version varchar(100) NOT NULL,
                status varchar(12) NOT NULL DEFAULT 'reserved' CHECK (status IN ('reserved','completed','failed','unknown')),
                result jsonb CHECK (result IS NULL OR (jsonb_typeof(result)='object' AND octet_length(result::text)<=4000)),
                input_tokens integer CHECK (input_tokens >= 0),
                output_tokens integer CHECK (output_tokens >= 0),
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                FOREIGN KEY (provider,quota_date) REFERENCES marketintelligence.ai_daily_quotas (provider,quota_date) ON DELETE RESTRICT
            );
            CREATE INDEX ix_ai_runs_quota ON marketintelligence.ai_runs (provider,quota_date,id);

            CREATE INDEX ix_evidence_latest_site ON marketintelligence.evidence (site_id,id DESC);
            CREATE INDEX ix_evidence_latest_org ON marketintelligence.evidence (organization_id,id DESC);
            CREATE INDEX ix_policy_latest ON marketintelligence.source_policies (source_id,version DESC);

            CREATE VIEW marketintelligence.current_evidence AS
            SELECT e.* FROM marketintelligence.evidence e
            JOIN marketintelligence.sources s ON s.id=e.source_id AND s.enabled
            JOIN LATERAL (
                SELECT p.* FROM marketintelligence.source_policies p
                WHERE p.source_id=s.id ORDER BY p.version DESC LIMIT 1
            ) p ON p.id=e.source_policy_id
            WHERE e.status='verified' AND e.expires_at_utc>now()
                AND p.decision='approved' AND p.allow_collection AND p.allow_storage
                AND p.valid_until_utc>now();
            CREATE VIEW marketintelligence.current_organizations AS
            SELECT o.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organizations o
            JOIN LATERAL (
                SELECT id FROM marketintelligence.evidence
                WHERE organization_id=o.id ORDER BY id DESC LIMIT 1
            ) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            CREATE VIEW marketintelligence.current_sites AS
            SELECT st.*, e.id AS evidence_id, e.expires_at_utc, e.source_reference
            FROM marketintelligence.organization_sites st
            JOIN LATERAL (
                SELECT id FROM marketintelligence.evidence
                WHERE site_id=st.id ORDER BY id DESC LIMIT 1
            ) latest ON true
            JOIN marketintelligence.current_evidence e ON e.id=latest.id;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP VIEW marketintelligence.current_sites;
            DROP VIEW marketintelligence.current_organizations;
            DROP VIEW marketintelligence.current_evidence;
            DROP TABLE marketintelligence.ai_runs;
            DROP TABLE marketintelligence.ai_daily_quotas;
            DROP TABLE marketintelligence.field_evidence;
            DROP TABLE marketintelligence.evidence;
            DROP TABLE marketintelligence.source_identities;
            DROP TABLE marketintelligence.source_policies;
            DROP TABLE marketintelligence.sources;
            DROP TABLE marketintelligence.competitors;
            DROP TABLE marketintelligence.organization_sites;
            DROP TABLE marketintelligence.organizations;
            DROP TABLE marketintelligence.sectors;
            DROP TABLE marketintelligence.regions;
            DROP SCHEMA marketintelligence;
            """);
    }
}
