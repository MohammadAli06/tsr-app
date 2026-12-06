# The cut-over: plan and the checks before it (draft, 4 Dec 2026)

A draft for the owner to decide on. Nothing here is started. It is built from `docs/status.md` and
`docs/specs/capability-map/README.md`; the older plan in `docs/specs/repo-structure/migration-from-tsr-account.md`
predates the rebuild and is not followed here.

## What "the cut-over" is

Two switches, in this order (owner, 6 Dec 2026: "the easiest cutover should be thestrongrope.com"):

1. **The public website first**: `thestrongrope.com` is served by this repository's static site and API instead of
   tsr-web. No member data moves, nothing is written, and pointing the domain back undoes it. It also does the work of
   check 8, the canary: the production path, TLS and the proxy under real traffic. Its gaps: "The first switch" below.
2. **Members' data and the store apps**: the data moves from MariaDB to PostgreSQL, and the store apps call the API of
   this repository instead of the PHP API. The rest of this document, from "The dependency that shapes the plan", is
   about this switch.

The wide-screen web app is part of the second switch (decisions 6 and 7).

## The first switch: the public website

Checked on 6 Dec 2026 by reading tsr-web (`feat/app-links-well-known`, `109927c`; its `origin/main` is 7 commits ahead and
was not read) against `hosts/site`, `content/` and `docker-compose.yml`. Nothing was run and production was not looked at.

**Already here:** every page of the present site (home, articles and their filters, the fixed pages with the privacy
policy, publications, lectures, about, donate, self-reflection), the old WordPress addresses (`hosts/site/nginx.conf`), the
two app-link files, all images, the two dua pages and the publication files; the eight `/api/v1/` routes the app calls and the
search click route, with article and lecture search (answering on production since 29 Nov 2026, `docs/status.md`); the `site` and
`site-build` services of the production stack.

**Gaps, most serious first:**

| # | Gap | Why it matters | What closes it |
|---|---|---|---|
| 1 | **`thestrongrope.com/api/v1/*` must reach the API.** Released app builds read the Library there (`tsr_web_service.dart`: articles, categories, tags, search, lecture search, videos, publications), and the site's server forwards nothing | Without it the app's Library, search and publications stop on the day the domain moves | **Written down, 6 Dec 2026** (`docs/deployment.md`): the site's host name is attached a second time, to `api`, with the path `/api/v1` and Strip Path off. No code is needed: on the synthetic stack the API answers those routes under the host name `thestrongrope.com`, and it reads the caller's address from the proxy's header as on its own host. Still to prove on the real proxy at the switch |
| 2 | **`/join/{code}` and `/mcq/{code}`** answer 307 to the account host today; the new server has no such rule. Android claims both paths on this host, and the iOS link file lists `/mcq/*` | A shared join or MCQ link opened where the app is not installed ends on the 404 page | **Closed, 6 Dec 2026**: two 307 redirects in `hosts/site/nginx.conf`, checked by `hosts/site/selftest.sh`; after the second switch they point at the web app |
| 3 | **The iOS link file differs**: the copy here also lists `/join/*` and `/articles/*` | iOS would start opening article links in the app, which it does not do today | Owner's choice: keep today's file, or take the wider one on purpose |
| 4 | **Crawlers are kept out**: the build writes a `robots.txt` that refuses all (`TSR_SITE_NO_CRAWL: "true"` in `docker-compose.yml`) | Left on, the site drops out of search engines | Turned off at the switch. A sitemap exists on neither side |
| 5 | **No search box on the site**: the article list and the Lectures page have none (issue 22), and the home page's box sends `?q=` to a page that ignores it. The routes exist; only the pages lack it | Readers lose article and lecture search on the website; the app keeps it (gap 1) | Build the two search boxes on the routes, or switch without them (owner's choice) |
| 6 | **No analytics**: every page of the present site loads Google Analytics; `Layout.razor` loads none | Visit figures stop at the switch | Owner's choice |
| 7 | **The content is a copy**: 3 articles, 3 pages and the lecture file differ from the local tsr-web, and its `main` has moved | The new site would show older text | A fresh `tools/content-import.sh` from tsr-web's `main` before the switch, then a freeze of content edits in tsr-web, or the edits made here from then on |
| 8 | **Videos are fixed at build time** on the home page; today they refresh hourly | A new video shows only after the next deploy | Accept, or a small script that reads `/api/v1/youtube` in the browser |
| 9 | **Dropped on purpose, to confirm**: the Decap editor (`/admin`, `/config.yml`, `/api/auth`, `/api/callback`), the API reference (`/docs`, `/swagger.json`), the two unversioned `/api/articles` routes, `/search-index.json`, the redirect of four retired addresses (`/account`, `/register` and two more) to the home page, and the repair of addresses with a comma | No caller was found for any of them; the editor looks unused | Owner confirms |
| 10 | **`/api/v1/taxonomies/categories/{slug}/articles` is not built here.** The app has a method for it and no caller was found (`docs/specs/website-port/operations.csv`) | An older released build that calls it would get 404 | Confirm no released build calls it, or build the route |
| 11 | **`www.thestrongrope.com`** | Android claims the app's links on it too | The same proxy rules for both host names |

