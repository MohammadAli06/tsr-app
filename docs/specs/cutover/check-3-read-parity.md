# Check 3: read parity on real data (started 5 Dec 2026)

Check 3 of `plan.md`: this API gives PHP's answers on real, irregular data. Every GET is replayed for a sample of members
against both sides and the JSON compared. Reports hold counts, route paths and JSON key paths: no value, name or token.

## How it is run

Both sides answer from the same data, taken from the local PHP database (last written 3 Dec 2026):

| Side | Where | Data |
|---|---|---|
| PHP (tsr-account 1.8.0, the checkout mounted read only) | `tools/read-parity/compose.yml`, project `tsr-readparity`, `127.0.0.1:18092` | `tsr_readparity`, a copy of the PHP database on the same MariaDB server, reached as a user granted only that copy; the quiz state is a copy of PHP's state folder |
| This API | the dev stack | the dev database, reloaded from the same source (check 2) |

tsr-account's own stack and database are not touched; the PHP container is not on its network, so it cannot reach the
notifier. Each sampled member is signed in at each side's local Auth emulator by email (both sides match a member by a
verified email); emails and tokens live in memory for the run only.

`uv run python tools/read-parity/read_parity.py` (options: `--per-role`, `--only`). The sample is the same members each
run: up to N per role, chosen by a hash of the id. A list that differs only in order is reported as `(order)`.

## First run, 5 Dec 2026

The 80 GET routes with no path parameter, 13 members over the 5 roles that hold members: 1,040 request pairs.

- **Who may see what is the same on every pair**: no status code differs.
- **60 of 80 routes are equal for every member.**
- The 20 that differ, by cause as far as it is known:

