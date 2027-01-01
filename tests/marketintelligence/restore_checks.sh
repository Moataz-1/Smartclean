#!/usr/bin/env bash
# Synthetic market records in the dedicated, labelled CI database only.
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && -n "${RUNNER_TEMP:-}" ]]
container=smartclean-t21-pg
[[ "$(docker inspect --format '{{index .Config.Labels "smartclean.test"}}' "$container")" == ci ]]
psql_test() {
  local db="$1"; shift
  docker exec -i "$container" psql -X -v ON_ERROR_STOP=1 -U smartclean_perf_test -d "$db" -At "$@"
}
source_db=smartclean_performance_test
restore_db=smartclean_restore_test
case "${1:-}" in
  seed)
    psql_test "$source_db" <<'SQL'
BEGIN;
UPDATE marketintelligence.sources SET enabled=true WHERE code='synthetic';
INSERT INTO marketintelligence.source_policies
(source_id,version,decision,allow_collection,allow_storage,max_retention_days,permitted_fields,terms_reference,reviewed_at_utc,reviewed_by,valid_until_utc)
SELECT id,2,'approved',true,true,10,'["name","sector","website","service","label","city","region"]'::jsonb,
'Fiktive Backup-Freigabe',now(),'ci-fixture',now()+interval '10 days'
FROM marketintelligence.sources WHERE code='synthetic';
INSERT INTO marketintelligence.organizations(name,normalized_name,sector_code,verification_state,verified_at_utc)
VALUES ('Fiktive Backup GmbH','FIKTIVE BACKUP GMBH','sme','verified',now());
INSERT INTO marketintelligence.organization_sites(organization_id,region_id,site_key,label,city,verified_at_utc)
SELECT o.id,r.id,'00000000-0000-4000-8000-000000000001','Testbüro','Gifhorn',now()
FROM marketintelligence.organizations o CROSS JOIN marketintelligence.regions r
WHERE o.name='Fiktive Backup GmbH' AND r.code='gifhorn';
INSERT INTO marketintelligence.competitors(organization_id)
SELECT id FROM marketintelligence.organizations WHERE name='Fiktive Backup GmbH';
INSERT INTO marketintelligence.source_identities(source_id,external_key,source_policy_id,organization_id,expires_at_utc)
SELECT s.id,'00000000-0000-4000-8000-000000000002',p.id,o.id,now()+interval '10 days'
FROM marketintelligence.sources s JOIN marketintelligence.source_policies p ON p.source_id=s.id AND p.version=2
CROSS JOIN marketintelligence.organizations o WHERE s.code='synthetic' AND o.name='Fiktive Backup GmbH';
INSERT INTO marketintelligence.evidence(organization_id,site_id,source_id,source_policy_id,kind,imported_by,record_key,source_reference,expires_at_utc,status,facts)
SELECT i.organization_id,st.id,i.source_id,i.source_policy_id,'business_fact','ci-fixture',
'00000000-0000-4000-8000-000000000003','Fiktiver Nachweis',now()+interval '10 days','verified','{"services":"Büroreinigung"}'
FROM marketintelligence.source_identities i JOIN marketintelligence.organization_sites st ON st.organization_id=i.organization_id;
INSERT INTO marketintelligence.field_evidence(organization_id,site_id,evidence_id,field_key)
SELECT organization_id,site_id,id,'city' FROM marketintelligence.evidence;
INSERT INTO marketintelligence.ai_daily_quotas(provider,quota_date,request_limit,reserved_requests)
VALUES ('synthetic',current_date,5,1);
INSERT INTO marketintelligence.ai_runs(provider,quota_date,idempotency_key,model,prompt_version,status,result)
VALUES ('synthetic',current_date,'00000000-0000-4000-8000-000000000004','fixed-fixture-v1','fixture-v1','completed',
'{"category":"quality","observation":"Synthetisches Testsignal","evidenceKey":"fixture-01"}');
COMMIT;
SQL
    ;;
  verify)
    for table in regions sectors organizations organization_sites competitors sources source_policies source_identities evidence field_evidence ai_daily_quotas ai_runs; do
      query="SELECT count(*) || ':' || md5(COALESCE(string_agg(to_jsonb(t)::text, '|' ORDER BY to_jsonb(t)::text), '')) FROM marketintelligence.$table t"
      original=$(psql_test "$source_db" -c "$query")
      restored=$(psql_test "$restore_db" -c "$query")
      [[ "$original" == "$restored" && "$restored" != 0:* ]]
    done
    [[ "$(psql_test "$restore_db" -c 'SELECT count(*) FROM marketintelligence.current_organizations')" == 1 ]]
    [[ "$(psql_test "$restore_db" -c 'SELECT count(*) FROM marketintelligence.current_sites')" == 1 ]]
    [[ "$(psql_test "$restore_db" -c 'SELECT count(*) FROM marketintelligence.current_evidence')" == 1 ]]
    echo "PASS: Market Intelligence 12 populated tables and 3 current-evidence views restored."
    ;;
  *) exit 2 ;;
esac
