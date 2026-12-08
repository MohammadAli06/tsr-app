# Programme attendance

In **Manage → Programme attendance**, select a gender scope, create a programme and add a named roster. Find members by name or token. Scheduling a session copies the current members into its attendance list. Later roster edits apply to future sessions.

Download the XLSX, mark the session columns, and upload the edited sheet. The app shows changes per member and date. A flagged row must be explicitly skipped or corrected in the file. Confirm saves all reviewed marks together. Open a roster member, student card or subscriber card to see recorded sessions.

| Requirement | Rule | Verification |
| --- | --- | --- |
| PATT-R1 | A session snapshots membership. Later membership edits preserve the session. | ProgrammeAttendanceTests |
| PATT-R2 | Issued workbooks carry stable member and session references. | AttendanceWorkbookTests |
| PATT-R3 | P = in person, O = online, dash = absent. Blank preserves the current mark. | AttendanceWorkbookTests |
| PATT-R4 | Missing, duplicate and unknown references require review. | AttendanceWorkbookTests, attendance_review_test.dart |
| PATT-R5 | Confirmation belongs to the caller and roster. It expires after 30 minutes. Concurrent edits conflict and a successful retry returns its original count. | ProgrammeAttendanceTests |
| PATT-R6 | Each operation requires programme-attendance:record for the programme's gender. The super admin role receives the global grant. | ProgrammeAttendanceTests |
| PATT-R7 | Member history shows confirmed marks within the caller's scope. Account erasure deletes membership, marks and associated previews. | ProgrammeAttendanceTests |

The workbook supports up to 50 sessions and 1,000 distinct members per roster. Uploads are limited to 4 MiB. Search returns up to 50 matches. A fresh preview replaces the caller's outstanding preview for that roster.
