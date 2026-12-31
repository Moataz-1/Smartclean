#!/usr/bin/env bash
# This does not back up or restore any live database. It is intentionally CI-only.
set -euo pipefail
if [[ "${GITHUB_ACTIONS:-}" != true || -z "${RUNNER_TEMP:-}" ]]; then
  echo "Disposable CI environment required." >&2
  exit 1
fi
container=smartclean-t21-pg
role=smartclean_perf_test
source_db=smartclean_performance_test
restore_db=smartclean_restore_test
upgrade_db=smartclean_migration_test
[[ "$(docker inspect --format '{{index .Config.Labels "smartclean.test"}}' "$container")" == ci ]] || {
  echo "Dedicated labelled test container required." >&2
  exit 1
}
psql_test() {
  local database="$1"; shift
  docker exec "$container" psql -X -v ON_ERROR_STOP=1 -U "$role" -d "$database" -At "$@"
}
test "$(psql_test "$source_db" -c 'SELECT current_database()')" = "$source_db"
psql_test "$source_db" -c "
WITH inserted_company AS (
    INSERT INTO cleancheck.\"Companies\"
        (\"Name\", \"Street\", \"HouseNumber\",
         \"ZipCode\", \"City\", \"IsActive\", \"CreatedAtUtc\")
    VALUES
        ('Backup Test Company', 'Test Street', '10',
         '38518', 'Gifhorn', true, CURRENT_TIMESTAMP)
    RETURNING \"Id\"
)
INSERT INTO cleancheck.\"CompanyCustomers\"
    (\"CompanyId\", \"CustomerUserId\", \"CreatedAtUtc\")
SELECT c.\"Id\", u.\"Id\", CURRENT_TIMESTAMP
FROM inserted_company c
CROSS JOIN public.\"AspNetUsers\" u
WHERE u.\"Email\" = 'performance@example.invalid';
"

test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."Companies"')" = 1

test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."CompanyCustomers"')" = 1
psql_test "$source_db" -c "
WITH inserted_location AS (
    INSERT INTO cleancheck.\"CleaningLocations\"
        (\"CompanyId\", \"Name\", \"Street\", \"HouseNumber\",
         \"ZipCode\", \"City\", \"AreaInSquareMeters\",
         \"IsActive\", \"CreatedAtUtc\")
    SELECT
        c.\"Id\", 'Backup Test Location', 'Test Street',
        '20', '38518', 'Gifhorn', 150.50,
        true, CURRENT_TIMESTAMP
    FROM cleancheck.\"Companies\" c
    WHERE c.\"Name\" = 'Backup Test Company'
    RETURNING \"Id\", \"CompanyId\"
)
INSERT INTO cleancheck.\"CustomerLocationAccess\"
    (\"CompanyId\", \"CompanyCustomerId\",
     \"LocationId\", \"GrantedAtUtc\")
SELECT
    l.\"CompanyId\", cc.\"Id\",
    l.\"Id\", CURRENT_TIMESTAMP
FROM inserted_location l
JOIN cleancheck.\"CompanyCustomers\" cc
    ON cc.\"CompanyId\" = l.\"CompanyId\";
"

test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."CleaningLocations"')" = 1

test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."CustomerLocationAccess"')" = 1

# Seed one complete contract and monthly snapshot in the disposable source database.
psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."Contracts"
    ("CompanyId", "ContractNumber", "StartDate", "EndDate", "Currency", "Status", "CreatedAtUtc")
SELECT "Id", 'BACKUP-CC04', DATE '2027-01-01', DATE '2027-12-31', 'EUR', 1, CURRENT_TIMESTAMP
FROM cleancheck."Companies" WHERE "Name" = 'Backup Test Company';

INSERT INTO cleancheck."ContractLocations"
    ("CompanyId", "ContractId", "LocationId", "AgreedMonthlyRevenue", "StartDate", "EndDate")
SELECT c."CompanyId", c."Id", l."Id", 500.50, DATE '2027-01-01', DATE '2027-12-31'
FROM cleancheck."Contracts" c
JOIN cleancheck."CleaningLocations" l ON l."CompanyId" = c."CompanyId"
WHERE c."ContractNumber" = 'BACKUP-CC04';

INSERT INTO cleancheck."ContractMonths"
    ("ContractId", "Month", "Status", "ClosedAtUtc")
SELECT "Id", DATE '2027-01-01', 1, CURRENT_TIMESTAMP
FROM cleancheck."Contracts" WHERE "ContractNumber" = 'BACKUP-CC04';

INSERT INTO cleancheck."ContractLocationMonths"
    ("ContractId", "ContractMonthId", "ContractLocationId", "RevenueNet",
     "EmployeeCosts", "EmployerCosts", "MaterialCosts", "TransportCosts", "OtherAllocatedCosts")
SELECT m."ContractId", m."Id", l."Id", 500.50, 200, 40, 30, 20, 10
FROM cleancheck."ContractMonths" m
JOIN cleancheck."ContractLocations" l ON l."ContractId" = m."ContractId";
SQL
)"
for table in Contracts ContractLocations ContractMonths ContractLocationMonths; do
  test "$(psql_test "$source_db" -c "SELECT count(*) FROM cleancheck.\"$table\"")" = 1
done
echo "PASS: contract and monthly snapshot test data created."
psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."EmployeeLocationAssignments"
    ("CompanyId", "LocationId", "EmployeeUserId", "AssignmentType", "StartDate", "EndDate", "CreatedAtUtc")
SELECT l."CompanyId", l."Id", u."Id", 0, DATE '2027-01-01', DATE '2027-12-31', CURRENT_TIMESTAMP
FROM cleancheck."CleaningLocations" l
CROSS JOIN public."AspNetUsers" u
WHERE l."Name" = 'Backup Test Location' AND u."Email" = 'cc05-employee@example.invalid';
SQL
)"
test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."EmployeeLocationAssignments"')" = 1
echo "PASS: CC-05 employee assignment backup data created."

# Preserve an approved plan, its immutable task, and a completed cleaning with a real participant.
psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."CleaningPlans"
    ("CompanyId","LocationId","Version","Revision","WorkdayMask","EffectiveFrom","CreatedAtUtc","ApprovedAtUtc")
SELECT "CompanyId","Id",1,2,127,DATE '2027-01-01',CURRENT_TIMESTAMP,CURRENT_TIMESTAMP
FROM cleancheck."CleaningLocations" WHERE "Name" = 'Backup Test Location';

INSERT INTO cleancheck."CleaningPlanItems" ("PlanId","Area","Description","Frequency","Position")
SELECT "Id",'Büro','Boden wischen',0,1 FROM cleancheck."CleaningPlans";

INSERT INTO cleancheck."CleaningExecutions"
    ("CompanyId","LocationId","PlanId","WorkDate","StartedAtUtc","CompletedAtUtc","Revision")
SELECT "CompanyId","LocationId","Id",DATE '2027-01-04',CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,3
FROM cleancheck."CleaningPlans";

INSERT INTO cleancheck."CleaningExecutionParticipants" ("ExecutionId","EmployeeUserId","JoinedAtUtc","SignedAtUtc")
SELECT e."Id",u."Id",CURRENT_TIMESTAMP,CURRENT_TIMESTAMP
FROM cleancheck."CleaningExecutions" e CROSS JOIN public."AspNetUsers" u
WHERE u."Email" = 'cc05-employee@example.invalid';

INSERT INTO cleancheck."CleaningExecutionChecks"
    ("ExecutionId","PlanId","PlanItemId","CheckedByParticipantId","CheckedAtUtc")
SELECT e."Id",e."PlanId",i."Id",p."Id",CURRENT_TIMESTAMP
FROM cleancheck."CleaningExecutions" e
JOIN cleancheck."CleaningPlanItems" i ON i."PlanId" = e."PlanId"
JOIN cleancheck."CleaningExecutionParticipants" p ON p."ExecutionId" = e."Id";
SQL
)"
for table in CleaningPlans CleaningPlanItems CleaningExecutions CleaningExecutionParticipants CleaningExecutionChecks; do
  test "$(psql_test "$source_db" -c "SELECT count(*) FROM cleancheck.\"$table\"")" = 1
