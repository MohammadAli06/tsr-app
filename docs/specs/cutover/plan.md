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
built here before the cut-over (decision 1 below).

## Checks before the cut-over, cheapest first

| # | Check | What it proves | State on 4 Dec 2026 |
|---|---|---|---|
| 1 | Close the known gaps: issue 180, the rest of tsr-account's 1.7 and 1.8 migrations, the export parity rerun, a diff of PHP's router for new routes | Parity on synthetic data is complete | Done on 4 Dec 2026 against tsr-account 1.8.0 (`fb99a56e`): issue 180 fixed (PR 186); PHP's router and the route catalog hold the same 230 routes; all seven migrations since the ported reference are here; export parity 41 of 41 the same |
| 2 | Data-load rehearsal on the real data, on the dev stack: every table, counts and checksums per table, timed, rerunnable | The move works, and how long it takes | The tables pass (5 Dec 2026): 64 targets with the place names, 0 rows rejected, 0 value differences over 637 columns, 36 seconds. The quiz competition's state imports too (6 documents), and the dev stack's database was reloaded from the same source. Open: whether to repeat it on a fresh production restore. Detail: `check-2-data-load.md` |
| 3 | Read parity on real data: every GET replayed for a sample of members against PHP and against this API, the JSON compared, only counts of differences reported | This API gives PHP's answers on real, irregular data | GET routes done with their query parameters (5 Dec 2026): 132 routes, 690 paths, 13 members: no status code differs and every route is equal, under rules the report lists (ties PHP leaves open, files, one permission added here). The three POST routes that only read are equal too (43 requests). Six real gaps were found and fixed (a surah's name key, a spaces-only topic, a score's rounding, a topic's trailing space, a number as text, a class's country with a trailing space in the access rules). Found on the way: PHP's own PDF maker fails on the large reports. Open: search with a query, more and irregular members, callers chosen for the path. Detail: `check-3-read-parity.md` |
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
4. Rollback: before this API accepts its first write, switch back. After that, fix forward; PHP is not
   brought back (decision 6).

## Go or no-go

- Check 3 shows no unexplained difference.
- The rehearsal's load and its rollback both finished inside the agreed window.
- A restore from backup has been done once.
- Every outside service has one real success.

## Decisions (owner, 5 Dec 2026)

1. **The five web-only differences are built here before the cut-over** (answer: "Yes"). Read as all five: the cross-member
   parent-links list, the `summary-report:read` grant, the quiz participation statistics by city, the two how-to video links
   and the legacy "extra students" clean-up. The PHP web app is frozen at the cut-over, with the PHP API. The frozen web app is
   switched off (decision 6).
2. **A forced upgrade at the move, and no adapter.** A new app build calls this API, and every older build is made to
   upgrade (the minimum build in the version catalog). So released builds do not need to reach this API. What it needs: the
   new build live on both stores before the move, and the host old builds call still answering the version check, so that an old
   build learns it must upgrade (decision 7 says which host and what answers it).
   **The new build calls `api.thestrongrope.com`** (owner, 5 Dec 2026), a host of its own for this API, so the hosts old
   builds know are not reused for it.
3. **WhatsApp keeps Baileys**: the Node notifier stays and is not rebuilt here. It must then read this side's data, and its
   missing-conduction reminder, which fetches a PHP page today, needs a source here.
4. **PHP is under a code freeze from the week of 7 Dec 2026**: only critical fixes. So tsr-account stops moving and parity is
   measured against a fixed target (1.8.0 plus the two class-code fixes merged on 5 Dec).
5. **The window on the day is about one hour** (owner, 5 Dec 2026: "a small downtime about 1hr while we switch databases").
   This is the "agreed window" of the go or no-go list: from the freeze of PHP's writes to the new API taking writes. If the
   load and its checks are not done inside it, PHP's writes are turned back on and the move is tried another day.
6. **PHP is not live after the switch** (owner, 5 Dec 2026: it points to the MariaDB database). So there is no read-only PHP
   period, and the frozen web app is switched off (this closes the open part of decision 1). The fallback is the final
   MariaDB snapshot and the stopped PHP stack; rollback is only possible before this API takes its first write (the day,
   step 4).
7. **`account.thestrongrope.com` is repointed to `app.thestrongrope.com`** (owner, 5 Dec 2026), the web build of the app.
   What follows, not yet built or checked:
   - Released mobile builds call `mobile-api.thestrongrope.com` (`hosts/app/lib/core/constants/app_constants.dart`), not the
     account host. **`mobile-api.thestrongrope.com` is switched to `api.thestrongrope.com`** (owner, 5 Dec 2026), so this
     API answers old builds and its `GET /app-version` tells them to upgrade (decision 2). Not checked: that an old build's
     requests reach this API's routes unchanged through that host (path prefix, certificate), and that the minimum build
     is raised in this API's version catalog at the move.
   - Links already shared on the account host must open in the web app: `/join/<code>`, the parent invite link, the claim
     link `/claim/<code>` and the guide link `/guide.php?guide=<slug>` (`TSR_PUBLIC_WEB_BASE`).
   - The desktop app page `/desktop_app.php` (tsr-account 1199; public, linked only from the admin menu) has no page here.

## Not checked

- How released builds are configured to find the API, and what production's proxy can do. Decision 2 depends on both.
- The effort of each check. No estimate is made.
- "Purge expired deletion contact details" (capability map, Background work): whether it needs a job here.
