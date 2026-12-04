#!/usr/bin/env bash
# A stand-in for the SOURCE client in tests of the value check: forwards everything to the synthetic scratch source
# (the same client prove-values.sh uses) and, for the value check's own query only (select JSON_OBJECT(...)), damages the answer.
#   fake-src.sh MODE [client options...]     MODE: empty (no answer), year0 (every date is 0000-01-15 ..., which PostgreSQL cannot read), shift (every date is 2000-01-01 ...)
# Needs MYSQL_PWD in the environment. Synthetic data only.
set -euo pipefail
mode="$1"; shift
query="$(cat)"
real() { printf '%s\n' "$query" | docker exec -i -e MYSQL_PWD tsr-parity-db-1 mariadb -uroot tsr_synth_s2 "$@"; }
case "$query" in
  "select JSON_OBJECT("*) ;;
  *) real "$@"; exit 0 ;;
esac
case "$mode" in
  empty) exit 0 ;;
  year0) real "$@" | sed -E 's/"[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9:.]+"/"0000-01-15 00:00:00"/g' ;;
  shift) real "$@" | sed -E 's/"[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9:.]+"/"2000-01-01 00:00:00"/g' ;;
  *) echo "fake-src.sh: unknown mode $mode" >&2; exit 2 ;;
esac
