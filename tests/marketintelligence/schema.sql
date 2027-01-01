-- Executable design, NOT an EF migration. Never run against an application database.
BEGIN;
DO $$
BEGIN
    IF current_database() <> 'smartclean_market_design_test' THEN
        RAISE EXCEPTION 'This design is restricted to smartclean_market_design_test';
    END IF;
END $$;
CREATE SCHEMA marketintelligence;
SET LOCAL search_path = marketintelligence, pg_catalog;

CREATE TABLE regions (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code varchar(40) NOT NULL UNIQUE,
    name varchar(100) NOT NULL CHECK (btrim(name) <> ''),
    priority integer NOT NULL CHECK (priority > 0),
    enabled boolean NOT NULL DEFAULT true,
    CONSTRAINT uq_region_priority UNIQUE (priority) DEFERRABLE INITIALLY IMMEDIATE
);
INSERT INTO regions (code,name,priority) VALUES
    ('gifhorn','Gifhorn und Umgebung',1), ('wolfsburg','Wolfsburg',2),
    ('braunschweig','Braunschweig',3), ('hannover','Hannover',4);

CREATE TABLE sectors (
    code varchar(40) PRIMARY KEY,
    name varchar(100) NOT NULL,
    targeted boolean NOT NULL
);
INSERT INTO sectors VALUES
    ('office','Büros',true), ('medical_practice','Arztpraxen',true),
    ('law_office','Kanzleien',true), ('insurance_office','Versicherungsbüros',true),
    ('car_dealer','Autohäuser',true), ('sme','Kleine und mittlere Unternehmen',true),
    ('property_management','Hausverwaltungen',true), ('restaurant','Restaurants',false),
    ('hotel','Hotels',false), ('large_contract','Nicht passende Großaufträge',false);

CREATE TABLE organizations (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name varchar(250) NOT NULL CHECK (btrim(name) <> ''),
    normalized_name varchar(250) NOT NULL CHECK (btrim(normalized_name) <> ''),
    sector_code varchar(40) REFERENCES sectors(code) ON DELETE RESTRICT,
    website varchar(500),
    verification_state varchar(16) NOT NULL DEFAULT 'pending'
        CHECK (verification_state IN ('pending','verified','rejected','stale')),
    verified_at_utc timestamptz,
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    revision integer NOT NULL DEFAULT 0 CHECK (revision >= 0),
    CHECK (verification_state <> 'verified' OR verified_at_utc IS NOT NULL)
);
CREATE INDEX ix_org_name ON organizations (normalized_name, id);
CREATE INDEX ix_org_sector_state ON organizations (sector_code, verification_state, id);

CREATE TABLE organization_sites (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    organization_id bigint NOT NULL REFERENCES organizations(id) ON DELETE RESTRICT,
    region_id integer NOT NULL REFERENCES regions(id) ON DELETE RESTRICT,
    label varchar(200) NOT NULL CHECK (btrim(label) <> ''),
    street varchar(200),
    postal_code varchar(10),
    city varchar(100) NOT NULL CHECK (btrim(city) <> ''),
    public_business_email varchar(254),
    public_business_phone varchar(60),
    verified_at_utc timestamptz,
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    UNIQUE (organization_id,id)
);
CREATE INDEX ix_sites_region_org ON organization_sites (region_id, organization_id, id);

