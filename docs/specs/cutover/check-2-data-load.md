# Check 2: the data-load rehearsal (plan, draft 4 Dec 2026)

A draft for the owner. Nothing here is started. It is check 2 of `plan.md`: the move works on the real data, every
table, checked beyond counts, timed, and it can be run again.

## Where it stands

- `tools/data-load/load.sh` moves 60 source-to-target pairs. It was run once on real data, on 28 Nov 2026, into the
  dev PostgreSQL: 55 tables, 0 rows rejected, orphans exist in the PHP data.
- Since then six tables joined the load (`token_aliases`, `students`, `class_events`, `class_events_registration`,
  `quiz_registrations`, `quiz_responses`). They are proven on synthetic data only.
- `classes.student_claims` is the one table this repository has that the load does not fill (compared on 4 Dec 2026:
  every other table is a load target, or is filled another way: `content.*`, `platform.geo_*`, `assessment.quiz_state`,
  `access.roles`, `platform.outbox`).
- The load checks row counts per table. It does not compare values, and it does not time itself.

## How it is run (owner, 5 Dec 2026: on the real database)

The work is built and proven against the real data from the first run: the source is the PHP database, read only,
and the target is a new, empty database on the dev stack's PostgreSQL server, migrated from `develop`. The dev
stack's own database is not touched, and a run is repeated by making a fresh database, never with `--truncate`.
Synthetic data is the same tool with other connection settings: `test/prove-synthetic.sh` is kept passing so that
anyone without the real data can run it, but it is not what this check rests on.

No row value leaves the two databases: reports hold counts and table names, and they go to the private data project.

1. **List the source's tables, names only**, and compare them with `tables.txt` and the written leave-behind list.
   A table in neither is explained before anything else (`surveys` and `teacher_training*` are not in the synthetic copy).
2. **A first run as the tool is today**, timed by hand: the baseline, and the first real proof of the six newer tables.
3. **`student_claims` in the load.** A line in `tables.txt` and the insert in `sql/60-classes.sql`, with the zone rule
   for its four time columns written down after reading how PHP writes each one.