done
echo "PASS: plan version and completed cleaning backup data created."

psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."SiteEvaluations"
    ("CompanyId","LocationId","CustomerUserId","Kind","PeriodStart","PeriodEnd","Stars","CleanlinessStars","ThoroughnessStars","ChecklistStars","Comment","PublicComment","Publication","SubmittedAtUtc","Revision")
SELECT l."CompanyId",l."Id",u."Id",1,DATE '2026-01-01',DATE '2026-01-31',4,4,4,4,'Interner Test','Öffentlicher Test',1,CURRENT_TIMESTAMP,1
FROM cleancheck."CleaningLocations" l CROSS JOIN public."AspNetUsers" u
WHERE u."Email" = 'performance@example.invalid';
SQL
)"
test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."SiteEvaluations"')" = 1

psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."CleaningComplaints"
    ("CompanyId","LocationId","ExecutionId","Category","Title","IssueKey","Description","Status","CreatedAtUtc","ResponseDueAtUtc","RequiresVisit","Revision")
SELECT e."CompanyId",e."LocationId",e."Id",3,'Boden','BODEN','Test',0,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP + INTERVAL '6 hours',false,1
FROM cleancheck."CleaningExecutions" e;
INSERT INTO cleancheck."ComplaintEvents" ("ComplaintId","Status","CreatedAtUtc","Revision")
SELECT "Id",0,CURRENT_TIMESTAMP,1 FROM cleancheck."CleaningComplaints";
INSERT INTO cleancheck."OfficeInspections" ("CompanyId","LocationId","Month","InspectedAtUtc")
SELECT "CompanyId","Id",DATE '2026-01-01',CURRENT_TIMESTAMP FROM cleancheck."CleaningLocations";
INSERT INTO cleancheck."OfficeInspectionItems" ("InspectionId","Area","Condition","Observation")
SELECT "Id",0,0,'Test' FROM cleancheck."OfficeInspections";
INSERT INTO cleancheck."OfficeInspectionPhotos" ("ItemId","Jpeg","CreatedAtUtc")
SELECT "Id",decode('ffd8ffd9','hex'),CURRENT_TIMESTAMP FROM cleancheck."OfficeInspectionItems";
SQL
)"
for table in CleaningComplaints ComplaintEvents OfficeInspections OfficeInspectionItems OfficeInspectionPhotos; do
  test "$(psql_test "$source_db" -c "SELECT count(*) FROM cleancheck.\"$table\"")" = 1
