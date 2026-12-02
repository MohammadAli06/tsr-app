# Student Matrix

Owner domain: `classes` · Status: live

## 1. Purpose
A coordinator reads, and downloads as xlsx or PDF, one row per brother per active Abuzar or Salman class in their reach, with his attendance, his MCQs and what he teaches, over the last 3, 6 or 12 months. It is the new API's copy of PHP's Student Matrix (tsr-account issues 1194 and 1208); the app 1.7.0 screen reads it.

## 2. Actors and scope
- **Actors:** a member holding `reports:read` at any scope (coordinator, gender admin, super admin).
- **In scope:** `GET /reports/student-matrix` and `GET /reports/student-matrix/download`.
- **Out of scope:** the screen and its colour bands, a period other than 3, 6 or 12 months, editing a figure, an admin-access log row (PHP writes none).

Words: *period* (whole calendar months ending today, both ends counted); *his joining day* (the earliest joining day of his memberships of the class that are not removed; none when none records one); *his window* (from the later of the period start and his joining day to the end of the period); *a held session* (marked as taken place, not deleted); *a live quiz* (a spot quiz of the class that is not deactivated); *his sessions* (not deleted, whose teacher is he, dated in the period from its start, in any class, level, status or reach).

## 3. Requirements (current behaviour)
Tests: **Hurl** = `domains/classes/spec/tests/report-student-matrix.hurl` (screen), `-download.hurl`, `-new-api.hurl`, run on both sides by `tools/contract-matrix.sh`; **DB** = `db/tests/StudentMatrixTests.cs`; **Unit** = `domains/classes/api/domain/StudentMatrixRules.Tests.cs`; **Export** = `tools/export-parity.cases` (matrix block).

| ID | Requirement (EARS) | Priority | Verification |
|---|---|---|---|
| MATRIX-R1 | IF the caller is not signed in, has no member number, or does not hold `reports:read` THEN the system SHALL refuse the report and the download with no row: "Not authenticated"; "Registration incomplete"; "You do not have permission to do that", in that order | Must | Test: Hurl; DB `TC_MATRIX_R1_02` |
| MATRIX-R2 | WHEN no period is named THEN the system SHALL use 12 months | Must | Test: Hurl (first big case) |
| MATRIX-R3 | IF the period is not exactly "3", "6" or "12" THEN the system SHALL refuse with 422 "months must be 3, 6 or 12", after the sign-in and permission checks | Must | Test: Hurl; Unit `Months_*`; DB `TC_MATRIX_R3_02`; Hurl-new |
| MATRIX-R4 | The system SHALL end the period today in the site's time (+05:30), start it on the same day N calendar months earlier (that month's last day when it has none), and state the first day, the last day and N | Must | Test: Unit `Today_*`, `The_period_starts_*`; Hurl (3, 6, 12 against each database's own dates) |
| MATRIX-R5 | The system SHALL show only classes in the viewer's `reports:read` reach (all; the caller's gender; the assigned classes; the union) | Must | Test: Hurl; DB `TC_MATRIX_R5_02` |
| MATRIX-R6 | WHILE the reach holds no class the system SHALL answer with no rows (a file with no rows), not a refusal | Must | Test: Hurl (screen and both downloads); Unit `The_reach_filter_*` |
| MATRIX-R7 | The system SHALL show a row per member per active SALMAN or ABUZAR class in reach with a membership not removed, whatever its status | Must | Test: Hurl (super admin) |
| MATRIX-R8 | WHILE a member has several memberships of one class not removed the system SHALL show one row and take the earliest recorded joining day | Must | Test: Hurl (Gamma); DB `TC_MATRIX_R8_02` |
| MATRIX-R9 | IF a member number is held by two accounts THEN the system SHALL show a row for each; IF by none, no row | Must | Test: Hurl |
| MATRIX-R10 | The system SHALL give each row token (text), name, level, class code and the class teacher's name, blank when there is no teacher or the number matches no account | Must | Test: Hurl; DB `TC_MATRIX_R10_02` |
| MATRIX-R11 | IF a class's teacher number is held by two accounts THEN every row of the class SHALL appear twice, once per account | Must | Test: Hurl |
| MATRIX-R12 | The system SHALL give Attendance % as present held sessions over held sessions of his class in his window (a name-list attendance row whose place equals his number counts), blank without sessions | Must | Test: Hurl; DB `TC_MATRIX_R12_02` |
| MATRIX-R13 | The system SHALL give MCQs attempted % as quizzes answered (at least one question) over live quizzes published in his window (today included); 0 when he answered none, blank without quizzes | Must | Test: Hurl; DB `TC_MATRIX_R13_02`, `TC_MATRIX_V_01` |
| MATRIX-R14 | The system SHALL give MCQ score % as his correct answers over the questions of those quizzes; blank without quizzes or without questions | Must | Test: Hurl; DB `TC_MATRIX_V_01` |
| MATRIX-R15 | The system SHALL name in Teaches the level of every class of his sessions | Must | Test: Hurl; DB `TC_MATRIX_R15_02` |
| MATRIX-R16 | The system SHALL also name the level of every active class he leads, with or without sessions | Must | Test: Hurl |
| MATRIX-R17 | The system SHALL write Teaches as level names in level order joined by ", ", each once; levels sharing a place show as one; blank when none | Must | Test: Hurl; Unit `Teaches_*`, `Two_levels_*`; DB `TC_MATRIX_R17_02` |
| MATRIX-R18 | The system SHALL give Conduction % as held over filed sessions of his; blank when none | Must | Test: Hurl |
| MATRIX-R19 | The system SHALL show the same Teaches and Conduction on every row of one brother | Must | Test: Hurl |
| MATRIX-R20 | The system SHALL give every percentage as a whole number rounded half up | Must | Test: Unit `Percent_*` |
| MATRIX-R21 | The system SHALL order rows by level place, class code in natural order, then name by bytes (capitals first) | Must | Test: Hurl; Unit `Rows_sort_*` |
| MATRIX-R22 | IF more than 20000 rows (counted after the account joins) THEN the system SHALL refuse as MATRIX-R23 | Should | Test: DB `TC_MATRIX_R22_01` (two cases) |
| MATRIX-R23 | IF the figures cannot be loaded THEN the system SHALL answer 500 "The Student Matrix could not be loaded. Try again.", with no row and no file | Must | Test: DB `TC_MATRIX_R23_01` |
| MATRIX-R24 | WHEN a caller downloads THEN the system SHALL give the screen's rows in a file named `Student-matrix-{from}-to-{to}.xlsx` or `.pdf` | Must | Test: Hurl; DB `TC_MATRIX_R24_02` |
| MATRIX-R25 | IF the format is not exactly "xlsx" or "pdf" THEN the system SHALL refuse with 422 "format must be xlsx or pdf", before the sign-in | Must | Test: Hurl (download) |
| MATRIX-R26 | WHERE xlsx, one sheet (the title with ":" as a space, cut to 31 characters): title row 1, row 2 empty, period row 3, the ten headers row 4, rows from row 5 | Must | Test: DB `TC_MATRIX_R26_01`; Export |
| MATRIX-R27 | WHERE xlsx, member number, names, codes and Teaches are text, percentages numbers, a blank no cell, a value starting "=" never a formula | Must | Test: DB `TC_MATRIX_R27_01`; Export |
| MATRIX-R28 | WHERE xlsx, the title (size 14), the period line and the headers are bold and every column has a width | Could | Test: DB `TC_MATRIX_R28_01` |
| MATRIX-R29 | WHERE pdf, an A4 landscape page with the title, the period and one table; loads nothing outside | Must | Test: DB `TC_MATRIX_R29_01`; Hurl |

