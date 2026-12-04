#!/usr/bin/env bash
# Tests of the value check (load.sh --check-values, and the check inside a load). SYNTHETIC, THROWAWAY targets only.
# Needs: TSR_DST_CLIENT (no default, on purpose; a migrated throwaway PostgreSQL holding only synthetic rows) and the parity MariaDB.
# It builds the scratch source, loads it, runs the check on the clean load (zero differences), then changes ONE value in the target
# three times (an integer, a date, a NULL made non-null) and the check must name exactly that table and column each time.
# Prints counts and result lines only.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$ROOT"
LOAD=tools/data-load/load.sh
tools/data-load/test/require-synthetic.sh

MYSQL_PWD="$(sed -n 's/^PARITY_DB_ROOT_PASSWORD=//p' tools/parity-php/parity.env)"; export MYSQL_PWD
export TSR_SRC_CLIENT="docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot tsr_synth_s2"
export TSR_DST_CLIENT
dst() { $TSR_DST_CLIENT -X -q -At -v ON_ERROR_STOP=1; }
fail() { echo "VALUE TEST FAILED: $*" >&2; exit 1; }
ok() { echo "ok - $*"; }
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
DB="$(echo "select current_database()" | dst)"

check() { RC=0; "$LOAD" --check-values --report-dir "$WORK/$1" </dev/null >"$WORK/$1.out" 2>&1 || RC=$?; }
diffs() { grep '^DIFF ' "$WORK/$1.out" || true; }
# mutate NAME SQL EXPECTED-DIFF-LINE: apply SQL to the target, check, expect exactly that one DIFF line and a non-zero exit, then revert via REVERT.
mutate() {
  local name="$1" change="$2" revert="$3" want="$4"
  echo "$change" | dst >/dev/null
  check "$name"
  echo "$revert" | dst >/dev/null
  [ "$RC" = 1 ] || fail "$name: the check exited $RC, not 1"
  [ "$(diffs "$name")" = "$want" ] || fail "$name: expected exactly '$want', got: $(diffs "$name" | tr '\n' '|')"
  grep -qi '^RESULT: .*value' "$WORK/$name.out" || fail "$name: the RESULT line does not mention the value difference"
  ok "$name: exactly '$want'"
}

echo "--- build the scratch source, load it clean"
tools/parity-php/s2-source.sh >/dev/null
echo "set client_min_messages = warning; drop schema if exists staging cascade" | dst >/dev/null
"$LOAD" --truncate --yes-truncate "$DB" --report-dir "$WORK/load" </dev/null >"$WORK/load.out" 2>&1 || fail "the load exited non-zero"
grep -q '^== Value check' "$WORK/load.out" || fail "the load report has no value check section"
grep -q '^RESULT: every exported row was loaded' "$WORK/load.out" || fail "the clean load did not end complete"
[ -z "$(grep '^DIFF ' "$WORK/load.out" || true)" ] || fail "the value check inside the load reports differences on a clean load"
grep -Eq '^(export|total) +[0-9]+ s' "$WORK/load.out" && grep -Eq '^domain .*[0-9]+ s' "$WORK/load.out" || fail "the load report has no timing lines"
ok "a clean load: the value check inside it reports 0 differences, and the report has timing"

echo "--- 1. --check-values alone on the loaded target: zero differences"
check clean
[ "$RC" = 0 ] || fail "the check on a clean load exited $RC"
[ -z "$(diffs clean)" ] || fail "differences on a clean load: $(diffs clean | tr '\n' '|')"
grep -Eq '^coverage: [0-9]+ column comparisons \([0-9]+ non-null count only, [0-9]+ also' "$WORK/clean.out" || fail "no coverage line"
[ "$(echo "select count(*) from pg_namespace where nspname = 'staging'" | dst)" = 0 ] || fail "--check-values left schema staging behind"
ok "no differences, coverage line printed, staging dropped"

echo "--- 2. the columns no pair loads are exactly the known ones"
want_unloaded="account_deletion_requests.active_token"
got_unloaded="$(sed -n 's/^not loaded by any pair: //p' "$WORK/clean.out" | tr ',' '\n' | sed 's/^ *//' | sort | grep -v '^users\.' || true)"
[ "$got_unloaded" = "$want_unloaded" ] || fail "unexpected unloaded columns outside users: $got_unloaded"
n_users="$(sed -n 's/^not loaded by any pair: //p' "$WORK/clean.out" | tr ',' '\n' | sed 's/^ *//' | grep -c '^users\.' || true)"
[ "$n_users" = 8 ] || fail "expected the 8 unread users columns, found $n_users"
ok "8 unread users columns and account_deletion_requests.active_token, nothing else"

echo "--- 3. one changed value, three kinds: each is named"
mutate min "update identity.users set createdon = timestamptz '1990-01-01 00:00:00+00' where id = 960001" \
  "update identity.users set createdon = timestamptz '2026-01-15 10:20:30+00' where id = 960001" "DIFF identity.users createdon min"
mutate boolean "update access.class_access_rule_conditions set negate = not negate where id = (select min(id) from access.class_access_rule_conditions)" \
  "update access.class_access_rule_conditions set negate = not negate where id = (select min(id) from access.class_access_rule_conditions)" \
  "DIFF access.class_access_rule_conditions negate true"
mutate integer "update classes.syllabus set sort_order = 5 where id = 960001" "update classes.syllabus set sort_order = 1 where id = 960001" \
  "DIFF classes.syllabus sort_order sum"