CREATE TABLE competitors (
    organization_id bigint PRIMARY KEY REFERENCES organizations(id) ON DELETE RESTRICT,
    active boolean NOT NULL DEFAULT true,
    created_at_utc timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE sources (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code varchar(80) NOT NULL UNIQUE,
    name varchar(200) NOT NULL,
    enabled boolean NOT NULL DEFAULT false
);
INSERT INTO sources (code,name) VALUES
 ('synthetic','Synthetische Testdaten'), ('manual','Geprüfte manuelle Geschäftsdaten'),
 ('authorized_offer','Freigegebene Angebote'), ('company_website','Unternehmenswebseite'),
 ('licensed_feed','Lizenzierter Anbieter (offen)'), ('osm_extract','OSM Regionalextrakt (offen)'),
 ('google_places','Google Places (gesperrt)');
CREATE TABLE source_policies (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source_id integer NOT NULL REFERENCES sources(id) ON DELETE RESTRICT,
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
INSERT INTO source_policies (source_id,version,decision,terms_reference)
SELECT id,1,CASE WHEN code='google_places' THEN 'blocked' ELSE 'pending' END,
    'docs/market-intelligence/sources.md' FROM sources;

CREATE TABLE source_identities (
    source_id integer NOT NULL REFERENCES sources(id) ON DELETE RESTRICT,
    external_key varchar(300) NOT NULL CHECK (btrim(external_key) <> ''),
    source_policy_id bigint NOT NULL,
    storage_allowed boolean NOT NULL DEFAULT true CHECK (storage_allowed),
    organization_id bigint NOT NULL REFERENCES organizations(id) ON DELETE RESTRICT,
    expires_at_utc timestamptz NOT NULL,
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (source_id,external_key),
    FOREIGN KEY (source_policy_id,source_id,storage_allowed) REFERENCES source_policies (id,source_id,allow_storage) ON DELETE RESTRICT,
    CHECK (expires_at_utc > created_at_utc)
);
CREATE INDEX ix_source_identities_org ON source_identities (organization_id);
CREATE INDEX ix_source_identities_expiry ON source_identities (expires_at_utc);

CREATE TABLE evidence (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    organization_id bigint NOT NULL REFERENCES organizations(id) ON DELETE RESTRICT,
    site_id bigint,
    source_id integer NOT NULL REFERENCES sources(id) ON DELETE RESTRICT,
    source_policy_id bigint NOT NULL,
    storage_allowed boolean NOT NULL DEFAULT true CHECK (storage_allowed),
    kind varchar(16) NOT NULL CHECK (kind IN ('business_fact','review','offer','market_fact')),
    record_key varchar(300) NOT NULL CHECK (btrim(record_key) <> ''),
    source_reference varchar(700) NOT NULL CHECK (btrim(source_reference) <> ''),
    observed_at_utc timestamptz,
    retrieved_at_utc timestamptz NOT NULL DEFAULT now(),
    expires_at_utc timestamptz NOT NULL,
    status varchar(12) NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','verified','rejected','withdrawn')),
    -- Only approved structured facts; schema validation of allowed fields is a service responsibility.
    facts jsonb NOT NULL DEFAULT '{}'::jsonb
        CHECK (jsonb_typeof(facts)='object' AND octet_length(facts::text) <= 16000),
    FOREIGN KEY (organization_id,site_id) REFERENCES organization_sites (organization_id,id) ON DELETE RESTRICT,
    FOREIGN KEY (source_policy_id,source_id,storage_allowed) REFERENCES source_policies (id,source_id,allow_storage) ON DELETE RESTRICT,
    UNIQUE (source_id,record_key),
    UNIQUE (id,organization_id),
    UNIQUE (id,kind),
    CHECK (expires_at_utc > retrieved_at_utc),
    CHECK (observed_at_utc IS NULL OR observed_at_utc <= retrieved_at_utc)
);
CREATE INDEX ix_evidence_org_state_time ON evidence (organization_id,status,retrieved_at_utc DESC,id DESC);
CREATE INDEX ix_evidence_policy_expiry ON evidence (source_policy_id,expires_at_utc);
CREATE INDEX ix_evidence_expiry ON evidence (expires_at_utc,id);
CREATE INDEX ix_evidence_site ON evidence (organization_id,site_id);

CREATE TABLE field_evidence (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    organization_id bigint NOT NULL REFERENCES organizations(id) ON DELETE RESTRICT,
    site_id bigint,
    evidence_id bigint NOT NULL,
    field_key varchar(40) NOT NULL CHECK (field_key IN
      ('name','sector','website','service','label','street','postal_code','city','email','phone')),
    FOREIGN KEY (organization_id,site_id) REFERENCES organization_sites (organization_id,id) ON DELETE RESTRICT,
    FOREIGN KEY (evidence_id,organization_id) REFERENCES evidence (id,organization_id) ON DELETE RESTRICT,
    UNIQUE NULLS NOT DISTINCT (organization_id,site_id,field_key,evidence_id),
    CHECK ((site_id IS NULL AND field_key IN ('name','sector','website','service'))
        OR (site_id IS NOT NULL AND field_key IN ('label','street','postal_code','city','email','phone')))
);
CREATE INDEX ix_field_evidence_reference ON field_evidence (evidence_id,organization_id);

CREATE TABLE review_signals (
    id bigint PRIMARY KEY REFERENCES evidence(id) ON DELETE RESTRICT,
    evidence_kind varchar(16) NOT NULL DEFAULT 'review' CHECK (evidence_kind='review'),
    stars smallint NOT NULL CHECK (stars BETWEEN 1 AND 4),
    written boolean NOT NULL,
    FOREIGN KEY (id,evidence_kind) REFERENCES evidence (id,kind) ON DELETE RESTRICT
);
CREATE TABLE issue_categories (
 code varchar(40) PRIMARY KEY, label varchar(100) NOT NULL
);
INSERT INTO issue_categories VALUES
 ('quality','Reinigungsqualität'), ('punctuality','Pünktlichkeit'),
 ('reachability','Erreichbarkeit'), ('communication','Kommunikation'),
 ('reliability','Zuverlässigkeit'), ('price','Preis'), ('staff_turnover','Personalwechsel');
CREATE TABLE review_issues (
    review_id bigint REFERENCES review_signals(id) ON DELETE RESTRICT,
    category_code varchar(40) REFERENCES issue_categories(code) ON DELETE RESTRICT,
    PRIMARY KEY (review_id,category_code)
);
CREATE INDEX ix_review_issue_category ON review_issues (category_code,review_id);

CREATE TABLE offer_observations (
    id bigint PRIMARY KEY REFERENCES evidence(id) ON DELETE RESTRICT,
    evidence_kind varchar(16) NOT NULL DEFAULT 'offer' CHECK (evidence_kind='offer'),
    price numeric(14,2) CHECK (price >= 0),
    currency char(3) CHECK (currency ~ '^[A-Z]{3}$'),
    tax_basis varchar(10) CHECK (tax_basis IN ('net','gross','unknown')),
    price_basis varchar(16) CHECK (price_basis IN ('hour','visit','month','year','contract','sqm','unknown')),
    area_sqm numeric(12,2) CHECK (area_sqm > 0),
    visits_per_week numeric(8,3) CHECK (visits_per_week > 0),
    contract_months integer CHECK (contract_months > 0),
    notice_days integer CHECK (notice_days >= 0),
    service_scope varchar(2000),
    FOREIGN KEY (id,evidence_kind) REFERENCES evidence (id,kind) ON DELETE RESTRICT,
    CHECK ((price IS NULL AND currency IS NULL AND tax_basis IS NULL AND price_basis IS NULL)
        OR (price IS NOT NULL AND currency IS NOT NULL AND tax_basis IS NOT NULL AND price_basis IS NOT NULL))
);

CREATE TABLE leads (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    organization_id bigint NOT NULL,
    site_id bigint NOT NULL UNIQUE,
    status varchar(24) NOT NULL DEFAULT 'new' CHECK (status IN
      ('new','verified','contact_planned','contacted','offer_created','negotiating','won','lost')),
    contact_blocked boolean NOT NULL DEFAULT false,
    revision integer NOT NULL DEFAULT 0 CHECK (revision >= 0),
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    updated_at_utc timestamptz NOT NULL DEFAULT now(),
    FOREIGN KEY (organization_id,site_id) REFERENCES organization_sites (organization_id,id) ON DELETE RESTRICT,
    UNIQUE (id,organization_id)
);
CREATE INDEX ix_leads_org ON leads (organization_id,id);
CREATE INDEX ix_leads_status ON leads (status,contact_blocked,updated_at_utc DESC,id DESC);

CREATE TABLE lead_events (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    lead_id bigint NOT NULL REFERENCES leads(id) ON DELETE RESTRICT,
    event_type varchar(24) NOT NULL CHECK (event_type IN ('status_changed','contact_blocked','contact_unblocked','reviewed','note')),
    old_status varchar(24) CHECK (old_status IN ('new','verified','contact_planned','contacted','offer_created','negotiating','won','lost')),
    new_status varchar(24) CHECK (new_status IN ('new','verified','contact_planned','contacted','offer_created','negotiating','won','lost')),
    actor_user_id varchar(450) NOT NULL CHECK (btrim(actor_user_id) <> ''),
    note varchar(2000),
    occurred_at_utc timestamptz NOT NULL DEFAULT now(),
    CHECK ((event_type='status_changed' AND old_status IS NOT NULL AND new_status IS NOT NULL AND old_status<>new_status)
        OR (event_type<>'status_changed' AND old_status IS NULL AND new_status IS NULL))
);
CREATE INDEX ix_lead_events_history ON lead_events (lead_id,occurred_at_utc DESC,id DESC);

CREATE TABLE lead_scores (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    lead_id bigint NOT NULL,
    organization_id bigint NOT NULL,
    rules_version integer NOT NULL CHECK (rules_version > 0),
    industry_fit smallint NOT NULL CHECK (industry_fit BETWEEN 0 AND 25),
    geography_fit smallint NOT NULL CHECK (geography_fit BETWEEN 0 AND 20),
    evidenced_need smallint NOT NULL CHECK (evidenced_need BETWEEN 0 AND 25),
    capacity_fit smallint NOT NULL CHECK (capacity_fit BETWEEN 0 AND 15),
    fresh_evidence smallint NOT NULL CHECK (fresh_evidence BETWEEN 0 AND 15),
    total integer GENERATED ALWAYS AS (industry_fit+geography_fit+evidenced_need+capacity_fit+fresh_evidence) STORED,
    rationale varchar(4000) NOT NULL CHECK (btrim(rationale) <> ''),
    calculated_at_utc timestamptz NOT NULL DEFAULT now(),
    FOREIGN KEY (lead_id,organization_id) REFERENCES leads (id,organization_id) ON DELETE RESTRICT,
    UNIQUE (id,organization_id)
);
CREATE INDEX ix_lead_scores_latest ON lead_scores (lead_id,calculated_at_utc DESC,id DESC);
CREATE INDEX ix_lead_scores_total ON lead_scores (total DESC,id DESC);
CREATE TABLE score_evidence (
    score_id bigint NOT NULL,
    organization_id bigint NOT NULL,
    evidence_id bigint NOT NULL,
    PRIMARY KEY (score_id,evidence_id),
    FOREIGN KEY (score_id,organization_id) REFERENCES lead_scores (id,organization_id) ON DELETE RESTRICT,
    FOREIGN KEY (evidence_id,organization_id) REFERENCES evidence (id,organization_id) ON DELETE RESTRICT
);
CREATE INDEX ix_score_evidence_reference ON score_evidence (evidence_id,organization_id);

CREATE TABLE collection_runs (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source_id integer NOT NULL REFERENCES sources(id) ON DELETE RESTRICT,
    region_id integer NOT NULL REFERENCES regions(id) ON DELETE RESTRICT,
    window_start date NOT NULL,
    window_end date NOT NULL CHECK (window_end > window_start),
    status varchar(12) NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','running','completed','failed','cancelled')),
    attempts integer NOT NULL DEFAULT 0 CHECK (attempts BETWEEN 0 AND 5),
    lease_until_utc timestamptz,
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    UNIQUE (source_id,region_id,window_start,window_end),
    CHECK ((status='running') = (lease_until_utc IS NOT NULL))
);
CREATE INDEX ix_collection_claim ON collection_runs (status,lease_until_utc,id);

CREATE TABLE ai_daily_quotas (
    provider varchar(40) NOT NULL,
    quota_date date NOT NULL,
    request_limit integer NOT NULL DEFAULT 0 CHECK (request_limit BETWEEN 0 AND 10000),
    reserved_requests integer NOT NULL DEFAULT 0 CHECK (reserved_requests >= 0 AND reserved_requests <= request_limit),
    PRIMARY KEY (provider,quota_date)
);
CREATE TABLE ai_runs (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    provider varchar(40) NOT NULL,
    quota_date date NOT NULL,
    idempotency_key uuid NOT NULL UNIQUE,
    model varchar(100) NOT NULL,
    prompt_version varchar(100) NOT NULL,
    status varchar(12) NOT NULL DEFAULT 'reserved' CHECK (status IN ('reserved','completed','failed','unknown')),
    input_tokens integer CHECK (input_tokens >= 0),
    output_tokens integer CHECK (output_tokens >= 0),
    created_at_utc timestamptz NOT NULL DEFAULT now(),
    FOREIGN KEY (provider,quota_date) REFERENCES ai_daily_quotas (provider,quota_date) ON DELETE RESTRICT
);
CREATE INDEX ix_ai_runs_quota ON ai_runs (provider,quota_date,id);
-- Reservation and ai_runs INSERT must occur in a single transaction using the
-- atomic conditional UPDATE defined in the later quota service; no calls in phase 1.

CREATE TABLE findings (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    region_id integer REFERENCES regions(id) ON DELETE RESTRICT,
    ai_run_id bigint REFERENCES ai_runs(id) ON DELETE RESTRICT,
    kind varchar(24) NOT NULL CHECK (kind IN ('market_observation','recommendation')),
    summary varchar(4000) NOT NULL CHECK (btrim(summary) <> ''),
    sample_size integer NOT NULL CHECK (sample_size >= 0),
    status varchar(12) NOT NULL DEFAULT 'draft' CHECK (status IN ('draft','verified','withdrawn')),
    created_at_utc timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_findings_region_date ON findings (region_id,status,created_at_utc DESC,id DESC);
CREATE INDEX ix_findings_ai_run ON findings (ai_run_id);
CREATE TABLE finding_evidence (
    finding_id bigint REFERENCES findings(id) ON DELETE RESTRICT,
    evidence_id bigint REFERENCES evidence(id) ON DELETE RESTRICT,
    PRIMARY KEY (finding_id,evidence_id)
);
CREATE INDEX ix_finding_evidence_reference ON finding_evidence (evidence_id,finding_id);

CREATE TABLE reports (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    region_id integer REFERENCES regions(id) ON DELETE RESTRICT,
    period_type varchar(8) NOT NULL CHECK (period_type IN ('weekly','monthly')),
    period_start date NOT NULL,
    period_end date NOT NULL CHECK (period_end > period_start),
    status varchar(12) NOT NULL DEFAULT 'draft' CHECK (status IN ('draft','verified','withdrawn')),
    as_of_utc timestamptz NOT NULL DEFAULT now(),
    UNIQUE NULLS NOT DISTINCT (region_id,period_type,period_start),
    CHECK ((period_type='weekly' AND extract(isodow FROM period_start)=1 AND period_end=period_start+7)
        OR (period_type='monthly' AND extract(day FROM period_start)=1 AND period_end=(period_start+interval '1 month')::date))
);
CREATE INDEX ix_reports_period ON reports (period_type,period_start DESC,id DESC);
CREATE TABLE report_findings (
    report_id bigint REFERENCES reports(id) ON DELETE RESTRICT,
    finding_id bigint REFERENCES findings(id) ON DELETE RESTRICT,
    PRIMARY KEY (report_id,finding_id)
);
CREATE INDEX ix_report_findings_reference ON report_findings (finding_id,report_id);

COMMIT;