## 4. Quality requirements
| ID | Characteristic | Requirement | Priority | Verification |
|---|---|---|---|---|
| MATRIX-Q1 | Compatibility | For the same synthetic data, caller and day, the new API answers as PHP: status, fields, values, blanks, order and messages for 3, 6, 12 months and each refusal; the xlsx files have the same sheets and cells | Must | Test: `tools/contract-matrix.sh parity` then `test`; `tools/export-parity.sh` (matrix cases) |

## 5. Rules and permissions
`reports:read` through `access` (`CanAsync` with no target, then `ReachAsync`, as PHP's `api_require` and `managedReach`): no gender parameter and no gender lock, so a super admin sees both genders. `ReportScope` is not used (it narrows to one gender and drops the demo class AYD1).

## 6. Interfaces
- **API:** `GET /reports/student-matrix?months=` and `GET /reports/student-matrix/download?format=&months=` (`spec/api.yaml`; slices `features/report-student-matrix*/`; the query and rules `domain/StudentMatrix.cs`, `StudentMatrixRules.cs`). Reads `membership.v_members`, `assessment.v_quizzes` (with `deactivated_at`) and `assessment.v_quiz_takings`.
- **Events:** none (a read).

## 7. Data
Reads only; no table or PII added. Retention as the tables it reads.

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| MATRIX-D1 | The reach is `reports:read` at any scope, then `managedReach`; no gender lock | PHP |
| MATRIX-D2 | Today is the +05:30 date, not UTC as the other class reports | PHP's `TIME_OFFSET` |
| MATRIX-D3 | The demo class AYD1 is shown when an active SALMAN or ABUZAR class in reach | PHP (the classes rule "every report leaves AYD1 out" has this exception) |
| MATRIX-D4 | Ties after level, class and name follow account id order | repeatable, PHP is undefined |
| MATRIX-D5 | Two levels sharing a place: the name written last wins, filed sessions before leads | PHP `array_merge` |
| MATRIX-D6 | A load failure is logged by exception type only | no member data in logs |
| MATRIX-D7 | A `months[]` or `months[x]` key is refused 422, whatever follows it (PHP: 422 alone, but a plain `months=` after it wins) | simpler; no client sends it |
| MATRIX-D8 | A class teacher number 0 and a membership number 0 join no guest account (blank teacher; no row) | PHP shows every guest account as the teacher |

## 9. Known limitations, gaps and open questions
- **PHP behaviour kept:** the sheet name is cut inside the last date (R26); name-list attendance counts (R12); a membership's status is not read (R7); Teaches and Conduction count sessions outside the viewer's reach and in the other gender's classes (R15, R16); two levels sharing a place show as one (R17); a number held by two accounts doubles rows (R9, R11); the format is checked before the sign-in (R25); an empty teacher name is blank, a missing member name is "" (R10).
- **Differences from PHP:** D7, D8; a permissions read that fails is a 500 here (PHP: 403); the period is computed once; the PDF renderer being down is 503.
- **Open questions for the owner:** O4 (sessions outside the viewer's reach counted), AYD1 shown, the fixed +05:30 where PHP reads `TIME_OFFSET` (production's value not checked).
- **Found while testing:** the pending report (seen on `GET /reports/pending`) and the two MCQ reports that share the helper (`McqSummaryReport`, `McqAdherenceReport`) answer 500 for an administrator when any class in reach has no teacher (`ReportClasses.ForIdsAsync` reads `Teacher` as required; PHP allows a null teacher). Not changed here; the matrix lane deletes its classes after a full run so other lanes do not meet it, but not after `--prepare`: a run of every Hurl file, or of export parity, that prepares the matrix lane first still meets the 500 on `report-pending.hurl`. This hides the defect and does not fix it; it needs its own issue.
