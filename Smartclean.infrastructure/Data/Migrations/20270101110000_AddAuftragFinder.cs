using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smartclean.infrastructure.Data.Migrations;

// Independent SQL-owned module; no change to the existing EF entity model.
public partial class AddAuftragFinder : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("auftragfinder");
        migrationBuilder.Sql("""
            CREATE TABLE auftragfinder.regions (
                code varchar(40) PRIMARY KEY,name varchar(100) NOT NULL,priority integer NOT NULL UNIQUE CHECK(priority>0)
            );
            INSERT INTO auftragfinder.regions VALUES
                ('gifhorn','Gifhorn und Umgebung',1),('wolfsburg','Wolfsburg',2),
                ('braunschweig','Braunschweig',3),('hannover','Hannover',4);
            CREATE TABLE auftragfinder.criteria (
                singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
                max_contract_months integer NOT NULL DEFAULT 6 CHECK(max_contract_months BETWEEN 1 AND 36),
                max_weekly_hours numeric(8,2) CHECK(max_weekly_hours BETWEEN 0.25 AND 1000),
                min_deadline_days integer NOT NULL DEFAULT 7 CHECK(min_deadline_days BETWEEN 1 AND 30),
                revision integer NOT NULL DEFAULT 0 CHECK(revision>=0)
            );
            INSERT INTO auftragfinder.criteria DEFAULT VALUES;
            CREATE TABLE auftragfinder.sources (
                id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,code varchar(80) NOT NULL UNIQUE,
                name varchar(200) NOT NULL,enabled boolean NOT NULL DEFAULT false
            );
            INSERT INTO auftragfinder.sources(code,name) VALUES
                ('synthetic','Synthetische Testausschreibungen'),
                ('rib','RIB / iTWO tender'),('dtvp','DTVP'),('ted','TED'),('deutsche_evergabe','Deutsche eVergabe'),
                ('subreport','Subreport'),('bi_medien','B_I Medien'),('evergabe_de','evergabe.de'),
                ('myhammer','MyHammer'),('kleinanzeigen','Kleinanzeigen'),('cleanerportal','Cleanerportal'),
                ('manual','Geprüfte manuelle Ausschreibungsdaten');
            CREATE TABLE auftragfinder.source_policies (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,source_id integer NOT NULL REFERENCES auftragfinder.sources(id),
                version integer NOT NULL CHECK(version>0),decision varchar(12) NOT NULL CHECK(decision IN ('pending','approved','blocked')),
                allow_storage boolean NOT NULL DEFAULT false,retention_days integer CHECK(retention_days BETWEEN 1 AND 90),
                terms_reference varchar(500) NOT NULL,reviewed_by varchar(450),reviewed_at_utc timestamptz,valid_until_utc timestamptz,
                UNIQUE(source_id,version),UNIQUE(id,source_id,allow_storage),
                CHECK(decision='approved' OR NOT allow_storage),
                CHECK(decision<>'approved' OR (allow_storage AND retention_days IS NOT NULL AND reviewed_by IS NOT NULL
                    AND reviewed_at_utc IS NOT NULL AND valid_until_utc>reviewed_at_utc))
            );
            INSERT INTO auftragfinder.source_policies(source_id,version,decision,terms_reference)
            SELECT id,1,'pending','docs/auftrag-finder/backend.md' FROM auftragfinder.sources;
            CREATE TABLE auftragfinder.opportunities (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,source_id integer NOT NULL REFERENCES auftragfinder.sources(id),
                external_key varchar(120) NOT NULL,procurement_reference varchar(120),fingerprint varchar(64) NOT NULL,
                status varchar(24) NOT NULL DEFAULT 'new' CHECK(status IN ('new','review','shortlisted','submitted','won','lost','ignored')),
                contact_blocked boolean NOT NULL DEFAULT false,revision integer NOT NULL DEFAULT 0 CHECK(revision>=0),
                created_at_utc timestamptz NOT NULL DEFAULT now(), UNIQUE(source_id,external_key),
                UNIQUE(id,source_id)
            );
            CREATE UNIQUE INDEX uq_af_procurement_ref ON auftragfinder.opportunities(procurement_reference) WHERE procurement_reference IS NOT NULL;
            CREATE INDEX ix_af_fingerprint ON auftragfinder.opportunities(fingerprint);
            CREATE TABLE auftragfinder.evidence (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,opportunity_id bigint NOT NULL,source_id integer NOT NULL,
                source_policy_id bigint NOT NULL,storage_allowed boolean NOT NULL DEFAULT true CHECK(storage_allowed),
                record_key uuid NOT NULL, title varchar(250) NOT NULL,issuer varchar(200) NOT NULL,region_code varchar(40) NOT NULL REFERENCES auftragfinder.regions(code),
                city varchar(100) NOT NULL,sector_code varchar(40) NOT NULL,cpv_code varchar(8),
                deadline_utc timestamptz,contract_months integer CHECK(contract_months BETWEEN 1 AND 120),
                weekly_hours numeric(9,2) CHECK(weekly_hours BETWEEN 0.25 AND 10000),
                requirements_known boolean NOT NULL,requirements text[] NOT NULL CHECK(cardinality(requirements)<=12),
                CHECK(requirements_known OR cardinality(requirements)=0),
                published_budget numeric(16,2) CHECK(published_budget>0),currency varchar(3),
                CHECK(published_budget IS NULL OR currency IS NOT NULL),
                tax_basis varchar(16) NOT NULL CHECK(tax_basis IN ('net','gross','unknown')),
                budget_basis varchar(16) NOT NULL CHECK(budget_basis IN ('total','month','hour','unknown')),
                source_url varchar(500) NOT NULL,source_reference varchar(500) NOT NULL,
                observed_at_utc timestamptz NOT NULL DEFAULT now(),expires_at_utc timestamptz NOT NULL,
                imported_by varchar(450) NOT NULL,facts jsonb NOT NULL CHECK(jsonb_typeof(facts)='object' AND octet_length(facts::text)<=16000),
                FOREIGN KEY(opportunity_id,source_id) REFERENCES auftragfinder.opportunities(id,source_id) ON DELETE CASCADE,
                FOREIGN KEY(source_policy_id,source_id,storage_allowed) REFERENCES auftragfinder.source_policies(id,source_id,allow_storage),
                UNIQUE(source_id,record_key),UNIQUE(id,opportunity_id),CHECK(expires_at_utc>observed_at_utc)
            );
            CREATE INDEX ix_af_evidence_latest ON auftragfinder.evidence(opportunity_id,id DESC);
            CREATE INDEX ix_af_evidence_expiry ON auftragfinder.evidence(expires_at_utc,id);
            CREATE INDEX ix_af_evidence_region_deadline ON auftragfinder.evidence(region_code,deadline_utc);
            CREATE TABLE auftragfinder.qualifications (
                evidence_id bigint PRIMARY KEY REFERENCES auftragfinder.evidence(id) ON DELETE CASCADE,
                qualification varchar(16) NOT NULL CHECK(qualification IN ('unknown','met','not_met')),
                actor varchar(450) NOT NULL,reason varchar(250) NOT NULL,updated_at_utc timestamptz NOT NULL DEFAULT now()
            );
            CREATE TABLE auftragfinder.events (
                opportunity_id bigint NOT NULL REFERENCES auftragfinder.opportunities(id) ON DELETE CASCADE,evidence_id bigint NOT NULL,
                revision integer NOT NULL CHECK(revision>=0),event_type varchar(16) NOT NULL CHECK(event_type IN ('import','qualify','status')),
                status varchar(24) NOT NULL,qualification varchar(16) NOT NULL,contact_blocked boolean NOT NULL,
                reason varchar(250) NOT NULL,actor varchar(450) NOT NULL,created_at_utc timestamptz NOT NULL DEFAULT now(),
                FOREIGN KEY(evidence_id,opportunity_id) REFERENCES auftragfinder.evidence(id,opportunity_id) ON DELETE CASCADE,
                PRIMARY KEY(opportunity_id,revision)
            );
            CREATE TABLE auftragfinder.alerts (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,opportunity_id bigint NOT NULL,evidence_id bigint NOT NULL,
                type varchar(20) NOT NULL CHECK(type IN ('new_opportunity','updated_opportunity','deadline')),
                seen boolean NOT NULL DEFAULT false,created_at_utc timestamptz NOT NULL DEFAULT now(),
                UNIQUE(evidence_id,type),FOREIGN KEY(evidence_id,opportunity_id) REFERENCES auftragfinder.evidence(id,opportunity_id) ON DELETE CASCADE
            );
            CREATE INDEX ix_af_alert_unread ON auftragfinder.alerts(seen,id DESC);
            CREATE TABLE auftragfinder.drafts (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,opportunity_id bigint NOT NULL,evidence_id bigint NOT NULL,
                opportunity_revision integer NOT NULL,criteria_revision integer NOT NULL,text varchar(2000) NOT NULL,
                decision varchar(16) NOT NULL DEFAULT 'draft' CHECK(decision IN ('draft','approved','rejected')),
                created_by varchar(450) NOT NULL,created_at_utc timestamptz NOT NULL DEFAULT now(),
                decided_by varchar(450),decided_at_utc timestamptz,
                UNIQUE(evidence_id,opportunity_revision,criteria_revision),
                FOREIGN KEY(evidence_id,opportunity_id) REFERENCES auftragfinder.evidence(id,opportunity_id) ON DELETE CASCADE
            );
            CREATE TABLE auftragfinder.ai_quotas (
                day date PRIMARY KEY,reserved integer NOT NULL DEFAULT 0 CHECK(reserved BETWEEN 0 AND 1000)
            );
            CREATE TABLE auftragfinder.ai_runs (
                idempotency_key uuid PRIMARY KEY,opportunity_id bigint NOT NULL,evidence_id bigint NOT NULL,
                opportunity_revision integer NOT NULL,criteria_revision integer NOT NULL, day date NOT NULL REFERENCES auftragfinder.ai_quotas(day),
                result jsonb NOT NULL CHECK(jsonb_typeof(result)='object' AND octet_length(result::text)<=5000),
                created_at_utc timestamptz NOT NULL DEFAULT now(),
                FOREIGN KEY(evidence_id,opportunity_id) REFERENCES auftragfinder.evidence(id,opportunity_id) ON DELETE CASCADE
            );
            CREATE TABLE auftragfinder.schedule (
                singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),enabled boolean NOT NULL DEFAULT false,
                hour integer NOT NULL DEFAULT 9 CHECK(hour BETWEEN 0 AND 23)
            );
            INSERT INTO auftragfinder.schedule DEFAULT VALUES;
            CREATE TABLE auftragfinder.runs (
                day date PRIMARY KEY,status varchar(32) NOT NULL CHECK(status IN ('local_checks_completed','synthetic_collection_completed')),
                processed integer NOT NULL CHECK(processed BETWEEN 0 AND 50),completed_at_utc timestamptz NOT NULL DEFAULT now()
            );

            CREATE VIEW auftragfinder.current_evidence AS
            SELECT e.* FROM auftragfinder.evidence e
            JOIN auftragfinder.sources s ON s.id=e.source_id AND s.enabled
            JOIN LATERAL (SELECT p.* FROM auftragfinder.source_policies p WHERE p.source_id=s.id ORDER BY p.version DESC LIMIT 1) p
                ON p.id=e.source_policy_id
            WHERE p.decision='approved' AND p.allow_storage AND p.valid_until_utc>now() AND e.expires_at_utc>now();
            -- Select latest first, then validate; an old offer never resurfaces after its replacement expires.
            CREATE VIEW auftragfinder.current_opportunities AS
            SELECT o.id,o.source_id,s.code source_code,o.external_key,o.procurement_reference,o.status,o.contact_blocked,o.revision,
                o.created_at_utc,e.id evidence_id,e.title,e.issuer,e.region_code,e.city,e.sector_code,e.cpv_code,e.deadline_utc,e.contract_months,
                e.weekly_hours,e.requirements_known,e.requirements,e.published_budget,e.currency,e.tax_basis,e.budget_basis,
                e.source_url,e.source_reference,e.observed_at_utc,e.expires_at_utc,
                COALESCE(q.qualification,'unknown')::varchar(16) qualification
            FROM auftragfinder.opportunities o
            JOIN auftragfinder.sources s ON s.id=o.source_id AND s.code='synthetic'
            JOIN LATERAL (SELECT id FROM auftragfinder.evidence WHERE opportunity_id=o.id ORDER BY id DESC LIMIT 1) last ON true
            JOIN auftragfinder.current_evidence e ON e.id=last.id
            LEFT JOIN auftragfinder.qualifications q ON q.evidence_id=e.id;
            CREATE VIEW auftragfinder.scored_opportunities AS
            WITH points AS (
                SELECT o.*,c.revision criteria_revision,
                    CASE r.priority WHEN 1 THEN 30 WHEN 2 THEN 25 WHEN 3 THEN 20 ELSE 10 END region_points,
                    CASE WHEN o.sector_code IN ('office','medical_practice','law_office','insurance_office','car_dealer','sme','property_management')
                      AND o.cpv_code IN ('90910000','90911200','90919200','90911300','90919300') THEN 25 ELSE 0 END service_points,
                    CASE WHEN o.contract_months<=c.max_contract_months THEN 20 ELSE 0 END duration_points,
                    CASE WHEN o.weekly_hours<=c.max_weekly_hours THEN 15 ELSE 0 END capacity_points,
                    CASE WHEN o.deadline_utc>=now()+make_interval(days=>c.min_deadline_days) THEN 10 ELSE 0 END deadline_points,
                    array_remove(ARRAY[
                        CASE WHEN o.contact_blocked THEN 'contact_blocked' END,
                        CASE WHEN o.status IN ('won','lost','ignored','submitted') THEN 'closed_or_already_submitted' END,
                        CASE WHEN o.deadline_utc<=now() THEN 'deadline_passed' END,
                        CASE WHEN o.sector_code NOT IN ('office','medical_practice','law_office','insurance_office','car_dealer','sme','property_management') THEN 'sector_excluded' END,
                        CASE WHEN o.cpv_code IS NOT NULL AND o.cpv_code NOT IN ('90910000','90911200','90919200','90911300','90919300') THEN 'cpv_excluded' END,
                        CASE WHEN o.contract_months>c.max_contract_months THEN 'duration_exceeded' END,
                        CASE WHEN o.weekly_hours>c.max_weekly_hours THEN 'capacity_exceeded' END,
                        CASE WHEN o.qualification='not_met' THEN 'requirements_not_met' END,
                        CASE WHEN o.cpv_code IS NULL THEN 'cpv_unknown' END,
                        CASE WHEN o.deadline_utc IS NULL THEN 'deadline_unknown' END,
                        CASE WHEN o.deadline_utc>now() AND o.deadline_utc<now()+make_interval(days=>c.min_deadline_days) THEN 'deadline_close' END,
                        CASE WHEN o.contract_months IS NULL THEN 'duration_unknown' END,
                        CASE WHEN o.weekly_hours IS NULL OR c.max_weekly_hours IS NULL THEN 'capacity_unknown' END,
                        CASE WHEN NOT o.requirements_known OR (cardinality(o.requirements)>0 AND o.qualification<>'met') THEN 'requirements_unknown' END
                    ]::text[],NULL) reasons
                FROM auftragfinder.current_opportunities o JOIN auftragfinder.regions r ON r.code=o.region_code
                CROSS JOIN auftragfinder.criteria c
            )
            SELECT *,region_points+service_points+duration_points+capacity_points+deadline_points total,
                CASE WHEN reasons && ARRAY['contact_blocked','closed_or_already_submitted','deadline_passed','sector_excluded','cpv_excluded',
                    'duration_exceeded','capacity_exceeded','requirements_not_met']::text[] THEN 'excluded'
                    WHEN cardinality(reasons)>0 THEN 'review' ELSE 'eligible' END eligibility
            FROM points;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP VIEW auftragfinder.scored_opportunities,auftragfinder.current_opportunities,auftragfinder.current_evidence;
            DROP TABLE auftragfinder.ai_runs,auftragfinder.ai_quotas,auftragfinder.drafts,auftragfinder.alerts,auftragfinder.events,
                auftragfinder.qualifications,auftragfinder.evidence,auftragfinder.opportunities,auftragfinder.source_policies,
                auftragfinder.sources,auftragfinder.criteria,auftragfinder.regions,auftragfinder.schedule,auftragfinder.runs;
            DROP SCHEMA auftragfinder;
            """);
    }
}
