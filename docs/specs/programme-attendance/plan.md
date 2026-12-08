# Record programme attendance from a spreadsheet

Working proposal for [issue #204](https://github.com/thestrongrope/tsr-app/issues/204). Success means an admin can download a sheet for one programme, record attendance, and reopen the saved result beside a member's records. This branch holds the draft until the maintainer settles ownership. At review time, move the agreed requirements to the issue and the implementation and verification sections to the draft PR description.

## Approach

Propose a `programmes` domain. A programme can bring together members from several classes, choose a different roster for each session, and keep attendance after a member changes class. That lifecycle gives programmes responsibility for the records. Classes supplies class information and membership supplies member identity through their published interfaces. The maintainer has the final ownership decision.

Start with an app-generated workbook for one programme and roster. Make it usable from Flutter Web so staff can work in their usual spreadsheet editor. Include the setup necessary to complete one real workflow: create a programme, select members for a reusable roster, and schedule its sessions. Defer arbitrary third-party sheet layouts, fuzzy matching, bulk roster filters and programme-type administration.

## Proposed requirements

All IDs below are new and proposed for the issue. Confirm the permission scope and blank-cell rule with the maintainer alongside ownership.

| ID | Requirement |
|---|---|
| PATT-R1 | When an authorized admin creates a session, the system shall retain the selected roster and its eligible members for that session. |
| PATT-R2 | When an authorized admin downloads attendance, the system shall provide an editable XLSX with class number, member name, stable row reference and a column for each selected roster session. |
| PATT-R3 | When the admin uploads the edited sheet, the system shall preview the changes: P means in person, O means online, a dash means absent, and blank preserves the previous value. |
| PATT-R4 | If a row has a missing, unknown or duplicate reference, the system shall flag the row and exclude it from confirmation until corrected or explicitly skipped. |
| PATT-R5 | When the admin confirms a valid preview, the system shall save exactly the approved marks atomically, with at most one mark per session and member. |
| PATT-R6 | If the caller lacks the programme attendance permission or the target falls outside their granted scope, the system shall deny access to its attendance operations. |
| PATT-R7 | When an authorized admin opens a member's attendance record, the system shall show that member's recorded sessions within the admin's scope. |

## Changes and delivery order

1. **Prove the workbook round trip.** Generate a synthetic template through platform's `ReportExport`, edit it in Excel or LibreOffice, save and parse it. Include a stable session reference alongside each human-readable date so two sessions on the same date stay distinct. Match by the issued row reference and check session eligibility on the server. Names and class numbers are display fields. Treat an unmarked cell as distinct from a recorded absence.
2. **Add programme storage and access.** Under the approved domain, add the module, glossary, PostgreSQL migrations and synthetic fixtures. Model programmes, rosters, roster membership, sessions, session membership and attendance. Snapshot eligibility when a session is created. Enforce unique session/member marks and valid statuses. Define the attendance action in `access` and apply its target scope on setup, reads, exports and writes. Start with explicitly granted admins. Use domain-owned migrations and register the module in the API host. Include programme records in account erasure.
3. **Deliver the API contract.** Add setup, workbook download, import preview, confirmation and member-history operations to the domain's `spec/api.yaml` and the host route catalog. Existing app clients continue to use their current routes. No new event consumer is needed for the round trip. Preview performs no attendance writes. Reject malformed or oversized workbooks, unexpected session columns and invalid marks with actionable messages. Validate workbook programme, roster and session references against the requested target. Enforce upload, expanded data and row limits while reading. Keep the reader compatible with the native API build and its spreadsheet dependency test.
4. **Confirm safely.** Bind the reviewed changes to the caller and target. Recheck access, session eligibility and the previous marks at confirmation, inside the write transaction where applicable. Reject stale conflicting changes and ask for a fresh preview. An identical retry succeeds without duplicating a mark. Report saved, unchanged and skipped counts.
5. **Wire the Flutter workflow.** Put the new feature screens in the owning domain's `app/` package and register navigation in `hosts/app`. Provide programme/roster setup, session selection, download, file picker, row-level preview, explicit skip, confirmation summary and a link from the member record to scoped attendance history. Exercise browser file selection and download through the normal signed-in route.

## Verification plan

### Workbook implementation

The workbook template and read-only preview are implemented under `domains/programmes/api/domain/`. They accept a caller-supplied roster snapshot. Each row carries its member reference and each date heading carries its session reference. The reader accepts up to 1,000 roster rows, 50 sessions and a 4 MiB XLSX upload. An invalid reference or mark yields a row error with no proposed changes.

Run `dotnet test domains/programmes/api/tests` to check the template, editor round trip and refusal cases. A separate desktop Excel check on 7 December 2026 opened the generated workbook, entered P for one session, cleared an existing online mark for another, saved it, and previewed exactly one change. The API now persists rosters, sessions and confirmed marks. The Flutter Manage tab exposes setup, export, import review and confirmation. Recorded marks also appear from student and subscriber cards. See the [implemented capability](../../../domains/programmes/capabilities/programme-attendance.md) for scope and limits.

Each row is a planned acceptance test. Use only synthetic fixtures. Store HTTP cases under the owning domain's `spec/tests/`, transaction and migration checks in `db/tests/`, and Flutter tests beside the relevant app package.

| Case / requirement | Level | Given | When | Then |
|---|---|---|---|---|
| TC-PATT-R1-01 | Database | A session was created for roster A | A member leaves A and joins B | Eligibility and previously recorded marks for the original session survive. |
| TC-PATT-R2-01 | Browser and workbook | Two roster members share a name and two sessions share a date | An admin downloads the sheet, sorts rows, edits it and saves it in a spreadsheet editor | The import identifies both members and both sessions correctly. |
| TC-PATT-R3-01 | API contract | An existing mark and four eligible cells | The admin previews P, O, dash and blank | The preview shows three explicit marks and one preserved value. Reading history still returns the original data. |
| TC-PATT-R4-01 | API contract | A sheet contains an unknown, missing or duplicate reference | The admin previews, then explicitly skips all flagged rows | The preview identifies the affected rows. Confirmation saves only the valid rows. |
| TC-PATT-R5-01 | Database and API | Two admins preview the same marks | One confirms, retries, then the other submits a conflicting change | The retry adds no duplicate. The stale confirmation writes nothing, including its otherwise valid rows. |
| TC-PATT-R6-01 | API contract | An anonymous caller, an ungranted member and an admin scoped to another programme | Each attempts download, preview, confirm and history access | Anonymous requests receive 401. Unauthorized targets disclose no attendance and allow no writes. |
| TC-PATT-R7-01 | Flutter Web | An authorized admin confirmed marks for a synthetic member | The admin reopens that member's record | The correct programme, sessions and saved statuses appear within scope. |

Add rejection cases for an invalid mark, a formula in a mark cell, a cross-programme sheet and a file exceeding the configured limits. Verify that a failed import leaves all existing records intact.

Implementation gates: zero-warning .NET build, native AOT publish, domain and host tests, database tests, Hurl against the synthetic AOT stack, Flutter analysis and tests, and a desktop browser round trip. Record actual results in the eventual PR.

## Risks, rollout and living documentation

The highest uncertainty is reading an editor-resaved workbook within the API's native-build constraints. Run the round-trip test before committing to the workbook layout. Use additive migrations and enable the permission first for a pilot programme. If an import defect appears, revoke recording access and preserve recorded data for reconciliation. Avoid logging workbook contents or member identifiers.

When the feature ships, document its verified rules and requirement-to-test links in the owning domain's `capabilities/programme-attendance.md`. The domain capability document then describes the supported workflow.