done

psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO cleancheck."SiteMonthlyReports" ("CompanyId","LocationId","Month","SnapshotJson","Pdf","CreatedAtUtc")
SELECT "CompanyId","Id",DATE '2027-01-01','{}',convert_to('%PDF-1.4','UTF8'),CURRENT_TIMESTAMP FROM cleancheck."CleaningLocations";
INSERT INTO cleancheck."ReportEmailPreferences" ("CompanyCustomerId","Enabled")
SELECT "Id",true FROM cleancheck."CompanyCustomers";
INSERT INTO public."EmailJobs" ("Id","Type","Status","UserId","Attempts","CreatedAtUtc","NextAttemptAtUtc")
SELECT '9ff64737-07dd-4b9d-a1bb-446bb17a1eca'::uuid,3,0,"CustomerUserId",0,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP
FROM cleancheck."CompanyCustomers";
INSERT INTO cleancheck."ReportEmailDeliveries" ("ReportId","CompanyCustomerId","JobId")
SELECT r."Id",c."Id",'9ff64737-07dd-4b9d-a1bb-446bb17a1eca'::uuid
FROM cleancheck."SiteMonthlyReports" r JOIN cleancheck."CompanyCustomers" c ON r."CompanyId"=c."CompanyId";
INSERT INTO cleancheck."MonthlyBonuses" ("FinanceId","ReportId","MaximumCents","AwardedCents","QualityBasisPoints","ScheduledDays","CompletedDays","CreatedAtUtc","ApprovedAtUtc")
SELECT f."Id",r."Id",4010,4010,10000,1,1,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP
FROM cleancheck."ContractLocationMonths" f CROSS JOIN cleancheck."SiteMonthlyReports" r;
INSERT INTO cleancheck."MonthlyBonusShares" ("BonusId","ParticipantId","AmountCents")
SELECT b."Id",p."Id",4010 FROM cleancheck."MonthlyBonuses" b CROSS JOIN cleancheck."CleaningExecutionParticipants" p;
INSERT INTO cleancheck."CleanCheckNotifications" ("RecipientUserId","RecipientRole","CompanyId","LocationId","EventKey","Message","CreatedAtUtc")
SELECT c."CustomerUserId",'Customer',r."CompanyId",r."LocationId",'backup:monthly','Monatsbericht',CURRENT_TIMESTAMP
FROM cleancheck."SiteMonthlyReports" r JOIN cleancheck."CompanyCustomers" c ON r."CompanyId"=c."CompanyId";
SQL
)"
for table in SiteMonthlyReports ReportEmailPreferences ReportEmailDeliveries MonthlyBonuses MonthlyBonusShares CleanCheckNotifications; do
  test "$(psql_test "$source_db" -c "SELECT count(*) FROM cleancheck.\"$table\"")" = 1