mutate date "update identity.users set createdon = timestamptz '2099-01-01 00:00:00+00' where id = 960001" \
  "update identity.users set createdon = timestamptz '2026-01-15 10:20:30+00' where id = 960001" \
  "DIFF identity.users createdon max"
mutate null_made_nonnull "update classes.syllabus set deleted_at = timestamptz '2026-04-01 00:00:00+00' where id = 960001" \
  "update classes.syllabus set deleted_at = null where id = 960001" "DIFF classes.syllabus deleted_at nonnull"
check after
[ "$RC" = 0 ] && [ -z "$(diffs after)" ] || fail "the reverts did not restore a clean state"
ok "after the reverts the check is clean again"

echo "--- 4. a row-count difference is named"
echo "delete from classes.tags where id = 960001" | dst >/dev/null
check rows
echo "insert into classes.tags (id, name, created_at, created_by) values (960001, 'tag 🌙', timestamptz '2026-02-01 08:00:00+00', 960001)" | dst >/dev/null
[ "$RC" = 1 ] && diffs rows | grep -qx 'DIFF classes.tags (rows) rows' || fail "a deleted row was not named as a row-count difference"
[ "$(diffs rows | grep -vc '^DIFF classes.tags ')" = 0 ] || fail "a difference outside classes.tags was reported"
ok "the missing row is named: DIFF classes.tags (rows) rows"

# A source client that damages the value check's answer (test/fake-src.sh). It still reads only the synthetic scratch source.
fake() { echo "$ROOT/tools/data-load/test/fake-src.sh $1"; }
staging_gone() { [ "$(echo "select count(*) from pg_namespace where nspname = 'staging'" | dst)" = 0 ]; }

echo "--- 5. fail closed: an unreadable value is a named difference and no value reaches any output"
RC=0; TSR_SRC_CLIENT="$(fake year0)" "$LOAD" --check-values --report-dir "$WORK/y0" </dev/null >"$WORK/y0.out" 2>&1 || RC=$?
[ "$RC" = 1 ] || fail "unreadable values: exit $RC, not 1"
grep -q '^DIFF .*unreadable' "$WORK/y0.out" || fail "no unreadable difference is named"
! grep -rq '0000-01-15' "$WORK/y0.out" "$WORK/y0" || fail "a value text reached the output or the report"
grep -qi 'value' <(grep '^RESULT' "$WORK/y0.out") || fail "the RESULT line does not say values differ"
staging_gone || fail "staging was left behind after unreadable values"
ok "unreadable values: named per table and column, exit 1, the value text is in neither output nor report, staging dropped"
RC=0; TSR_SRC_CLIENT="$(fake empty)" "$LOAD" --check-values --report-dir "$WORK/em" </dev/null >"$WORK/em.out" 2>&1 || RC=$?
[ "$RC" = 1 ] || fail "a missing source answer exited $RC, not 1"
grep -q 'could not be run' "$WORK/em.out" && ! grep -q 'values match' "$WORK/em.out" || fail "a missing source answer did not fail closed"
staging_gone || fail "staging was left behind after a failed check"
ok "a missing source answer fails closed (exit 1, not 'no differences') and staging is dropped"

echo "--- 6. --check-values refuses every other flag"
for flags in "--keep-staging" "--truncate" "--retry 30-membership"; do
  RC=0; "$LOAD" --check-values $flags --report-dir "$WORK/rf" </dev/null >"$WORK/rf.out" 2>&1 || RC=$?
  [ "$RC" = 1 ] || fail "--check-values $flags exited $RC, not 1"
  staging_gone || fail "--check-values $flags left staging behind"
  grep -q 'values match' "$WORK/rf.out" && fail "--check-values $flags ran"
done
ok "--keep-staging, --truncate and --retry are refused with --check-values; no staging"

echo "--- 7. a difference during a FULL load: RESULT says so, exit status 1"
RC=0; TSR_SRC_CLIENT="$(fake shift)" "$LOAD" --truncate --yes-truncate "$DB" --report-dir "$WORK/fl" </dev/null >"$WORK/fl.out" 2>&1 || RC=$?
[ "$RC" = 1 ] || fail "a full load with value differences exited $RC, not 1"
grep '^RESULT' "$WORK/fl.out" | grep -q 'LOAD INCOMPLETE.*value differences' || fail "the RESULT line of the full load does not name the value differences"
grep -q '^DIFF ' "$WORK/fl.out" || fail "the full load report has no DIFF line"
ok "full load: RESULT names the value differences and the exit status is 1"

echo "--- 8. a non-UTC source zone: clean data reports 0 differences, and the wrong zone is seen"
"$LOAD" --truncate --yes-truncate "$DB" --source-tz Asia/Kolkata --report-dir "$WORK/kl" </dev/null >"$WORK/kl.out" 2>&1 || fail "the Asia/Kolkata load did not end clean (exit $?)"
RC=0; "$LOAD" --check-values --source-tz Asia/Kolkata --report-dir "$WORK/k1" </dev/null >"$WORK/k1.out" 2>&1 || RC=$?
[ "$RC" = 0 ] && [ -z "$(diffs k1)" ] || fail "Asia/Kolkata load, Asia/Kolkata check: not clean"
check k2
[ "$RC" = 1 ] && [ -n "$(diffs k2)" ] || fail "a check in the wrong zone (UTC against an Asia/Kolkata load) saw nothing"
ok "Asia/Kolkata against Asia/Kolkata: 0 differences; against UTC: differences"
"$LOAD" --truncate --yes-truncate "$DB" --report-dir "$WORK/back" </dev/null >/dev/null 2>&1 || fail "the UTC reload failed"
echo "VALUE TESTS OK"