**Checks before it:** the site's parity run again after the fresh import (13 Nov 2026: 67 cases and 501 articles, none
failed); search parity is as of 29 Nov 2026; then, with the proxy rule on a trial host name, the app's Library screens
against that host, and the two app-link files fetched as a phone fetches them (JSON, no redirect).

**The day:** the domain's two host names are attached to the new stack; a smoke test of the home page, one article, one
old address, `/api/v1/articles` and both link files; tsr-web stays up, unattached, for a week as the way back.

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
| 3 | Read parity on real data: every GET replayed for a sample of members against PHP and against this API, the JSON compared, only counts of differences reported | This API gives PHP's answers on real, irregular data | GET routes done with their query parameters (5 Dec 2026): 132 routes, 690 paths, 13 members: no status code differs and every route is equal, under rules the report lists (ties PHP leaves open, files, one permission added here). The three POST routes that only read are equal too (43 requests). Six real gaps were found and fixed (a surah's name key, a spaces-only topic, a score's rounding, a topic's trailing space, a number as text, a class's country with a trailing space in the access rules). Found on the way: PHP's own PDF maker fails on the large reports. 6 Dec 2026: the same for 44 members, 19 of them chosen for irregular data (no class, many classes, a child, a grant, asked for deletion and others): no status code differs and no gap was found. The same day, each route with a path parameter was also asked with the caller's own classes, quizzes and children: two more real gaps, both on a class's standard MCQ list (a question's code with trailing spaces, the order of codes with a hyphen), fixed in the data load and the slice. With both fixes on the dev stack the whole replay ran again: that list is equal for every member, and the five differences left are the clock, two database read timeouts and two slow answers of the sign-in emulator while the machine was busy (equal when run again alone). Open: search with a query. Detail: `check-3-read-parity.md` |
| 4 | Patrol on iOS, and every journey against the loaded copy | The write paths and the real app on both platforms | Android on synthetic data: reviewer 20 of 20, personas 39 of 39 (3 Dec 2026). iOS 27.2 simulator on synthetic data (6 Dec 2026, with the UIScene change of PR 215, without which the app does not launch): reviewer 15 of 20, personas 31 of 39; the 13 failures are journey and simulator limits or not traced yet, none shown to be the API. The loaded copy: not started, it needs the owner's decision. Detail: `check-4-patrol-ios.md` |
| 5 | Each outside service once for real: FCM to a test phone, Firebase account deletion on a test account, Google Sheets, a WhatsApp send | The fakes behave like the real services | None proven |
| 6 | Load test at the real data size | No slow query appears at real volumes | `docs/specs/load-test` exists; not run at real size |
| 7 | Operations: a PostgreSQL backup and one restore drill, telemetry and alerts (issue 138), the production migrate step | A failure is seen and can be recovered from | Not done |
| 8 | A canary with no member data: only the Library and `quiz/info` paths go to this API in production | The production path, TLS and the proxy work under real traffic | Done by the first switch (the website), which sends the Library paths here; `quiz/info` is not part of it |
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