done

# Preserve actual end and the administrator's recorded excuse, without a fake signature or bonus share.
psql_test "$source_db" -c "$(cat <<'SQL'
UPDATE cleancheck."Contracts" SET "Status"=3, "ActualEndDate"=DATE '2027-01-31'
WHERE "ContractNumber"='BACKUP-CC04';
INSERT INTO cleancheck."CleaningExecutionParticipants"
  ("ExecutionId","JoinedAtUtc","ExcusedAtUtc","ExcusedByUserId","ExcuseReason")
SELECT e."Id",CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,u."Id",'Backup: fehlende Bestätigung'
FROM cleancheck."CleaningExecutions" e CROSS JOIN public."AspNetUsers" u
WHERE u."Email"='performance@example.invalid';
SQL
)"
test "$(psql_test "$source_db" -c 'SELECT count(*) FROM cleancheck."CleaningExecutionParticipants" WHERE "ExcusedAtUtc" IS NOT NULL AND "SignedAtUtc" IS NULL')" = 1

echo "PASS: CleanCheck backup test data created."
psql_test "$source_db" -c "$(cat <<'SQL'
INSERT INTO emailagent."MailboxCheckpoints" ("Id","UidValidity","LastUid","InitializedAtUtc")
VALUES ('backup-fixture',1,1,CURRENT_TIMESTAMP);
INSERT INTO emailagent."Messages" ("Id","MailboxId","UidValidity","Uid","ReceivedAtUtc","UpdatedAtUtc","Stage","Revision","Original","Category","Priority","IsRead")
VALUES ('00000000-0000-0000-0000-000000000101','backup-fixture',1,1,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,2,1,decode('010203','hex'),0,0,false);
INSERT INTO emailagent."Attachments" ("Id","MessageId","Metadata","Content","Size","Status")
VALUES ('00000000-0000-0000-0000-000000000102','00000000-0000-0000-0000-000000000101',decode('0102','hex'),decode('0304','hex'),2,'Pending');
INSERT INTO emailagent."DailyQuota" ("Day","Requests") VALUES (CURRENT_DATE,1);
SQL
)"
echo "PASS: synthetic email-agent backup rows created."

