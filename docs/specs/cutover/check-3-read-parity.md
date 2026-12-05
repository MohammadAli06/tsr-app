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
**No status code differs. 119 routes are equal for every member; 14 differ and are open.**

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

Open after this run (not traced yet):

- `/classes/{class_id}/conduction/new` and `/classes/{class_id}/conduction/{session_id}`: `holyQuran[]` has `name` here and `surah` in PHP; the attendance order.
- `/classes/{class_id}/mcq/standard` (a quiz name), `/mcq/manage/{quiz_id}/offline` (the order of options), `/mcq/manage/{quiz_id}/sheet` (not JSON).
- `/admin/donors` and `/reports/conduction` (order, for some members), `/reports/registrations` (two fields), `/admin/class-access/options` (spelling).
- The two `download-all` files, which follow from the lists above.

## Not covered yet

- Four routes that need a live code or a fixed slug (named in the report), and callers chosen for the path: the paths are random rows, so most answers are a refusal, equal on both sides.
- The POST routes that only read (search, the geo lookups).
- More members per role, and members chosen for irregular data (no class, many classes, a child, a deleted account).
- Query parameters: routes that need one answer 422 on both sides, which proves only the refusal.

## It passes when

No difference is left that is not explained by the setup, for every GET route and the agreed sample.
