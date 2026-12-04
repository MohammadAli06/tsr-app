#!/usr/bin/env bash
# Proves tools/data-load/quiz-state.sh on invented files. It EMPTIES assessment.quiz_state on its target, so it needs a throwaway,
# synthetic target: TSR_DST_CLIENT (no default), checked by require-synthetic.sh before anything is changed.
# Usage: TSR_DST_CLIENT="psql ..." tools/data-load/test/prove-quiz-state.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cd "$ROOT"
tools/data-load/test/require-synthetic.sh
IFS=' ' read -r -a DST <<< "$TSR_DST_CLIENT"
dst() { PGCONNECT_TIMEOUT=20 "${DST[@]}" -X -q -At -v ON_ERROR_STOP=1 -f -; }
fail() { echo "FAIL: $*" >&2; exit 1; }
expect() { [ "$2" = "$3" ] || fail "$1: expected '$3', got '$2'"; }

WORK="$(mktemp -d "$ROOT/build/quiz-state-proof.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT
OUT="$WORK/out.txt"
SECRET="Zainab-Invented-9000017"   # a marker that must never reach any output

fixture() { # dir: a full, invented state folder
  mkdir -p "$1/score"
  printf '%s' '{"quiz_name":"Proof Quiz","episodes":3}' > "$1/quiz_settings.json"
  printf '%s' '["ignored@example.invalid"]' > "$1/quiz_superusers.json"
  printf '%s' '2' > "$1/score/quiz_day.json"
  printf '%s' '{"1":[{"token":900001,"score":7},{"token":900002,"score":5}],"2":[]}' > "$1/score/quiz_participants.json"
  printf '%s' "[{\"token\":900001,\"name\":\"$SECRET\",\"note\":\"quote ' backslash \\\\ dollar \$\$ end\"}]" > "$1/score/quiz_scoreboard.json"
  printf '%s' '{"download":"2026-01-02 03:04:05"}' > "$1/score/quiz_timestamps.json"
  printf '%s' '[]' > "$1/score/quiz_winners.json"
  printf '%s' '[{"kind":"delete_all"}]' > "$1/score/quiz_winners_replaced.json"
  touch -t 202601020304.05 "$1/quiz_settings.json"
}
reset() { echo "delete from assessment.quiz_state" | dst; }
run() { set +e; tools/data-load/quiz-state.sh "$@" > "$OUT" 2>&1; STATUS=$?; set -e; }
rows() { echo "select count(*) from assessment.quiz_state" | dst; }
no_secret() { ! grep -q "$SECRET" "$OUT" || fail "$1: a file's content reached the output"; }

# 1. A full folder: seven documents, each equal to its file, the settings' time is the file's time, the super users file is left out.
reset; fixture "$WORK/full"
run "$WORK/full" --report-dir "$WORK/reports"
expect "full: exit" "$STATUS" "0"
expect "full: rows" "$(rows)" "7"
expect "full: names" "$(echo "select string_agg(name::text, ',' order by name::text) from assessment.quiz_state" | dst)" \
  "participants,quiz_day,scoreboard,settings,timestamps,winners,winners_replaced"
expect "full: scoreboard kept exactly" "$(echo "select document->0->>'note' from assessment.quiz_state where name = 'scoreboard'" | dst)" "quote ' backslash \\ dollar \$\$ end"
expect "full: quiz_day is a number" "$(echo "select jsonb_typeof(document) || ':' || document::text from assessment.quiz_state where name = 'quiz_day'" | dst)" "number:2"
expect "full: settings time is the file's" "$(echo "select extract(epoch from updated_at)::bigint from assessment.quiz_state where name = 'settings'" | dst)" \
  "$(stat -c %Y "$WORK/full/quiz_settings.json" 2>/dev/null || stat -f %m "$WORK/full/quiz_settings.json")"
grep -q "^RESULT: 7 document(s) imported" "$OUT" || fail "full: no RESULT line"
grep -q "quiz_superusers.json" "$OUT" || fail "full: the report does not say the super users file was left out"
[ -n "$(ls "$WORK/reports"/quiz-state-*.txt 2>/dev/null)" ] || fail "full: no report file"
no_secret "full"

# 2. A second run refuses: the table holds rows. Nothing changes.
run "$WORK/full"
expect "second run: exit" "$STATUS" "1"
expect "second run: rows" "$(rows)" "7"

# 3. Absent files give no row (PHP: the file is absent).
reset; fixture "$WORK/partial"; rm "$WORK/partial/score/quiz_winners_replaced.json" "$WORK/partial/score/quiz_scoreboard.json"
run "$WORK/partial"
expect "partial: exit" "$STATUS" "0"
expect "partial: rows" "$(rows)" "5"

# 4. A file that is not JSON: refused, nothing imported, its text is not shown.
reset; fixture "$WORK/broken"; printf '%s' "{\"name\": \"$SECRET\" oops" > "$WORK/broken/score/quiz_winners.json"
run "$WORK/broken"
expect "broken: exit" "$STATUS" "1"
expect "broken: rows" "$(rows)" "0"
grep -q "quiz_winners.json" "$OUT" || fail "broken: the file is not named"
no_secret "broken"

# 5. The wrong kind of document (the day as text): refused, nothing imported.
reset; fixture "$WORK/kind"; printf '%s' '"2"' > "$WORK/kind/score/quiz_day.json"
run "$WORK/kind"
expect "kind: exit" "$STATUS" "1"
expect "kind: rows" "$(rows)" "0"

# 6. A JSON file nobody knows: refused, so that no state is left behind unseen.
reset; fixture "$WORK/extra"; printf '%s' '{}' > "$WORK/extra/score/quiz_new_thing.json"
run "$WORK/extra"
expect "extra: exit" "$STATUS" "1"
expect "extra: rows" "$(rows)" "0"
grep -q "quiz_new_thing.json" "$OUT" || fail "extra: the unknown file is not named"

# 7. No folder, and no settings file in it: refused.
run "$WORK/does-not-exist"
expect "missing folder: exit" "$STATUS" "1"

reset
echo "QUIZ STATE TESTS OK"