| Group | Routes | State |
|---|---|---|
| The setup, not the code | `/app-version`, `/release-notes` (each side reads another catalog file); `issued_at` in `/me/permissions` and `/user/permissions`; `/admin/access-log` (PHP logs the run's own requests into its copy) | expected; to be excluded by name, each with its reason |
| List order only | `/admin/donors`, `/admin/teachers`, `/reports/conduction`, `/reports/students`, `/reports/tsr`, and part of `/reports/registrations` and `/reports/quran-leaderboard` | open: probably the sort rule for names |
| Content | `/admin/class-access/options` (number of cities and countries); `/me/permissions` (number of permissions, `revision`, 3 members); `/user/permissions` (`class_count`, and for 1 member `applicable_roles`, `mcq_admin`, `enrolled`); `/reports/mcq-adherence` and `/reports/pending` (MCQ counts); `/reports/registrations` (`preferredLocation`, `profession`); `/admin/whatsapp/reminders` and `/runs` (the error's wording); `/admin/feedback` (PHP's answer is not JSON) | open: each to be traced |
| Follow from the above | the two `download-all` routes of the reports that differ | open |

## Second run, 5 Dec 2026: the first differences traced, and the routes with a path parameter

133 GET routes (251 real paths, three per route that has a path parameter) for the same 13 members.
**No status code differs. 119 routes are equal for every member; 14 differed (see the third run).**

What the first 20 differences were:

| Cause | Routes | What was done |
|---|---|---|
| **The order of names.** MariaDB (`utf8mb4_unicode_520_ci`) ignores case, accents and trailing spaces and puts NULL first; PostgreSQL's default order differed at 26,360 of 26,413 members | every list sorted by a name | Fixed: 14 queries sort by `rtrim(x::text) collate "geo_ci_ai" nulls first`, which gives MariaDB's order at every row of members' names and cities, class names and cities, and MCQ topics (measured: 0 positions differ). Class codes already agreed |
| **PHP gives tied rows no order.** The same rows on both sides; they differ only among rows equal on PHP's sort key, which has no second key | `/reports/conduction`, `/reports/students`, `/reports/tsr`, `/reports/registrations`, `/reports/quran-leaderboard` (where the 100-row limit also cuts a tie) | Not a gap. The tool compares such rows in any order (`TIES` in `read_parity.py`, each list with its key) |
| **City and country names merged by MariaDB's collation** (33 against 30 cities, 9 against 7 countries) | `/admin/class-access/options` | Fixed: the lists are grouped in SQL under the same collation. The counts are equal now; which spelling of a merged name is shown still differs (open) |
| **PHP's older enrolment count** counts removed rows and rows of inactive classes (11 and 547 rows) | `/user/permissions` | Fixed: this route gives PHP's numbers, as PHP's own comment says it keeps them |
| **Three MCQ codes end with a space.** MariaDB joins them all the same; PostgreSQL did not (2 conducted MCQs missing of 2,232) | `/reports/mcq-adherence`, `/reports/pending` | Fixed in the load: the two code columns lose trailing spaces, counted in the report. The dev database got the same three rows changed |
| **A case-sensitive `max`** where MariaDB's ignores case | `/reports/registrations` (two fields) | Changed to the collation; the two fields still differ (open) |
| **A permission this API added on purpose** (`search-report:read:all`, owner, 2 Dec 2026) | `/me/permissions`, `/admin/permissions/members/{token}` for super admins | Explained; stays as a difference |
| **PHP fails.** `feedback_admin.php` calls `api_log_admin_action` without loading `lib/audit.php`: a fatal error with status 200 | `/admin/feedback` | A defect of PHP 1.8.0, not of this API. Not compared |
| **The setup** | `/app-version`, `/release-notes`, `/admin/access-log`, the WhatsApp routes (no notifier here), `issued_at` | Not compared, each named with its reason in the report |

## Third run, 5 Dec 2026: every compared GET route is equal

132 GET routes (248 real paths) for the 13 members: **no status code differs and 132 of 132 routes are equal.**
The 14 that were open:

| Cause | Routes | What was done |
|---|---|---|
| **A wrong key name: a real gap.** A surah's name was sent as `name`; PHP sends `surah` and the app reads `surah`, so the names would have shown blank | `/classes/{class_id}/conduction/new`, `/classes/{class_id}/conduction/{session_id}` | Fixed; both contract files assert the key |
| **Attendance order.** PHP's query has no `ORDER BY`; on the real data MariaDB reads the rows through the index on session and token, on the small synthetic copy in id order | `/classes/{class_id}/conduction/{session_id}` | This API orders by token, then id (the order members see today). The three conduction contract files no longer assert a position, since PHP's order depends on the data |
| **Standard MCQs that share a code.** PHP groups by code and shows one row's columns; this API took the least value of each column on its own | `/classes/{class_id}/mcq/standard` | Fixed: every column comes from the row with the lowest id |
| **The registrations' greatest value** among values MariaDB sees as equal | `/reports/registrations` | Fixed: the first row among equals, as MariaDB's `MAX` gives it (against MariaDB's own result: 0 of 3,216 members differ on three columns, 1 on `profession`) |
| **Which spelling of a merged city** | `/admin/class-access/options` | Fixed: the spelling of the lowest class id, as stored (0 of 30 cities and 0 of 7 countries differ from PHP's query) |
| **PHP shuffles.** A question with no stored option order gets one from `shuffle()` when its sheet or offline form is first read, so each side stored its own | `/mcq/manage/{quiz_id}/offline` | Not a gap; options are compared in any order |
| **Ties** on the donor's name; the class number of the conduction report read as PHP's cast reads it | `/admin/donors`, `/reports/conduction` | Tool rules (`TIES`) |
| **Files** | the PDF sheet, the two `download-all` workbooks | Status and kind of content are compared, not the bytes; the workbooks are compared cell by cell by the export parity tool on synthetic data |
| **The added permission**, and the WhatsApp run route | `/me/permissions`, `/admin/permissions/members/{token}`, `/admin/whatsapp/runs/{run_id}` | Left out by name with the reason |

What "equal" rests on: the rules the tool applies are listed in every report (ties, files, values only this API has, routes
not compared), each with its reason. A reader who doubts one can remove it from `read_parity.py` and run again.

## Fourth run, 5 Dec 2026: query parameters and files

The same 132 GET routes, now also with the query parameters each route's `api.yaml` names (each optional one alone, then all
together; a required one always): 690 real paths for the 13 members, 8,970 request pairs. A workbook and a CSV file are now
compared cell by cell. **No status code differs and 132 of 132 routes are equal**, under the rules below.
(131 in the full run, report `report-20261205T100459Z`; the last one after its rule, `report-20261205T101212Z`.)

The first run with query parameters had 15 routes that differed. What they were:

| Cause | Routes | What was done |
|---|---|---|
| **A topic that is only spaces: a real gap.** MariaDB's `NULLIF(topic, '')` sees it as empty, so PHP shows `Conducted`; this API showed a blank (269 such akhlaq topics, 169 ahkam, 70 other, 34 aqaed, 4 arabic) | `/reports/subject-conduction` and its download, `/reports/this-week/{class}` | Fixed: a topic whose `rtrim` is empty is `Conducted`; any other topic is unchanged |
| **The TSR score one point off on a rounding boundary: a real gap.** MariaDB keeps 9 decimals inside one nested expression (`(12/12 + 13/14 + 7/11)/3` is `0.85497835`, checked on MariaDB); this API rounded each part to 4 first (`0.855`, so 86 for 85) | `/reports/students` and its download | Fixed in `StudentRules.Of` |
| **A topic with and without a trailing space: a real gap.** One group to MariaDB, two here, so a class's maximum was split | `/reports/mcq-summary/download-all` | Fixed: grouped by `rtrim`, shown as the first quiz's spelling. PHP's own file changes between two identical requests (35 or 37 columns), so the tool adds such columns together before comparing |
| **A number written as text.** PHP's leaderboard workbook holds the recitation total as text | `/reports/quran-leaderboard/download` | Fixed: text here too |
| **MCQ codes that end in a space** (7 cells) | `/reports/mcq-adherence/download-all` | Not a gap: the data load removes those spaces on purpose (third run). The tool compares that column without them |
| **PHP fails.** Its PDF maker (dompdf) runs out of memory at 256 MB on the large reports: a fatal error with status 200 (37 requests) | the PDF of `/admin/donors/download`, `/reports/registrations/allocated/download`, `/reports/students/download`, `/reports/subject-conduction/download` | A defect of PHP on this data, not of this API, which returns the PDF. Counted apart in the report. Whether production has the same limit is not checked |
| **Ties**, as on the screens: the same rows, in another order among rows PHP's sort key leaves equal | eight downloads (`FILE_ANY_ORDER` in `read_parity.py`, each with its key) | Tool rule: those files' rows are compared in any order, without the serial number. The order itself is compared on the screen's route |
| **2 and 2.0** | several workbooks | One number: the tool compares whole numbers by value. A number kept as text is still a difference |
| **The setup** | `/search` with a query (PHP's search engine is not part of this setup: every kind is "unavailable"), `/admin/access-log/download` (each side logs its own requests) | Compared without their query parameters only |

A general finding behind three of these: MariaDB compares text ignoring trailing spaces, so `= ''`, `NULLIF`, `GROUP BY` and
joins treat `'x '` as `'x'`. The columns of the real data that hold a spaces-only value are the five session topics,
`non_conduction_reason`, `class_students.removed_reason` and `class_registrations.profession`; no other query of this API tests
those for emptiness.

Checks after the fixes: `dotnet build TsrApp.slnx` clean; `dotnet test domains/classes/api/tests` 684 pass; `dotnet test db/tests`
1,935 pass; `tools/classes-contract.sh test` and `tools/contract-reports2.sh test` on lane 1: no failed file; the tool's own
tests: 39 pass.

## Fifth run, 5 Dec 2026: the POST routes that only read

Of the catalog's 67 POST routes three only read: `/geo/cities`, `/geo/postal` and `/admin/class-access/preview` (its slice
writes nothing). The other 64 write and are not replayed on real data; check 4 covers them. `/admin/quiz/download` reads a
sheet but saves the scoreboard, so it is one of the 64. The tool sends each route 13 to 15 bodies (`post_bodies` in
`read_parity.py`): real lookups, lookups that find nothing, and bodies both sides refuse. 43 requests, 13 members.

| Finding | Where | Outcome |
|---|---|---|
| **A country with a trailing space: a real gap.** MariaDB's `=` ignores trailing spaces, so PHP's rule reaches the class; this API's matcher compared the text as stored and left it out (1 class of 59 for one country). The matcher is the one that decides which classes a class admin sees | `/admin/class-access/preview`, and every rule on a city, country or tag | Fixed: `RuleMatcher` ignores trailing spaces, as it already ignored case |
| The geo lookups | `/geo/cities`, `/geo/postal` | Equal for every body and member (200 and 422) |

After the fix all three routes are equal for the 13 members. Checks: `dotnet build TsrApp.slnx` clean; `dotnet test
domains/access/api/tests` 151 pass; `tools/access-contract.sh test` on lane 1: no failed file; the tool's own tests: 41 pass.

## Sixth run, 6 Dec 2026: 44 members, with members chosen for irregular data

`uv run --with openpyxl python tools/read-parity/read_parity.py --per-role 8 --per-group 2`: up to 8 members of each role (25 over
the 5 roles that hold members) and up to 2 of each of ten irregular groups (19: a teacher, in 3 or more classes, in no class,
removed from every class, a class helper, a parent, a child, with a permission grant, with a class access rule, asked for
deletion; `IRREGULAR` in `read_parity.py`). 132 GET routes and the 3 POST routes that only read, 732 requests a member.
Both sides ran the code of 5 Dec (PHP 1.8.0; this API before PR 209), on the same copy.

**No status code differs. 133 of 135 routes are equal for all 44 members, and every request of the 19 irregular members is
equal.** The two that differed, 3 request pairs of 32,208:

| Finding | Where | Outcome |
|---|---|---|
| **A no-break space in a name.** Two names that differ only by a space and a no-break space tie in both databases (`utf8mb4_unicode_520_ci` and `geo_ci_ai`, asked with made-up text), so either side may give them in either order; the tool's key told them apart | `/admin/donors`, 2 members | Not a gap. Tool rule: the name key reads a no-break space as a space. Three more replays of the route: equal |
| **PHP's own file changes between identical requests.** Six identical requests gave PHP three different files (35 and 37 columns) and this API one; the columns added together (fourth run) cover most of PHP's variants, not all | `/reports/mcq-summary/download-all` with one range of dates, 1 request of 396; a second replay of the route had 3, a third none | Not a gap: this API's file is the same every time. Left as it is in the tool |

The tool's own tests: 44 pass.

## Seventh run, 6 Dec 2026: callers chosen for the path

Until now a route with a path parameter was asked with random rows, so a member who is not an administrator mostly got a
refusal. `--own-paths` also asks each such route with paths made from rows related to the caller (`CALLER_SQL` and `own_paths`
in `read_parity.py`): their classes (as a student or the teacher), those classes' sessions and quizzes, their children, their
own token and registrations, and the actions they hold. Two routes got a better source for every caller (an extra student
for the claim state, one registration of each status for the classes of a registration).

`uv run --with openpyxl python tools/read-parity/read_parity.py --per-role 8 --per-group 2 --only "{" --own-paths --no-query --no-post`:
the 58 GET routes with a path parameter, 44 members: the 168 requests every member makes, and 3,459 more made from the
callers' own rows. **No status code differs.** Routes that had never answered 200 now do (a member's quiz, its questions
and score, their scores in a class, a child's classes, attendance and scores, a held permission, a member's student card), and
the 200 answers of the class routes rose several times (a class: 13 to 58; its students: 10 to 41; my attendance: 4 to 47). Both sides ran the code of 5 Dec.

| Finding | Where | Outcome |
|---|---|---|
| **A standard MCQ missing from a class's list: a real gap.** Five questions hold their MCQ's code with trailing spaces; MariaDB's `=` ignores them, so PHP counts them under the MCQ, and this API's join found no question for one MCQ and left it out | `/classes/{class_id}/mcq/standard`, 1 class | Fixed in the data load: `standard_mcq_questions.mcq_code` loses trailing spaces, as the two other code columns already did (`tools/data-load/sql/70-assessment.sql`; proof `test/prove-synthetic.sh`). **Not yet applied to the dev database** |
| **The order of codes with a hyphen: a real gap.** `utf8mb4_unicode_520_ci` puts a hyphen before a digit; the database's default order ignores it, so two MCQs of one subject came the other way round | `/classes/{class_id}/mcq/standard`, 5 requests | Fixed: the slice orders by `rtrim(code) collate "geo_ci_ai"` (`db/tests/AssessmentA2Tests.cs`). |
| Two members of one name | `/classes/{class_id}/manage` (`$.mcqStudents`), `/admin/transfers/classes/{class_id}/students` | Not a gap: PHP sorts by the name alone. Tool rule (`TIES`) |
| Two answers in the same second | `/mcq/manage/{quiz_id}/scores`, 1 request, not on every run | Not a gap: PHP sorts by the time alone. Tool rule |
| A question's options | `/mcq/quizzes/{quiz_id}/questions`, 25 requests | Not a gap: both sides shuffle them on every request. Tool rule: the options are compared in any order |

After the tool rules, 57 of 58 routes were equal for every member; the one left was the standard list. Checks: `dotnet build
TsrApp.slnx` clean; `dotnet test db/tests` 1,939 pass; `dotnet test domains/assessment/api/tests` 201 pass;
`tools/assessment-contract.sh test` on lane 5: 22 files, no failure; the data-load proof passes on a throwaway synthetic database.

### The confirming run (6 Dec 2026, both fixes on the dev stack)

The dev stack was updated to `develop` at `35abfb8` (PR 213) and the five question codes were trimmed in its database; the PHP copy
got PHP's quiz migration and the two files of tsr-account `8664d420`. The whole replay ran again with the callers' own paths
(`--per-role 8 --per-group 2 --own-paths`: 132 GET and 3 POST routes, 729 requests, 44 members). The standard list is equal for
every member. **130 of 135 routes were equal for all 44 members; none of the five differences is a gap:**

| Difference | Requests | Why it is not a gap |
|---|---|---|
| `/me/calendar`, `$.server_time` | 1 | The clock: the two sides answered in different seconds |
| `/reports/mcq-adherence/download-all`, `/reports/registrations`: 200 on PHP, 500 here | 1 each | The API's log shows two database read timeouts, at a time when the machine was also building and running iOS simulators. Equal for every member when the report routes ran again alone |
| `/reports/pending/download`, `/reports/summary/download`: 401 on one side | 1 each | The sign-in emulator did not answer in time (`emulator unavailable` in the log). Equal in the second run |

The second run (`--only /reports/`, 38 routes, the same 44 members): 36 of 38 equal. One request was again a 401 from the emulator
(`/reports/mcq-summary/{class_id}/download`). On `/reports/mcq-summary/download-all` 3 requests differed in cells: PHP's own file is
not the same on six identical requests for one range of dates (35 or 37 columns), and this API's is (37 columns each time).

A new tool rule from this run: a JSON key is compared without trailing spaces where the data load removes them (an MCQ code PHP
shows with a trailing space). The tool's own tests: 51 pass.

What the run showed that is not parity: under load the API answers 500 on a database read timeout, and 401 when the sign-in
emulator is slow. The emulator is not part of production; the read timeout is a question for check 6 (the load test).

Open, found on the way:

- Neither side removes trailing spaces from an MCQ code when the standard MCQs are updated from the sheet. PHP does not need to;
  this API would lose the question again if a sheet's code ended with a space.
- Seven other lists are still sorted by a text column in the database's default order (`MemberLookup`, `StudentLink`, `Geo`,
  `GeoCountries`, `SearchFacts`, `ClassStudentsPerformance`, and `StudentCard` on purpose). None differed in a replay.
- Still mostly refusals: the extra-student claim state (no live claim in the copy), the parent candidate, and the three class
  report downloads without their dates (their answers with dates were compared in the fourth run).

## Not covered yet

- Four routes that need a live code or a fixed slug (named in the report).
- Search with a query: PHP's search engine is not part of this setup. The values tried for a query parameter are few (two ranges of dates, two genders, one class, one level) and the same for every member.
- A PDF is compared by its status and kind of content only, and where PHP fails there is nothing to compare with.

## It passes when

No difference is left that is not explained by the setup, for every GET route and the agreed sample.
