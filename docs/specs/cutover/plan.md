# The cut-over: plan and the checks before it (draft, 4 Dec 2026)

A draft for the owner to decide on. Nothing here is started. It is built from `docs/status.md` and
`docs/specs/capability-map/README.md`; the older plan in `docs/specs/repo-structure/migration-from-tsr-account.md`
predates the rebuild and is not followed here.

## What "the cut-over" is

One switch: members' data moves from MariaDB to PostgreSQL, and the store apps call the API of this repository
instead of the PHP API. The public website and the wide-screen web app are separate, later switches
(capability map, "What each switch-off needs").

## The dependency that shapes the plan

The data has one home at a time. Once it moves, everything that still reads MariaDB is out of date:

- **The PHP web app** (110 pages). Checked against tsr-account 1.8.0 on 4 Dec 2026, only five small things
  are web only: the cross-member parent-links list (the app manages links per child); the `summary-report:read`
  grant (the app's TSR report asks for `reports:read`); the quiz participation statistics by city; two how-to
  video links; and the legacy "extra students" clean-up, which 2 of 386 classes on the dev copy still need and
  which can be run on the web before the cut-over. The subject summary is covered by the app's class summary
  (compared field by field). The dashboard is left out on purpose. Nothing past sign-in has been
  checked in a browser.
- **The WhatsApp notifier** (Node) and the cron jobs. The runner that sends WhatsApp messages is not built here.
  The notifier's missing-conduction reminder fetches a PHP page (`api_conduction_report.php`) over HTTP, so
  pointing the notifier at PostgreSQL alone does not keep that reminder working.
- **Files on the account host that released app builds call**: `quiz_info`, the claim link's page and the app-link
  files.

**Decided (owner, 4 Dec 2026): both PHP front ends are frozen at the cut-over**, the mobile API and the web app,
because the database itself changes. From that moment admins work in the app. The five differences above are
then unavailable until they are built here; none looks like a blocker (decision 1 below).

## Checks before the cut-over, cheapest first

| # | Check | What it proves | State on 4 Dec 2026 |
|---|---|---|---|
| 1 | Close the known gaps: issue 180, the rest of tsr-account's 1.7 and 1.8 migrations, the export parity rerun, a diff of PHP's router for new routes | Parity on synthetic data is complete | Done on 4 Dec 2026 against tsr-account 1.8.0 (`fb99a56e`): issue 180 fixed (PR 186); PHP's router and the route catalog hold the same 230 routes; all seven migrations since the ported reference are here; export parity 41 of 41 the same |
| 2 | Data-load rehearsal on the real data, on the dev stack: every table, counts and checksums per table, timed, rerunnable | The move works, and how long it takes | The tables pass (5 Dec 2026): 64 targets with the place names, 0 rows rejected, 0 value differences over 637 columns, 36 seconds. The quiz competition's state imports too (6 documents), and the dev stack's database was reloaded from the same source. Open: whether to repeat it on a fresh production restore. Detail: `check-2-data-load.md` |
| 3 | Read parity on real data: every GET replayed for a sample of members against PHP and against this API, the JSON compared, only counts of differences reported | This API gives PHP's answers on real, irregular data | GET routes done (5 Dec 2026): 132 routes, 248 paths, 13 members: no status code differs and every route is equal, under rules the report lists (ties PHP leaves open, files, one permission added here). One real gap was found and fixed (a surah's name key). Open: POST routes that only read, query parameters, more and irregular members, callers chosen for the path. Detail: `check-3-read-parity.md` |
| 4 | Patrol on iOS, and every journey against the loaded copy | The write paths and the real app on both platforms | Android only, synthetic data only (reviewer 20 of 20, personas 39 of 39, 3 Dec 2026) |
| 5 | Each outside service once for real: FCM to a test phone, Firebase account deletion on a test account, Google Sheets, a WhatsApp send | The fakes behave like the real services | None proven |
| 6 | Load test at the real data size | No slow query appears at real volumes | `docs/specs/load-test` exists; not run at real size |
| 7 | Operations: a PostgreSQL backup and one restore drill, telemetry and alerts (issue 138), the production migrate step | A failure is seen and can be recovered from | Not done |
| 8 | A canary with no member data: only the Library and `quiz/info` paths go to this API in production | The production path, TLS and the proxy work under real traffic | Possible now |
| 9 | Dress rehearsal: the whole cut-over on a copy, timed, with the rollback carried out | The day's script works from start to end | Not done |

Checks 2 and 3 run on the dev stack only, which may hold real data. No row, name or number from them goes into
this repository, a log or a report: only counts and table names.

## The day

1. PHP is frozen: the API and the web app stop taking writes. A final MariaDB snapshot is kept.
2. The final load into PostgreSQL. Counts and checksums must meet the rules the rehearsal set.
3. A smoke test with the reviewer account, then the route is switched.
4. Rollback: before this API accepts its first write, switch back. After that, fix forward; PHP stays read-only for
   an agreed number of days.

## Go or no-go

- Check 3 shows no unexplained difference.
- The rehearsal's load and its rollback both finished inside the agreed window.
- A restore from backup has been done once.
- Every outside service has one real success.

## Decisions for the owner

1. Settled: the PHP web app is frozen at the cut-over, with the PHP API. Still open: must any of the five
   web-only differences be closed before the cut-over, and is the frozen web app switched off or left readable on
   the old data?
2. How released store builds reach this API: the same host with a proxy per path (rollback is one setting), or a
   new build with a new address?
3. WhatsApp: build the runner here, or point the Node notifier at PostgreSQL for a while?
4. How long may PHP be read-only on the day?

## Not checked

- How released builds are configured to find the API, and what production's proxy can do. Decision 2 depends on both.
- The effort of each check. No estimate is made.
- "Purge expired deletion contact details" (capability map, Background work): whether it needs a job here.
