# parity-php

The tsr-account PHP mobile API on SYNTHETIC data only, so one set of HTTP contract tests (Hurl) can run
against PHP and against the new API. Compose project `tsr-parity`, its own network, volumes and image.

**It never holds real data, and it shares one thing with tsr-account's own stack: the MariaDB server.** The synthetic
database is `tsr_synth` on tsr-account's server (container `tsr_mysql`, which also holds real member data in its other
databases). It is built only from tsr-account's `tools/synthetic-data` (emails end `.invalid`) and is reached as the user
`tsr_parity`, which is granted `tsr_synth` and nothing else: the API here and the contract scripts cannot read or write
another database. Nothing else of tsr-account's stack is used, changed or restarted, and its `.env` is never read.
`parity.env` holds local-only placeholders; put no real secret, key or URL in it.

The PHP source is the tsr-account checkout itself (`TSR_ACCOUNT_DIR`, default `~/Projects/tsr-account`), mounted read-only:
no copy, and a run tests what is checked out there, so check its branch and commit first. The folders PHP writes to
(`logs`, `cache`, `state`, `web/score/log.txt`) stay inside the container.

Services: `mysql-relay` (a TCP relay to `tsr_mysql`; the only service on tsr-account's network, so the API cannot reach
tsr-account's notifier, Redis or Elasticsearch), `firebase-emulator` (Auth emulator, so tokens need no Google call),
`api` (PHP, plain HTTP on 127.0.0.1:18091), `synth-build` (one-shot loader). Emulator on 127.0.0.1:19199.
`db` is the former private database, started by nothing here; only `s2-source.sh`, `tools/load/run.sh`,
`tools/access-catalog/export.sh` and `tools/patrol-lane.sh` still use it.

Run from the repo root, with `P` as in `docs/specs/initial-build/php-parity-feedback.md`
(`docker compose -p tsr-parity -f tools/parity-php/compose.parity.yml --env-file tools/parity-php/parity.env`):

- Once per machine, as root on `tsr_mysql` (the password comes from `parity.env`):
  `CREATE USER 'tsr_parity'@'%' IDENTIFIED BY '<PARITY_DB_PASSWORD>'; GRANT ALL PRIVILEGES ON \`tsr\\_synth\`.* TO 'tsr_parity'@'%';`
- Start: tsr-account's `tsr_mysql` must be running. `P up -d --wait firebase-emulator`, then once `P --profile load run --rm synth-build`, then `P up -d --wait api`.
- Token: `tools/parity-php/mint-token.sh <synthetic .invalid email>` writes `build/parity-php/token.vars`.
  Emulator accounts live in memory: run it again after the emulator restarts.
- Membership fixtures (the members, guardian links and registrations the membership contract files use; the same rows are in `db/synthetic/membership-fixtures.sql`): `tools/parity-php/membership-fixtures.sh`. It resets the rows it owns, so run it before each contract run; `tools/membership-contract.sh parity` does it, loads the geo rows and mints one token per fixture member.
- Stop (keeps the data): `P stop`.
- Reset: `P --profile load run --rm synth-build` drops and rebuilds `tsr_synth` (the loader refuses a database without its own marker).
- A newer PHP: `git pull` in the tsr-account checkout; apply its new `migrations/*.sql` to `tsr_synth` (or rebuild it); `P build api` only when its Dockerfile changed.

Synthetic tokens here start at 1, not 900000 (the generator's choice); `token = 0` rows are guests.

Data-load source (task S2): `tools/parity-php/s2-source.sh` builds the scratch database `tsr_synth_s2` (a copy of `tsr_synth`, the two additive
2026_11_08 migrations and invented fixture rows); `tools/data-load/README.md` says how it is used.
