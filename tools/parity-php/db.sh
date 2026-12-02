#!/usr/bin/env bash
# Sourced by the contract scripts' parity side: parity_db runs SQL from stdin on the synthetic PHP database.
# That database is tsr_synth on tsr-account's own MariaDB server (container tsr_mysql). It is reached as tsr_parity, a user
# granted tsr_synth and nothing else, and the database name is fixed here: this function cannot read or write another database.
# Extra arguments go to the mariadb client (for example -N -B).
parity_db() {
  MYSQL_PWD="$(sed -n 's/^PARITY_DB_PASSWORD=//p' "$(dirname "${BASH_SOURCE[0]}")/parity.env")" \
    docker exec -i -e MYSQL_PWD tsr_mysql mariadb -utsr_parity tsr_synth "$@"
}
