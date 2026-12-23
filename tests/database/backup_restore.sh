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
