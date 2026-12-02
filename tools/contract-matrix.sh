#!/usr/bin/env bash
# Run the matrix lane's Hurl contract files (the Student Matrix and its download) against one side.
# Usage: tools/contract-matrix.sh test|parity [--prepare] [extra hurl args]
#   test    the new API on the synthetic TEST stack (TSR_STACK=n: tools/test-stack.sh up); never the dev stack (real data)
#   parity  the PHP API on the shared parity stack (http://127.0.0.1:18091); takes the parity lock; loads only this lane's rows
#   --prepare  load the fixtures, mint the tokens, write the dates and stop
# Loads db/synthetic/matrix-fixtures.sql (new API) or tools/parity-php/matrix-fixtures.sql (PHP): tokens 929001 to 929099, classes 99101 to 99129, rows 9790000 to 9799999.
# A lane of its own: the fixtures' dates are relative to today (in IST), so after loading them the script asks THAT side's database for today and the three period starts and writes
# mx_today, mx_from3, mx_from6, mx_from12 into the vars file: an oracle outside the code under test. A run across 18:30 UTC can see two days: run it again.
# The fixtures are RESET on every run. Tokens go to <vars folder>/matrix.vars (auth_<alias>=Bearer ...).
# The *-new-api.hurl file (admin PDFs, which PHP's Dompdf may not render on the parity database) runs on the new API only.
# Only the tsr-app-test-<n> and tsr-parity compose projects are touched. Needs docker, curl, jq, hurl. Prints no secret.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SIDE="${1:?usage: contract-matrix.sh test|parity [--prepare] [hurl args]}"
shift || true
cd "$ROOT"
# shellcheck disable=SC1091
. tools/stack-env.sh
# shellcheck disable=SC1091
. tools/parity-lock.sh
# shellcheck disable=SC1091
. tools/parity-php/db.sh

PREPARE_ONLY=0
if [ "${1:-}" = "--prepare" ]; then
  PREPARE_ONLY=1
  shift
fi

FILES=(domains/classes/spec/tests/report-student-matrix*.hurl)

MEMBERS=(
  "mx_super=mx.929001@example.invalid"
  "mx_gadmin=mx.929002@example.invalid"
  "mx_ladmin=mx.929003@example.invalid"
  "mx_coord=mx.929004@example.invalid"
  "mx_empty=mx.929005@example.invalid"
  "mx_plain=mx.929006@example.invalid"
  "mx_teacher=mx.929023@example.invalid"
)

php_sql() { parity_db; }
test_sql() { docker compose -p "$TSR_TEST_PROJECT" -f docker-compose.dev.yml exec -T db psql -v ON_ERROR_STOP=1 -q -t -A -U tsr -d tsr > /dev/null; }
# The day and the three period starts (today in IST, then that side's own month arithmetic), one line: today|from3|from6|from12.
test_dates() {
  docker compose -p "$TSR_TEST_PROJECT" -f docker-compose.dev.yml exec -T db psql -v ON_ERROR_STOP=1 -q -t -A -U tsr -d tsr -c \
    "select t || '|' || (t - interval '3 months')::date || '|' || (t - interval '6 months')::date || '|' || (t - interval '12 months')::date from (select (now() at time zone 'Asia/Kolkata')::date as t) d"
}
php_dates() {
  parity_db -N -B -e "SET @t = DATE(UTC_TIMESTAMP() + INTERVAL 330 MINUTE); SELECT CONCAT_WS('|', @t, DATE_SUB(@t, INTERVAL 3 MONTH), DATE_SUB(@t, INTERVAL 6 MONTH), DATE_SUB(@t, INTERVAL 12 MONTH))"
}

case "$SIDE" in
  test)
    export TSR_EMULATOR_PORT="$TSR_TEST_EMULATOR_PORT"
    "$ROOT/tools/require-synthetic-stack.sh" "$TSR_TEST_PROJECT"
    test_sql < db/synthetic/matrix-fixtures.sql
    MINT="tools/dev-auth/mint-token.sh"
    BASE="$TSR_TEST_BASE_URL"
    VARS="$TSR_TEST_VARS_DIR/matrix.vars"
    DATES="$(test_dates | tr -d '[:space:]')" ;;
  parity)
    parity_lock
    php_sql < tools/parity-php/matrix-fixtures.sql
    KEPT=()
    for f in "${FILES[@]}"; do case "$f" in *-new-api.hurl) ;; *) KEPT+=("$f") ;; esac; done
    FILES=("${KEPT[@]}")
    MINT="tools/parity-php/mint-token.sh"
    BASE="http://127.0.0.1:18091"
    VARS="build/parity-php/matrix.vars"
    DATES="$(php_dates | tr -d '[:space:]')" ;;
  *) echo "side must be test or parity" >&2; exit 1 ;;
esac

mkdir -p "$(dirname "$VARS")"
umask 077
: > "$VARS"
TMP="$(mktemp)"
trap 'rm -f "$TMP"; parity_unlock' EXIT
for entry in "${MEMBERS[@]}"; do
  alias="${entry%%=*}"
  email="${entry#*=}"
  "$MINT" "$email" "$TMP" > /dev/null
  printf 'auth_%s=%s\n' "$alias" "$(sed -n 's/^auth_value=//p' "$TMP")" >> "$VARS"
done
IFS='|' read -r MX_TODAY MX_FROM3 MX_FROM6 MX_FROM12 <<< "$DATES"
case "$MX_TODAY$MX_FROM3$MX_FROM6$MX_FROM12" in
  [0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]) ;;
  *) echo "the database gave no usable dates: $DATES" >&2; exit 1 ;;
esac
printf 'mx_today=%s\nmx_from3=%s\nmx_from6=%s\nmx_from12=%s\n' "$MX_TODAY" "$MX_FROM3" "$MX_FROM6" "$MX_FROM12" >> "$VARS"
echo "matrix fixtures loaded on $SIDE; tokens in $VARS"

if [ "$PREPARE_ONLY" = 1 ]; then
  exit 0
fi

# After a full run (not --prepare) the lane's classes, memberships, sessions and quizzes are deleted again: they belong to no other lane, and an administrator's report in another lane would otherwise list
# them (a class with no teacher, MX-L-1, makes the MCQ and pending reports answer 500 today). The members and their accounts stay.
STATUS=0
hurl --test --variable "base_url=$BASE" --variables-file "$VARS" "$@" "${FILES[@]}" || STATUS=$?
if [ "$SIDE" = "test" ]; then
  grep -h '^DELETE FROM \(assessment\|classes\|access.class_access\)' db/synthetic/matrix-fixtures.sql | test_sql
else
  grep -h '^DELETE FROM \(spot_quiz\|class_\|classes\)' tools/parity-php/matrix-fixtures.sql | php_sql
fi
exit "$STATUS"