4. **A value check per table.** For each pair, on the source and on the target: the row count, the count of non-null
   values per column, the sum of each whole-number column, and the earliest and latest value of each time column
   (the target's shifted back by the source zone). The report lists the tables that differ and how many columns: no values.
   This is the largest piece.
5. **Timing.** The report gains the seconds for the export, for each domain and in total.
6. **Run it twice more**, each into a fresh database. The second report must equal the first.
7. This repository gets one line in `plan.md`: passed or not, the number of tables and the duration.
8. The rehearsal databases are dropped at the end, and so is `staging` if a run is abandoned.

## Step 1, done on 5 Dec 2026 (read only, names and counts)

The local PHP database: 75 tables, 2 views, 2 triggers, no routines, no events; its server zone is UTC; last written
on 3 Dec 2026. Every source table of `tables.txt` is in it. The 17 tables the load leaves out:

| Table | Rows | What happens to it |
|---|---|---|
| `student_claims` | 0 | Was the gap; in the load since step 3 |
| `geo_cities`, `geo_countries`, `geo_postal_codes` | 171,176; 252; 902,546 | Copied by the load since 5 Dec 2026 (see "The place names" below) |
| `class_access_legacy` | 2,294 | Left behind: the old `class_access` table, renamed when the access rules replaced it (tsr-account migration `2026_09_28_class_access_cutover`); only that migration names it |
| `schema_migrations` | 59 | PHP's own migration record; not needed here |
| `calendar_table` | 11,323 | On the leave-behind list |
| `notifier_settings` | 1 | On the leave-behind list; it belongs to the WhatsApp decision of `plan.md` |
| `age_ranges`, `book_chapters`, `class_events_phases`, `quiz`, `quiz_questions`, `subjects`, `traditions`, `traditions_verses`, `syllabus_legacy_2022` | 4; 45; 3; 6; 78; 45; 4; 8; 0 | On the leave-behind list (no code reads them) |

The two triggers (`classes_before_create`, `spot_quizzes_before_insert`) are not ported by design; what they did must
be shown to happen in this API's code.

State PHP keeps outside the database (read from its code and `docker-compose.yml`):

| Where | What | What happens to it |
|---|---|---|
| The `state` volume | The quiz competition: settings, super users, the score folder and scoreboard (JSON files) | Imported by `tools/data-load/quiz-state.sh` |
| The `logs` and `cache` volumes | Error logs, the Firebase key cache, rate-limit files | Not needed: rebuilt or discarded |
| Uploaded files | None: no PHP code takes an upload | Nothing to move |
| The notifier's volume | The WhatsApp sign-in | With the WhatsApp decision of `plan.md` |
| Elasticsearch and Redis volumes | The search index; Redis holds nothing (its compose comment: "Nothing uses it yet", and no code names it) | The index is rebuilt here from the database; Redis is not needed |

## Step 2, done on 5 Dec 2026: the baseline run

The local PHP database (read only) into a new, migrated database on the dev PostgreSQL server, with the tool as it
is on `develop` and `--source-tz UTC`.

- **Result: every exported row was loaded.** 60 tables, 744,299 source rows: 717,643 loaded, 26,363 left out by
  design (users with role 0 have no row in `access.user_roles`), 293 kept as the migration's seed row, 0 rejected.
- **24 seconds** from start to end, timed by hand.
- The six tables that joined the load after 28 Nov 2026 loaded in full on real data (`token_aliases` holds no rows yet).
- Orphans exist in the PHP data, as on 28 Nov: the largest are attendance rows whose member is gone, and quiz
  responses whose question is gone. They are counted in the report, not repaired.
- The staging copy was dropped by the run. The rehearsal database is kept for steps 3 to 6 and holds real data.

Still only counts: the value check (step 4) is what shows the loaded values are right.

## Steps 3 to 6, done on 5 Dec 2026

Built: `student_claims` in the load (its three time columns are all UTC: the evidence is in `sql/60-classes.sql`),
the value check (`sql/92-values.sql`, also alone as `load.sh --check-values`) and timing in the report.

Two more runs on the real data, each into a fresh database, with the new tool:

- **Every row loaded and the value check found 0 differences**, both times. The two reports are the same table for
  table, and equal the baseline plus `student_claims` (61 targets, 744,299 source rows, 0 rejected).
- **The value check compared 624 columns** in 1,230 checks: 419 columns by a sum, a count of true values or the
  earliest and latest time, and 205 by their non-null count only (text, JSON, decimals). 26 columns were skipped, each
  named with its reason: the four merge tables, one target-only column, and the nine source columns the load leaves out.
- **29 to 30 seconds** in all: 15 for the export, 4 for the eight domains, 10 for the value check.
- The value check run alone against an already loaded database gave the same answer.

What the value check does not see (also in the README): values swapped between rows, wrong text, a wrong time that
is neither the earliest nor the latest, and sums that cancel. Check 3, read parity through the API, covers those.

The place names and the reload of the dev stack's own database: see below. The three rehearsal
databases were dropped on 5 Dec 2026.

## The quiz competition's state, done on 5 Dec 2026

`tools/data-load/quiz-state.sh` imports PHP's JSON files into `assessment.quiz_state`. Run on the real files into a
fresh, migrated database (dropped afterwards): 6 documents imported, each of the kind this API reads; the
replaced-winners file does not exist yet, so it has no row; a second run was refused. `quiz_superusers.json` is left
out: no PHP code reads it. Whether this API then answers as PHP does from these documents is for check 3.

## The place names, done on 5 Dec 2026

This repository has no GeoNames loader: PHP's (`tools/geonames/load.php` in tsr-account) downloads the day's files, so
a new download would not give the rows PHP holds. The three tables are public data with the same columns on both
sides, so the load now copies them (`tables.txt`, `sql/40-platform.sql`). Run on the real source into a fresh,
migrated database (dropped afterwards): 252 countries, 902,546 postal codes and 171,176 cities loaded, 0 rejected,
0 value differences (13 more columns compared). The whole load is now 64 targets, 1,818,273 source rows, 36 seconds.
The three synthetic proofs pass. A loader for the yearly refresh is still to be built; the cut-over does not need it.

## The dev database reloaded, done on 5 Dec 2026 (owner's word)

The dev stack's own database now holds the PHP copy (last written 3 Dec 2026), loaded with the tool as it is on
`develop`. It was built as a new database beside the old one, never with `--truncate`:

1. A new database, migrated with the dev stack's migrate image built from `develop`.
2. `load.sh --source-tz UTC`: 64 targets, 0 rejected, 0 value differences, 35 seconds. Then `quiz-state.sh`: 6 documents.
3. Checked before the swap: the app's database role has its rights on every table; all 55 id sequences are at or past
   their table's highest id; no table holds fewer rows than in the old database except the two expected ones
   (`platform.outbox`, events of the old copy, and the stub `content.articles`, seeded rows nothing reads).
4. The API and the workers were stopped, the old database renamed aside and the new one renamed into its place, then
   `tools/dev-stack.sh up` (no seed, only the `search-feed` worker). `/health` and `/quiz/info` answer 200.

The old database is kept on the same server under another name until the owner says to drop it.

Not checked here: any answer of the API on the new data beyond those two routes. That is check 3.

## It passes when

- The `RESULT` line says every row was loaded, or each rejected row's reason is explained and accepted.
- The value check shows no difference, or each one is explained (the two decided cuts, zero dates set to NULL).
- Orphan counts equal the source's.
- The second run equals the first, and the duration is recorded.

## Scope (owner, 5 Dec 2026)

Everything the cut-over needs is in scope: the aim is that tsr-account can be switched off. So this check covers all
state PHP holds, not only the tables the load moves today:

- **The quiz competition's state** (JSON files in PHP): an import into `assessment.quiz_state`.
- **Place names** (`platform.geo_*`): copied by the load, counted as part of the rehearsal.
- **Any other state outside MariaDB**: the folders PHP writes to (`state`, `cache`, `logs`, uploads) are listed and
  each is marked moved, rebuilt here, or not needed, with the reason.
- **Every source table** is either loaded or on the written leave-behind list with its reason (step 1).
- **The dev stack's own database is reloaded** from the same source once the rehearsal passes, so that check 3 compares
  like with like.

## The source zone (owner, 5 Dec 2026)

The production database server runs in UTC, so the load runs with `--source-tz UTC`. PHP adds 5 hours 30 minutes in
its own calculations for Indian time. So a `datetime` column that PHP fills from its own clock, not from the
database's, may hold Indian wall-clock time: each such column is found by reading the PHP that writes it, and gets its
own rule in the load.

## Decision for the owner

**The source copy.** The local PHP database as it stands, or a fresh restore of a production backup first? A stale
copy still proves the move; a fresh one also shows today's irregular rows.

## Not in this check

Production, the backup and the restore drill (check 7), and the day itself (check 9).

## Spend

Steps 3 to 5: one developer agent (sonnet) and one `qa` review (opus), capped at 500k sub-agent tokens. The agents
work on synthetic connection settings; the runs on real data are made in the main session.
