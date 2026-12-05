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

## Not covered yet

- The 63 GET routes with a path parameter (a class, a member, a quiz): ids must be taken from the list answers.
- The POST routes that only read (search, the geo lookups).
- More members per role, and members chosen for irregular data (no class, many classes, a child, a deleted account).
- Query parameters: routes that need one answer 422 on both sides, which proves only the refusal.

## It passes when

No difference is left that is not explained by the setup, for every GET route and the agreed sample.