archive="$RUNNER_TEMP/smartclean-disposable.dump"
trap 'rm -f -- "$archive"' EXIT
docker exec "$container" pg_dump -U "$role" --format=custom --no-owner --no-acl "$source_db" > "$archive"
test -s "$archive"
echo "PASS: PostgreSQL custom-format backup produced."
# No destructive drop: both destination databases must be new.
docker exec "$container" createdb -U "$role" "$restore_db"
docker exec "$container" createdb -U "$role" "$upgrade_db"
docker exec -i "$container" pg_restore -U "$role" --exit-on-error --single-transaction --no-owner --no-acl -d "$restore_db" < "$archive"
echo "PASS: backup restored into a separate empty database."
# Compare ordered row fingerprints (not the actual values or credentials).
for table in Products Categories Photos Addresses AspNetUsers AspNetRoles AspNetUserRoles AspNetUserClaims AspNetRoleClaims AspNetUserLogins AspNetUserTokens EmailJobs __EFMigrationsHistory; do
  query="SELECT count(*) || ':' || md5(COALESCE(string_agg(to_jsonb(t)::text, '|' ORDER BY to_jsonb(t)::text), '')) FROM \"$table\" t"
  original=$(psql_test "$source_db" -c "$query")
  restored=$(psql_test "$restore_db" -c "$query")
  if [[ "$original" != "$restored" ]]; then
    echo "FAIL: restored fingerprint differs for $table" >&2
    exit 1
  fi
  echo "PASS: restored rows match $table."
done
index=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_indexes WHERE tablename='AspNetUserRoles' AND indexname='IX_AspNetUserRoles_UserId' AND indexdef LIKE 'CREATE UNIQUE INDEX%'")
test "$index" = 1
fk=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_constraint WHERE conname='FK_Products_Categories_CategoryId' AND confdeltype='r'")
test "$fk" = 1
echo "PASS: unique single-role index and restrictive category foreign key survived restore."

for table in Companies CompanyCustomers CleaningLocations CustomerLocationAccess Contracts ContractLocations ContractMonths ContractLocationMonths EmployeeLocationAssignments CleaningPlans CleaningPlanItems CleaningExecutions CleaningExecutionParticipants CleaningExecutionChecks SiteEvaluations CleaningComplaints ComplaintEvents OfficeInspections OfficeInspectionItems OfficeInspectionPhotos SiteMonthlyReports ReportEmailPreferences ReportEmailDeliveries MonthlyBonuses MonthlyBonusShares CleanCheckNotifications; do
  query="SELECT count(*) || ':' || md5(COALESCE(string_agg(to_jsonb(t)::text, '|' ORDER BY to_jsonb(t)::text), '')) FROM cleancheck.\"$table\" t"

  original=$(psql_test "$source_db" -c "$query")
  restored=$(psql_test "$restore_db" -c "$query")

  if [[ "$original" != "$restored" ]]; then
    echo "FAIL: restored CleanCheck data differs for $table" >&2
    exit 1
  fi

  echo "PASS: restored CleanCheck rows match $table."
done

