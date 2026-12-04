#!/usr/bin/env bash
# Imports the quiz competition's state from PHP's JSON files into assessment.quiz_state (one row per file, the document unchanged).
# PHP keeps this state in files, not in MariaDB, so load.sh cannot move it. The files hold member data: nothing of their content
# is printed, only names, sizes and counts.
#
# Usage: TSR_DST_CLIENT="psql -h HOST -U USER -d DB" PGPASSWORD=... tools/data-load/quiz-state.sh <state folder> [--report-dir DIR]
#   <state folder>  PHP's state root (the `state` volume): quiz_settings.json in it, the cycle's files in its `score` folder.
#
# - The target table must be empty: a second run refuses. Everything is imported in one transaction, or nothing is.
# - A file that is absent gives no row (PHP reads an absent file as "nothing yet").
# - updated_at is the file's last-modified time (the settings' age decides when the API reads the settings sheet again).
# - quiz_superusers.json is not imported: no PHP code reads it, and here a super user is the permission quiz:admin.
# - Any other *.json file in the two folders stops the import, so that no state is left behind unseen.
set -euo pipefail

die() { echo "quiz-state: $*" >&2; exit 1; }

STATE_DIR=""
REPORT_DIR="build/data-load"
while [ $# -gt 0 ]; do
  case "$1" in
    --report-dir) [ $# -ge 2 ] || die "--report-dir needs a value"; REPORT_DIR="$2"; shift ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/!p;}' "${BASH_SOURCE[0]}"; exit 0 ;;
    -*) die "unknown argument: $1 (see --help)" ;;
    *) [ -z "$STATE_DIR" ] || die "one state folder only"; STATE_DIR="$1" ;;
  esac
  shift
done
[ -n "$STATE_DIR" ] || die "name PHP's state folder (see --help)"
[ -d "$STATE_DIR" ] || die "not a folder: $STATE_DIR"
[ -n "${TSR_DST_CLIENT:-}" ] || die "set TSR_DST_CLIENT (the psql client command)"
IFS=' ' read -r -a DST <<< "$TSR_DST_CLIENT"
DST_OPTS=(-X -q -v ON_ERROR_STOP=1 -v VERBOSITY=terse)
PRELUDE="set client_min_messages = warning; set client_encoding = 'UTF8'; set statement_timeout = '5min'; set lock_timeout = '30s';"
dst_value() { { echo "$PRELUDE"; cat; } | PGCONNECT_TIMEOUT=20 "${DST[@]}" "${DST_OPTS[@]}" -At -f -; }

# <document name> <file, relative to the state folder> <kind>. PHP writes an empty object as [], so an empty list passes for an object.
DOCUMENTS="settings quiz_settings.json object
participants score/quiz_participants.json object
quiz_day score/quiz_day.json number
timestamps score/quiz_timestamps.json object
scoreboard score/quiz_scoreboard.json array
winners score/quiz_winners.json object
winners_replaced score/quiz_winners_replaced.json array"
NOT_IMPORTED="quiz_superusers.json"

[ -f "$STATE_DIR/quiz_settings.json" ] || die "no quiz_settings.json in $STATE_DIR: is this PHP's state folder?"

# Every JSON file in the two folders must be one this script knows.
unknown=""
for path in "$STATE_DIR"/*.json "$STATE_DIR"/score/*.json; do
  [ -f "$path" ] || continue
  rel="${path#"$STATE_DIR"/}"
  [ "$rel" = "$NOT_IMPORTED" ] && continue
  printf '%s\n' "$DOCUMENTS" | awk -v rel="$rel" '$2 == rel { found = 1 } END { exit !found }' || unknown="$unknown $rel"
done
[ -z "$unknown" ] || die "unknown state file(s), not imported:$unknown. Decide what each is before the import."

[ "$(echo "select 1" | dst_value)" = "1" ] || die "cannot run the target client (is psql there, and PGPASSWORD set?)"
existing="$(echo "select count(*) from assessment.quiz_state" | dst_value)" || die "cannot read assessment.quiz_state (is the target migrated?)"
[ "$existing" = "0" ] || die "assessment.quiz_state already holds $existing row(s): the import needs it empty"

mtime() { stat -c %Y "$1" 2>/dev/null || stat -f %m "$1"; }   # GNU, then BSD
b64() { base64 < "$1" | tr -d '\n'; }                          # base64 text cannot break out of an SQL literal

# One transaction: stage each file as text, check it is JSON of the right kind, then insert. A check that fails names the file only.
sql="begin; create temporary table quiz_state_in (name text primary key, file text not null, kind text not null, body text not null, mtime bigint not null) on commit drop;"
present=0
absent=""
while read -r name rel kind; do
  if [ ! -f "$STATE_DIR/$rel" ]; then absent="$absent $rel"; continue; fi
  present=$((present + 1))
  sql="$sql insert into quiz_state_in values ('$name', '$rel', '$kind', convert_from(decode('$(b64 "$STATE_DIR/$rel")', 'base64'), 'UTF8'), $(mtime "$STATE_DIR/$rel"));"
done <<< "$DOCUMENTS"
sql="$sql
do \$check\$
declare bad text;
begin
  select string_agg(file, ', ' order by file) into bad from quiz_state_in where not pg_input_is_valid(body, 'jsonb');
  if bad is not null then raise exception 'not valid JSON: %', bad; end if;
  select string_agg(file || ' (expected ' || kind || ', found ' || jsonb_typeof(body::jsonb) || ')', ', ' order by file) into bad
    from quiz_state_in
   where jsonb_typeof(body::jsonb) <> kind and not (kind = 'object' and body::jsonb = '[]'::jsonb);
  if bad is not null then raise exception 'wrong kind of document: %', bad; end if;
end
\$check\$;
insert into assessment.quiz_state (name, document, updated_at) select name, body::jsonb, to_timestamp(mtime) from quiz_state_in;
select file || '|' || octet_length(body) || '|' || jsonb_typeof(body::jsonb) || '|' ||
       case jsonb_typeof(body::jsonb) when 'array' then jsonb_array_length(body::jsonb)::text
                                      when 'object' then (select count(*) from jsonb_object_keys(body::jsonb))::text else '1' end
  from quiz_state_in order by file;
commit;"

lines="$(printf '%s\n' "$sql" | dst_value)" || die "the import failed and nothing was imported (the cause is above; it names files, never their content)"

loaded="$(echo "select count(*) from assessment.quiz_state" | dst_value)"
[ "$loaded" = "$present" ] || die "imported $loaded row(s) but $present file(s) were present"

mkdir -p "$REPORT_DIR"
REPORT="$REPORT_DIR/quiz-state-$(date -u +%Y%m%dT%H%M%SZ).txt"
{
  echo "== Quiz state import (counts only)"
  printf '%-36s %10s  %-7s %s\n' "file" "bytes" "kind" "entries"
  printf '%s\n' "$lines" | while IFS='|' read -r file bytes kind entries; do printf '%-36s %10s  %-7s %s\n' "$file" "$bytes" "$kind" "$entries"; done
  [ -z "$absent" ] || echo "absent, so no row:$absent"
  [ ! -f "$STATE_DIR/$NOT_IMPORTED" ] || echo "left out by design: $NOT_IMPORTED (no PHP code reads it)"
  echo "RESULT: $loaded document(s) imported into assessment.quiz_state"
} | tee "$REPORT"