cleancheck_index=$(psql_test "$restore_db" -c "
SELECT count(*)
FROM pg_indexes
WHERE schemaname = 'cleancheck'
AND tablename = 'CompanyCustomers'
AND indexname = 'IX_CompanyCustomers_CompanyId_CustomerUserId'
AND indexdef LIKE 'CREATE UNIQUE INDEX%'
")

test "$cleancheck_index" = 1

echo "PASS: CleanCheck unique index survived restore."
location_access_index=$(psql_test "$restore_db" -c "
SELECT count(*)
FROM pg_indexes
WHERE schemaname = 'cleancheck'
AND tablename = 'CustomerLocationAccess'
AND indexname = 'IX_CustomerLocationAccess_CompanyCustomerId_LocationId'
AND indexdef LIKE 'CREATE UNIQUE INDEX%'
")

test "$location_access_index" = 1

location_access_fks=$(psql_test "$restore_db" -c "
SELECT count(*)
FROM pg_constraint
WHERE conrelid = 'cleancheck.\"CustomerLocationAccess\"'::regclass
AND contype = 'f'
AND cardinality(conkey) = 2
AND (
    (
        confrelid = 'cleancheck.\"CompanyCustomers\"'::regclass
        AND confdeltype = 'c'
    )
    OR
    (
        confrelid = 'cleancheck.\"CleaningLocations\"'::regclass
        AND confdeltype = 'r'
    )
)
")

test "$location_access_fks" = 2

echo "PASS: CleanCheck location unique index and composite foreign keys survived restore."
# Four contract tables have seven foreign keys; four unique business indexes.
contract_fk_count=$(psql_test "$restore_db" -c "
SELECT count(*) FROM pg_constraint
WHERE contype = 'f'
AND conrelid IN (
  'cleancheck.\"Contracts\"'::regclass,
  'cleancheck.\"ContractLocations\"'::regclass,
  'cleancheck.\"ContractMonths\"'::regclass,
  'cleancheck.\"ContractLocationMonths\"'::regclass
)")
test "$contract_fk_count" = 7
contract_unique_count=$(psql_test "$restore_db" -c "
SELECT count(*) FROM pg_indexes
WHERE schemaname = 'cleancheck' AND indexdef LIKE 'CREATE UNIQUE INDEX%'
AND indexname IN (
    'IX_Contracts_ContractNumber',
    'IX_ContractLocations_ContractId_LocationId',
    'IX_ContractMonths_ContractId_Month',
    'IX_ContractLocationMonths_ContractMonthId_ContractLocationId'
)")
test "$contract_unique_count" = 4
echo "PASS: all contract foreign keys and business unique indexes survived restore."

assignment_constraints=$(psql_test "$restore_db" -c "$(cat <<'SQL'
SELECT count(*) FROM pg_constraint
WHERE conrelid = 'cleancheck."EmployeeLocationAssignments"'::regclass
AND ((conname = 'FK_EmployeeAssignments_Locations' AND contype = 'f' AND cardinality(conkey) = 2 AND confdeltype = 'r')
 OR (conname = 'FK_EmployeeAssignments_Users' AND contype = 'f' AND confdeltype = 'c')
 OR (conname IN ('CK_EmployeeAssignments_Dates','CK_EmployeeAssignments_Type') AND contype = 'c'))
SQL
)")
test "$assignment_constraints" = 4
assignment_index=$(psql_test "$restore_db" -c "
SELECT count(*) FROM pg_indexes WHERE schemaname = 'cleancheck'
AND indexname = 'IX_EmployeeAssignments_Location_Employee_Start'
AND indexdef LIKE 'CREATE UNIQUE INDEX%'
")
test "$assignment_index" = 1
echo "PASS: employee assignment constraints and unique index survived restore."


workflow_fk_count=$(psql_test "$restore_db" -c "$(cat <<'SQL'
SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conrelid IN (
    'cleancheck."CleaningPlans"'::regclass, 'cleancheck."CleaningPlanItems"'::regclass,
    'cleancheck."CleaningExecutions"'::regclass, 'cleancheck."CleaningExecutionParticipants"'::regclass,
    'cleancheck."CleaningExecutionChecks"'::regclass)
SQL
)")
test "$workflow_fk_count" = 11
workflow_unique_count=$(psql_test "$restore_db" -c "
SELECT count(*) FROM pg_indexes WHERE schemaname = 'cleancheck' AND indexdef LIKE 'CREATE UNIQUE INDEX%'
AND indexname IN ('IX_CleaningPlans_Location_Version','IX_CleaningPlans_OneDraft',
 'IX_CleaningPlans_Location_Effective','IX_CleaningPlanItems_Plan_Position',
 'IX_CleaningExecutions_Location_Date','IX_CleaningParticipants_Execution_Employee',
 'IX_CleaningChecks_Execution_Item')")
test "$workflow_unique_count" = 7
echo "PASS: cleaning workflow composite relationships and unique indexes survived restore."

evaluation_fk=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_constraint WHERE conrelid = 'cleancheck.\"SiteEvaluations\"'::regclass AND contype = 'f'")
test "$evaluation_fk" = 2
evaluation_index=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_indexes WHERE schemaname = 'cleancheck' AND indexname = 'IX_SiteEvaluations_Site_Period' AND indexdef LIKE 'CREATE UNIQUE INDEX%'")
test "$evaluation_index" = 1
echo "PASS: evaluation constraints and unique index survived restore."

quality_indexes=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_indexes WHERE schemaname = 'cleancheck' AND indexdef LIKE 'CREATE UNIQUE INDEX%' AND indexname IN ('IX_ComplaintEvents_Revision','IX_OfficeInspections_Site_Month','IX_OfficeInspectionItems_Inspection_Area','IX_OfficeInspectionPhotos_Item')")
test "$quality_indexes" = 4
echo "PASS: complaint history and monthly office inspection unique indexes survived restore."

monthly_indexes=$(psql_test "$restore_db" -c "
SELECT count(*) FROM pg_indexes WHERE schemaname='cleancheck'
AND indexname IN (
'IX_SiteMonthlyReports_Site_Month','IX_ReportEmailPreferences_Customer',
'IX_ReportEmailDeliveries_Report_Customer','IX_ReportEmailDeliveries_Job',
'IX_MonthlyBonuses_Finance','IX_MonthlyBonusShares_Bonus_Participant',
'IX_CleanCheckNotifications_Recipient_Event')
AND indexdef LIKE 'CREATE UNIQUE INDEX%';
")
test "$monthly_indexes" = 7
echo "PASS: monthly reporting, bonus and notification unique indexes survived restore."

# Verify the new audit and contract-end data survived the restore and that the FK/check constraints exist.
test "$(psql_test "$restore_db" -c 'SELECT count(*) FROM cleancheck."Contracts" WHERE "Status"=3 AND "ActualEndDate" IS NOT NULL')" = 1
test "$(psql_test "$restore_db" -c 'SELECT count(*) FROM cleancheck."CleaningExecutionParticipants" WHERE "ExcusedAtUtc" IS NOT NULL AND "ExcusedByUserId" IS NOT NULL AND "ExcuseReason" IS NOT NULL AND "SignedAtUtc" IS NULL')" = 1
test "$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_constraint WHERE conname='CK_CleaningParticipants_Excuse' AND contype='c'")" = 1
test "$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_constraint WHERE conname='FK_CleaningParticipants_ExcusedBy' AND contype='f' AND confdeltype='n'")" = 1
test "$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_constraint WHERE conname='CK_Contracts_ActualEnd' AND contype='c'")" = 1
echo "PASS: actual contract-end date and administrative excuse audit survived restore."

for table in MailboxCheckpoints Messages Attachments DailyQuota; do
  query="SELECT count(*) || ':' || md5(COALESCE(string_agg(to_jsonb(t)::text, '|' ORDER BY to_jsonb(t)::text), '')) FROM emailagent.\"$table\" t"
  original=$(psql_test "$source_db" -c "$query")
  restored=$(psql_test "$restore_db" -c "$query")
  test "$original" = "$restored"
  echo "PASS: restored E-Mail-Assistent rows match $table."
done
agent_unique=$(psql_test "$restore_db" -c "SELECT count(*) FROM pg_indexes WHERE schemaname='emailagent' AND indexname='IX_Messages_MailboxId_UidValidity_Uid' AND indexdef LIKE 'CREATE UNIQUE INDEX%'")
test "$agent_unique" = 1
