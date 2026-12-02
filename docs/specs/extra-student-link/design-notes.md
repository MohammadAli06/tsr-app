# Extra-student link: design notes (issue 169, with issue 170 in view)

Status: design note, 2 Dec 2026. A plan will be built on it. Nothing is built yet.

PHP is the oracle. Paths on the PHP side are in the tsr-account repository and are given as `php:<path>:<line>`.
Paths on this side are relative to this repository's root.

Main PHP sources:

- `php:web/models/studentlink.php` (826 lines)
- `php:web/api/mobile/routes/student_link.php`
- `php:web/api/mobile/routes/class_manage.php`
- `php:migrations/2026_11_20_token_aliases.sql`
- `php:migrations/2026_11_20_students_link_permission.sql`, `..._role_grant.sql`, `2026_11_25_students_link_gender_permissions.sql`, `2026_11_28_students_link_gender_role_grants.sql`

## 0. What PHP does, in one page

Routes (`php:web/api/mobile/index.php:254-255`):

- `GET /admin/extra-students/{token}/link/{member_token}`: the preview. It changes nothing.
- `POST /admin/extra-students/{token}/link/{member_token}` with body `{resolutions: [{kind, itemId, keep}]}`: the link.

The order of checks on the **preview** (`student_link.php:122-143`):

1. Sign in.
2. `students:link` at any scope, or 403 `You do not have permission to do that` with no code (`student_link.php:46-51`; `php:web/api/mobile/lib/response.php:244-252`).
3. The admin access log entry.
4. The limit: 30 an hour in the bucket `student_link`, per user.
5. The model.

The order of checks on the **link** (`student_link.php:150-177`):

1. Sign in.
2. The permission, as for the preview.
3. The resolutions' shape. A failure is 422 with code `invalid_resolutions`, before the log and the limit (`:75-90`).
4. The admin log.
5. The limit, in the SAME bucket as the preview.
6. The model. The model refuses more than 500 resolutions, or an unknown kind, with `InvalidArgumentException`, before the transaction. The route answers 422 `invalid_resolutions` (`studentlink.php:595-610`, `student_link.php:166-167`).

The model's checks, in order (`studentlink.php:499-525`). The first one that fails is the answer.

| Order | Status | Preview | Link | Condition |
|---|---|---|---|---|
| 1 | `not_extra_student` | 404 | 409 | The extra student is unknown, the number is shared by several people, the person is not an extra student, or (issue 170) is outside the operator's reach |
| 2 | `same_student` | 422 | 422 | The member's number is the extra student's own |
| 3 | `member_is_guest` | 422 | 422 | The member's number is 0 or below. A path that is not plain digits becomes 0 (`member_enrol.php:51-54`) |
| 4 | `member_not_found` | 404 | 404 | The number is unknown or shared, is an old number of an earlier link, or (issue 170) is outside the operator's reach. Text `No registered member has this token` |
| 5 | `member_is_extra_student` | 422 | 422 | The member is an extra student too |
| 6 | `unmovable_records` | 422 | 422 | The extra student holds a record from the lists in section 1 that cannot be moved |
| 7 | `other_gender` | 422 | 422 | The member's gender is known, and some class the extra student was EVER in (removed rows count) has the other known gender |
| 8 | `too_many_conflicts` | 422 | 422 | More than 500 conflicts |
| 9 | `records_changed` | n/a | 409, with `preview` | The resolutions do not name exactly the present conflicts |

- A 422 or 404 body is `{"detail", "code"}` (`student_link.php:93-116`).
- An exception is 500 `Nothing was changed`.
- A successful preview answers `{member, extra: {token, name, classes[]}, conflicts[]}`. `member` is the member card of `GET /admin/members/{token}`.
- A successful link answers `{linked: true, memberToken, classIds}`.

**The move**, inside one transaction (`studentlink.php:221-273`):

1. Lock both `users` rows, lowest id first.
2. Run the checks again.
3. Read the conflicts again and compare them with the resolutions.
4. Record the class ids the extra student was ever in.
5. Delete the losing side of each conflict.
6. Run the seven `MOVES` updates.
7. Delete the extra student's notifications.
8. Delete the extra student's `users` row.
9. Insert into `token_aliases`.
10. Write one `class_audit_log` row per class.
11. Close any claim (issue 1136).

After the commit, PHP touches the search outbox for both people and logs `student_link.linked` (`:326-332`).

## 1. Every table the link touches, and its counterpart here

**Key column.** PHP joins every record on the member number (`token`), never on `users.id`, except the five tables in `UNMOVABLE_BY_ID` (`studentlink.php:18-20, 80-83`).

This repository does the same:

- Every table PHP keys by `token` is keyed by the same token column here. The names are copied from PHP.
- Every table PHP keys by `users.id` is keyed by identity's user id here (`identity.users.id`).
- Two tables here have no twin in PHP, because they were columns of PHP's `users`: `membership.member_profiles` and `access.user_roles`. Both are keyed by user id. Deleting PHP's `users` row therefore means deleting three rows here (see risk 1).

### 1.1 KINDS: what can conflict (`studentlink.php:37-56`)

| Kind | PHP table, token column, item | Here | Owner | Key here |
|---|---|---|---|---|
| membership | `class_students.token_no`, `class_id` | `classes.class_students` | classes | `token_no` |
| attendance | `class_attendance.token`, `session_id`, only where `extra_student = 0` | `classes.class_attendance` (has `extra_student`) | classes | `token` |
| registration | `class_registrations.token`, `for_classid` | `membership.class_registrations`. Readable through `membership.v_registrations` (id, token, for_classid, status, created_at) | membership | `token` |
| event | `class_events_registration.token`, `class_event_id`, only where `deleted_at is null` | **none here** | classes (proposed) | `token` |
| quiz | the union of `spot_quiz_submissions` and `spot_quiz_responses`, on `spot_quiz_id` | `assessment.spot_quiz_submissions`, `assessment.spot_quiz_responses` | assessment | `token` |

The preview labels each conflict (`studentlink.php:674-695`). The label tables are:

- `classes`, `class_sessions` (classes)
- `class_events.name`: **none here**
- `spot_quizzes.name` (assessment; the column exists here, but no view publishes it)

### 1.2 MOVES (`studentlink.php:61-69`)

| PHP table and column | Here | Owner |
|---|---|---|
| `class_students.token_no` | `classes.class_students.token_no` | classes |
| `class_attendance.token` (`extra_student = 0`) | `classes.class_attendance.token` | classes |
| `class_registrations.token` | `membership.class_registrations.token` | membership |
| `class_events_registration.token` (deleted rows too) | **none here** | classes (proposed) |
| `spot_quiz_submissions.token` | `assessment.spot_quiz_submissions.token` | assessment |
| `spot_quiz_responses.token` | `assessment.spot_quiz_responses.token`. It has the unique index (question, token) `spot_quiz_responses_question_token` (`domains/assessment/api/AssessmentContext.cs:85`). The quiz conflict makes it safe | assessment |
| `student_transfers.token_no` | `classes.student_transfers.token_no` | classes |

### 1.3 UNMOVABLE_BY_TOKEN: any row refuses (`studentlink.php:72-77`)

| PHP table and column | Here | Owner |
|---|---|---|
| `user_devices.token` | `notifications.user_devices.token` | notifications |
| `user_guardians.child_token`, `.parent_token` | `membership.user_guardians` | membership |
| `student_interests.token` | `membership.student_interests.token` | membership |
| `class_registrations_languages.token` | `membership.class_registrations_languages.token` | membership |
| `students.token_no` | **none here**. The table was left behind, 137 rows (`docs/specs/initial-build/schema-phase-tables.csv:60`) | membership (proposed in that file) |
| `teachers.token` | `classes.teachers.token` | classes |
| `classes.teacher` | `classes.classes.teacher` | classes |
| `class_access_rules.token` | `access.class_access_rules.token` | access |
| `account_deletion_requests.token` | `identity.account_deletion_requests.token` | identity |

### 1.4 UNMOVABLE_BY_ID: any row refuses (`studentlink.php:80-83`)

| PHP table and column | Here | Owner |
|---|---|---|
| `user_permissions.user_id` | `access.user_permissions.user_id` | access |
| `member_event_settings.user_id` | `notifications.member_event_settings.user_id` | notifications |
| `feedback.user_id` | `platform.feedback.user_id` | platform |
| `quiz_registrations.userid` | **none here**. Left behind, 331 rows. The CSV notes that the key may be `users.id` or a token, and that this is unverified (`schema-phase-tables.csv:49`) | assessment (proposed) |
| `quiz_responses.userid` | **none here**. Left behind, 3,930 rows (`schema-phase-tables.csv:50`) | assessment (proposed) |

### 1.5 Other tables

| PHP | Here | Owner | Key here | Notes |
|---|---|---|---|---|
| `user_notifications.user_token`: deleted (`studentlink.php:263`) | `notifications.user_notifications.user_token` | notifications | token | |
| `users`: deleted by id (`:264`); read for email, `firebase_uid`, `lastlogin`, gender (`:534`) | `identity.users` (token, email, firebase_uid, lastlogin) | identity | id and token | Gender is in `membership.member_profiles.gender`, raw text. Read it through `membership.v_members.gender` |
| (the profile columns of `users`) | `membership.member_profiles` | membership | user_id | Must be deleted with the user. `v_members` is driven by `identity.v_users` (`domains/membership/api/Migrations/20261111090006_PublishedViews.cs:19-22`), so an orphan profile would not show, but it would be dead data |
| (`users.roleid`) | `access.user_roles` (a row only when the role is not 0) | access | user_id | Must be deleted with the user. PHP's delete drops it implicitly |
| `token_aliases` (old_token PK, member_token, linked_by, linked_at) | **none here**. The retired-numbers table, new | identity (proposed, section 2) | old token | Also read by PHP's number allocator (`php:web/models/subscribers.php:873-885`) and by the quiz import (`php:web/models/quizadmin.php:1279-1330`) |
| `class_audit_log` (`studentlink.php:311-323`) | `classes.class_audit_log`. Action CHECK includes `updated`; details is jsonb (`domains/classes/api/ClassesContext.cs:204-213`) | classes | class_id, performed_by is a token | The deactivated-classes screen filters `action = 'deactivated'` (`domains/classes/api/features/admin-deactivated-classes/AdminDeactivatedClasses.cs:60,89`), so new `updated` rows do not change it |
| The search outbox, `outbound_messages` channel search (`php:web/models/searchoutbox.php:32-44`) | **no per-change feed here** | search | n/a | The `search-feed` worker reconciles everything at start and every 10 minutes (`domains/search/api/workers/SearchFeedWorker.cs:13`; `domains/search/CLAUDE.md`, "The feed"). The classes domain hands off through its outbox event and sends no search touch (`domains/classes/CLAUDE.md`, rules) |

Tables here that name a member but are on none of PHP's lists:

- `classes.class_sessions.teacher`, `classes.teachers_history.token`, `platform.admin_access_log`.
- The actor columns: `added_by`, `removed_by`, `transferred_by`, `modified_by`, `performed_by`.

PHP leaves the matching rows alone, and so does this design. An extra student never signed in, so it never acted.

## 2. Who owns the slice, and who owns the retired numbers

**The slice: `classes`.** The reasons, by `domains/CLAUDE.md`:

- **Rule 12, the change test.** Most of the rows read and moved are classes' own: enrolment, attendance, transfers, the new event registrations, the audit log, the teacher and class-teacher blockers.
- **The roster fields of LINK-R17 are classes' answers.** `extraStudent` is on every roster answer: `GET /classes/{id}/students`, the manage payload, and the student actions that answer with the roster (`domains/classes/api/domain/ClassRoster.cs:17, 60-75`). PHP's matching code is `php:class_manage.php:164-176, 220, 295`. `can.link` is on the manage payload only (`php:class_manage.php:158-162, 236`; here `ClassRoster.Can`, `ClassRoster.cs:36-55`).
- **The by-token admin routes are already classes'.** They are `GET /admin/members/{token}` and `POST /admin/members/{token}/enrolments` (`docs/specs/initial-build/operations.csv:171-172`). PHP's link routes reuse their helpers: the member card, the token parsing, the 404 text and the throttle (`student_link.php:17, 68, 103, 126`). Here those are `domains/classes/api/domain/MemberLookup.cs`.
- **Classes already depends on `identity`, `membership`, `notifications`, `access` and `platform`** (`domains/classes/api/ClassesModule.cs:112`). It must add **`assessment`**. Assessment depends only on access, notifications and platform (`AssessmentModule.cs:52`), so there is no cycle.

`identity` cannot own the slice: membership references identity, so identity cannot call membership (`domains/identity/CLAUDE.md`, Dependencies). `membership` owns too little of the data.

**The retired-numbers table: `identity`, as `identity.retired_tokens`.** Its columns are PHP's: old_token PK, member_token, linked_by, linked_at, and an index on member_token. The reasons:

- **LINK-R14, "never issue that number again".** The one number allocator is identity's `TokenAllocation`. It reads `max(token)` from `identity.users` only (`domains/identity/api/domain/TokenAllocation.cs:19`). PHP reads the union of users and aliases (`subscribers.php:873-885`). The allocator must read the new table under its own lock, 7100001. That only stays inside one domain if identity owns the table.
- **A number is identity's fact.** Identity owns `users.token`. Retiring a number belongs with deleting the `users` row, in one identity command (section 3).
- **Readers.** Classes needs "is this number an old one" for `member_not_found`. Assessment needs "old number to member" for the quiz import. Both read it through a new view, `identity.v_retired_tokens(old_token, member_token)` (rule 2).

Each new table without a counterpart goes to the owner `schema-phase-tables.csv` proposed:

| Table | Owner |
|---|---|
| `class_events` (event labels) and `class_events_registration` | classes |
| `students` | membership |
| `quiz_registrations`, `quiz_responses` | assessment |

Each is created with PHP's columns. Nothing on this side writes them except the link's move. The separate load of real data must copy them: until it does, they are empty on a real database (risk 3).

## 3. Published commands, for one transaction

**Existing examples of a command run on the caller's transaction:**

- `IdentityCommands.CreateMemberAsync(tx, clock, ct)`, then `MembershipCommands.CreateProfileAsync(tx, token, ...)`. Classes' bulk add calls them in one transaction (`domains/classes/api/features/class-students-bulk/ClassStudentsBulk.cs:258-259`).
- `NotificationsErasure.EraseDevicesAsync(tx, token, ct)`, `EraseEventSettingsAsync`, `PlatformCommands.RedactRecipientsAsync(tx, ...)` and `EraseFeedbackAsync(tx, userId, ct)`. Identity's deletion completion calls them in its transaction (`domains/identity/api/features/admin-deletion-complete/AdminDeletionComplete.cs:288-290, 304`).
- A read on the caller's transaction already exists as a command: `IdentityCommands.EmailTakenAsync(tx, token, email, ct)` (`domains/identity/api/IdentityCommands.cs:60`, used at `ClassStudentEdit.cs:131`).

**Rules these commands follow:**

- Plain parameters (int, `IReadOnlyCollection<int>`), and no Entity Framework type. `hosts/api/tests/PublishedCommandTests.cs` checks this.
- A public static class per owner, listed in `PublicSurfaceTests`.
- Each command throws on bad input.
- The admin access log is NOT one of them. `PlatformCommands.RecordAdminAccessAsync` commits on its own and must run before the transaction (`domains/CLAUDE.md` rule 3).

The classes slice writes its own tables directly: `class_students`, `class_attendance`, `student_transfers`, `class_audit_log` and the new `class_events_registration`. Seven commands are needed from other domains:

| # | Command (owner) | Signature | What it does |
|---|---|---|---|
| 1 | `IdentityCommands.LockUsersAsync` (identity) | `Task<IReadOnlyList<int>> LockUsersAsync(DbTx tx, IReadOnlyCollection<int> tokens, CancellationToken ct)` | `select id from identity.users where token = any(...) order by id for update`, with `lock_timeout` 5s. Returns the ids. This is PHP's `UPDATE users SET roleid = roleid`, lowest id first (`studentlink.php:230-233`). It also blocks a sign-in that would set `lastlogin` mid-link |
| 2 | `IdentityCommands.RetireMemberAsync` (identity) | `Task<bool> RetireMemberAsync(DbTx tx, int userId, int oldToken, int memberToken, int linkedBy, TimeProvider clock, CancellationToken ct)` | Deletes the `identity.users` row by id. Inserts `identity.retired_tokens(old_token, member_token, linked_by)`. Writes the event `identity.token_retired` (oldToken, memberToken). Returns false and writes nothing if the row is gone, or if the number is already retired |
| 3 | `MembershipCommands.MoveRegistrationsAsync` (membership) | `Task MoveRegistrationsAsync(DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromClassIds, IReadOnlyCollection<int> dropToClassIds, CancellationToken ct)` | Deletes `fromToken`'s rows whose `for_classid` is in the first list (the conflicts where the member is kept). Deletes `toToken`'s rows whose `for_classid` is in the second list. Then sets `token = toToken` on every row of `fromToken` |
| 4 | `MembershipCommands.RemoveProfileAsync` (membership) | `Task RemoveProfileAsync(DbTx tx, int userId, CancellationToken ct)` | Deletes the `member_profiles` row of that user id |
| 5 | `AssessmentCommands.MoveQuizRecordsAsync` (assessment; the file `api/AssessmentCommands.cs` is new) | `Task MoveQuizRecordsAsync(DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromQuizIds, IReadOnlyCollection<int> dropToQuizIds, CancellationToken ct)` | The same pattern on `spot_quiz_submissions` and `spot_quiz_responses` together, by `spot_quiz_id` (`studentlink.php:298-302`). Then moves both tables. Takes no `QuizLock`, as PHP takes none |
| 6 | `NotificationsCommands.DeleteInboxAsync` (notifications) | `Task<int> DeleteInboxAsync(DbTx tx, int token, CancellationToken ct)` | `delete from notifications.user_notifications where user_token = token` |
| 7 | `AccessCommands.RemoveRoleAsync` (access; the file `api/AccessCommands.cs` is new, access's first command) | `Task RemoveRoleAsync(DbTx tx, int userId, CancellationToken ct)` | Deletes the `access.user_roles` row of the user id, which is what PHP's users delete did to `roleid`. The caller then calls `Permissions.Forget` |

The order inside the classes transaction:

1. Advisory lock 7200001 on each token, ascending. This is the lock of the by-token enrolment (`domains/classes/api/features/admin-member-enrol/AdminMemberEnrol.cs:26, 167-168`). PHP ties the link's lock to `enrolLocked` (`studentlink.php:230`).
2. Command 1.
3. The checks, again.
4. The conflicts, again.
5. The losing deletes and the moves on classes' tables.
6. Commands 3 and 5.
7. Command 6.
8. Command 4, command 7, then command 2.
9. The audit rows.
10. The outbox event `classes.student_linked` (fromToken, toToken, classIds, linkedBy).

**Reads, not commands (rule 2):**

- The blockers of 1.3 and 1.4 are read through one new view per owner, `<schema>.v_link_blockers(token, user_id, source)`. This covers identity, membership, access, notifications, platform and assessment; classes reads its own tables. It would be access's first view. The alternative is a method on `Permissions`. **The plan must choose.**
- `identity.v_users` gains `has_signed_in` (`lastlogin is not null`), appended to the view (`domains/identity/api/Migrations/20261111090001_PublishedViews.cs:19-22` has no last sign-in today).
- `identity.v_retired_tokens` (section 2).
- `assessment.v_quiz_takings(quiz_id, token, answered, correct, submitted_at)` over the union of submissions and responses. `v_quiz_results` cannot serve: it counts responses only and inner-joins `spot_quizzes` (`domains/assessment/api/Migrations/20261111130100_QuizTopicsCitext.cs:21-30`).
- `name` appended to `assessment.v_quizzes`, for the label.

## 4. How "extra student" is decided here

PHP's `isExtraStudent` (`studentlink.php:97-111`) needs all four of these to be true:

1. The token is above 0.
2. The trimmed email is blank, or equals `<token>@thestrongrope.com` ignoring case.
3. The trimmed `firebase_uid` is blank.
4. `lastlogin` is null.

`userByToken` adds a fifth condition: exactly one `users` row holds the token (`:528-539`).

| Fact | Lives here | Read through |
|---|---|---|
| token, email | `identity.users` | `identity.v_users.token`, `.email` |
| firebase_uid non-blank | `identity.users.firebase_uid` | `identity.v_users.has_firebase_link`. It is `firebase_uid is not null and <> ''`, which is not PHP's trim: a uid of spaces only differs. That is harmless |
| never signed in | `identity.users.lastlogin` | **missing**: add `has_signed_in` to `v_users` |
| one holder | `identity.users` | `count(*) ... limit 2` on `v_users`, as `MemberLookup.HoldersAsync` (`domains/classes/api/domain/MemberLookup.cs:45-48`) |
| gender (rules 7 and, in issue 170, the reach) | `membership.member_profiles.gender` (raw text) | `membership.v_members.gender`, mapped by classes' `EnrolmentRules.GenderOf` (`AdminMemberEnrol.cs:186`) |

- The predicate is one pure function in `classes/api/domain/` (for example `ExtraStudent.Is(token, email, hasFirebaseLink, hasSignedIn)`) with a unit test. The email comparison uses `PhpText.Trim` and is case-blind. The roster, the check and the re-check under the lock all call it.
- The roster flag does not apply the one-holder rule. PHP's roster does not either (`class_manage.php:169`, rows grouped by `users.id`).
- **Do not confuse it with `classes.classes.extra_students` / `v_classes.extra_students`.** That is a class's list of names typed onto the class, used by attendance rows with `extra_student = 1` (`domains/classes/api/Migrations/20261111170000_ClassViewExtraStudents.cs:8`). Those rows are never moved (LINK-R8).

## 5. What to reuse

| Need | Existing code here |
|---|---|
| Admin access log | `ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct)` calls `PlatformCommands.RecordAdminAccessAsync` (`domains/classes/api/domain/ClassGuards.cs:81-82`). Call it after the permission check and before any transaction, as `AdminMemberEnrol.cs:100` does |
| Hourly limit per user | `MemberRateLimit.Allow(bucket, caller.Token, 30, 3600)` (`shared/api/MemberRateLimit.cs:30`), as `AdminMemberEnrol.cs:101`. The text is `MemberLookup.Throttled` (PHP's text). **Both routes share one bucket, `student_link`**, as PHP does (`student_link.php:126, 155`). PHP keys it by user id and this repository by token: the same person either way |
| Audit entry | Insert into `classes.class_audit_log (class_id, action, details, performed_by)` as `ClassDeactivate.cs:141`. Use action `updated`, details `{"change":"student_linked","fromToken":..,"toToken":..}`, and the operator's token. One row per class id; PHP takes at most 200 (`studentlink.php:811-818`) |
| Search re-index after the commit | No per-change mechanism exists. The outbox event is the hand-off. The 10-minute reconcile drops `person:<extra>`, because the person is gone from `v_members` once the users row is deleted, and re-indexes the member's classes. LINK-R16 holds within 10 minutes, not at once. The test restarts the workers container, as `tools/contract-edge.sh` does |
| Row locks of two members | Advisory 7200001 per token, ascending (`AdminMemberEnrol.cs:167-168`), then command 1, `for update` on both users rows. Precedents for `for update` in a slice: `RegistrationReject.cs:94`, `ProfileUpdate.cs:126` |
| 404, 409 and 422 with `code` | `MemberLookup.Refusal(status, detail, code)` writes `{"detail","code"}` through `ClassesJson.Answers.MemberLookupCoded` (`MemberLookup.cs:20, 37-38`). `member_not_found` needs `Refusal(404, MemberLookup.NotFound, "member_not_found")`. The existing `NotFoundAnswer()` has no code. `records_changed` needs a new answer record `{detail, code, preview}`, registered in `ClassesJson` |
| The member card in the preview | `GET /admin/members/{token}` builds it inside its slice (`domains/classes/api/features/admin-member-get/AdminMemberGet.cs:29, 106-117`, reads from `MemberLookup`). The card builder moves to `domain/` on its second user (rule 6). PHP: `api_member_enrol_view(memberCard(...))` (`student_link.php:68`) |
| Path token parsing | `MemberLookup.TokenOf` (PHP `api_member_enrol_token`) |
| The 403 | `Refusals.NotPermitted()`: PHP's `api_require` text, no code |
| The permission check, reach-ready | `permissions.CanAsync(caller, "students:link", AccessTarget.None)` for the gate. Then `permissions.ReachAsync(caller, "students:link")` (PHP `managedReach`, `php:web/models/permissions.php:219-229`) into a `LinkReach`. Issue 169 builds only `all`; anything else answers 403 code `forbidden` (`student_link.php:96-97`) |

## 6. The permission `students:link:all`

Follow `domains/access/api/Migrations/20261130170850_SearchReportPermission.cs` exactly:

- **A migration in access** (`dotnet ef migrations add StudentsLinkPermission --context AccessContext ...`, from the root `CLAUDE.md`). It inserts `access.permissions ('students:link:all', 'Link an extra student to an existing member, moving their class records')` and `access.role_permissions (1, 'students:link:all')`. That is PHP's description and its role-1 grant (`2026_11_20_students_link_permission.sql:16-18`, `..._role_grant.sql:17-20`). Down deletes both.
- **Not grantable.** Add it to `GrantRules` (`domains/access/api/domain/GrantRules.cs:19`, with a case in `GrantRules.Tests.cs:46`). PHP keeps it off the grant screen (`php:web/models/permissiongrants.php:39`).
- **Catalog tests:**
  - `db/tests/AccessTests.cs:49-51`: 103 becomes 104, and the test is renamed.
  - `[TestCase(1, 39)]` becomes 40 (`:56`).
  - Check `PermissionsSnapshot.AdminModulePermissions`: PHP's `navigation.manage` decides whether the link counts as an admin module.
- **Super admin Hurl.** In `domains/access/spec/tests/me-permissions-superadmin-new-api.hurl`, the count goes from 60 to 61, and `students:link:all` sorts between `students:enrol:all` and `students:transfer:all`, so the indexes from 53 on shift. `me-permissions-superadmin-php-only.hurl` (count 59) must match what the PHP parity stack really holds. **Check it on the stack first** (risk 5).
- **Issue 170** adds `students:link:gender` (roles 3, 4) and `students:link:assigned` (role 5), as `2026_11_25_*` and `2026_11_28_*`. Issue 169 does not add them: a held scope it does not honour would be a cross-gender hole. PHP's own migration says so (`2026_11_25_students_link_gender_permissions.sql:5-9`).
- **The route catalog:** two rows in `docs/specs/initial-build/operations.csv` (classes, create). The gateway (`hosts/gateway/default.conf`) sends `/admin/extra-students/` to the side under test.

## 7. Pull requests

| PR | Holds | Proves |
|---|---|---|
| 1. Permission and retired numbers | The access migration, `GrantRules`, catalog tests and Hurl (section 6). `identity.retired_tokens` with `v_retired_tokens`. `TokenAllocation` reads `max` over users and retired tokens. `v_users.has_signed_in` | LINK-Q2 (as far as the gap in risk 5 allows). A retired number is never issued again: a db test that retires the highest number and creates a member. Nothing else can use the new tables yet |
| 2. The missing counterparts and the blocker views | `classes.class_events` and `class_events_registration`, `membership.students`, `assessment.quiz_registrations` and `quiz_responses`, with PHP's columns and synthetic fixtures. The six `v_link_blockers` views. `assessment.v_quiz_takings`, and `v_quizzes.name` | Each table and view exists, has the limited role's rights, and returns a row in a db test (rule 6: a converted query must return a row) |
| 3. Read side | `GET /admin/extra-students/{t}/link/{m}`: the checks of section 0, the conflicts, the card. `extraStudent` on every roster answer, and `can.link` on the manage payload. Unit tests of the predicate and of the conflict listing | LINK-R1 to R6, R10 (the 500 cap), R12, R17, R18 on the preview. Hurl for each refusal with its code |
| 4. The move | `POST` with the seven commands, the lock order, audit, event and rollback. A db test injects a failure at the last command and finds both people unchanged. The quiz import maps retired numbers, for the downloaded participants AND `excluded_tokens`, as PHP does (`quizadmin.php:1296-1330`) | LINK-R7 to R11, R13, R14 (import), R15, R18 on the link |
| 5. Contract and parity | Hurl files run on the new API and on PHP from the tsr-account checkout, with the same synthetic fixtures on both sides. A comparison script lists what each person holds after the link, on both sides. The search check after a worker restart | LINK-Q1, R16, and the order of refusals across preview and link |

PR 2 must merge before PR 3: the preview's `unmovable_records` check reads those tables. PRs 3 and 4 could be one PR if review size allows. PR 4 is expected to be the largest.

**The claim (issue 1136) hooks in at three PHP points:**

- `useClaim` runs first under the lock, before the checks (`studentlink.php:234-237`).
- The member's gender must be known for a claim (`:243-245`).
- `closeClaims` runs after the audit when no claim code is given (`:268-270`). Issue 169 notes it as missing.

`claimAccess`, `mayAcceptClaim` and `claimView` reuse `check`, `isExtraStudent` and `extraClasses` (`:387-433`). Keep those as functions in `classes/api/domain/` so the claim slices can call them.

**Issue 170 hooks in at two points:**

- `LinkReach` gains the `gender` and `assigned` branches (`studentlink.php:346-380`).
- The check gains `extraOutsideReach` at status 1 and `memberOutsideReach` at status 4 (`:452-478`). `mayLinkIn` replaces the super-admin-only `can.link` (`:436-449`).

Nothing else changes.

## 8. Risks, and PHP behaviour that parity would copy

### Risks

1. **One PHP delete is three here, inside the widest transaction yet.** `users` becomes `identity.users`, `membership.member_profiles` and `access.user_roles`. Missing one leaves orphan rows. The move spans five owners and seven commands. A db test must assert that no row of the old user id or token remains in any table in section 1.
2. **Retired numbers.** Until `TokenAllocation` reads `retired_tokens`, linking the highest-numbered extra student lets that number be issued again to a new member. The quiz import would then credit the wrong person. Land it in PR 1, before any link exists.
3. **Empty counterparts on real data.** The five tables left behind exist only once PR 2 lands. They hold real rows only after the separate load of real data copies them. Until then, `unmovable_records` checks nothing for them, and a link would delete an extra student whose PHP-side records still point at its number. The key of `quiz_registrations.userid` is unverified: check it against the data before trusting the by-id check.
4. **Search freshness.** PHP queues a touch. Here the person stays findable for up to 10 minutes. LINK-R16 says "SHALL bring search up to date" without a time: confirm with the owner that "within one reconcile" is acceptable.
5. **LINK-Q2 is already unequal.** This side has `search-report:read:all`, which PHP lacks. PHP has added `desktop-app:read:all` (`php:migrations/2026_11_29_desktop_app_permission.sql`) and the two narrower link permissions. Whether the parity stack's PHP database has these depends on which migrations it ran. Settle the expected lists before editing the Hurl files.
6. **Concurrency.** PHP locks only the two `users` rows. A teacher recording attendance for the extra student between the conflict read and the move can add a row the resolutions did not see: there is no unique key on (session_id, token), so the member would end up with two rows. The advisory lock 7200001 does not cover conduction either. Parity copies the race.

### PHP behaviour that looks like a bug (parity copies it; list each in the capability document)

1. **A duplicate resolution answers 409 `records_changed`, not 422.** `resolvesExactly` compares sorted lists, so `[a, a]` against `[a]` fails as "changed" (`studentlink.php:613-620`).
2. **A non-numeric member path answers 422 `member_is_guest`**, because `api_member_enrol_token` turns it into 0 (`member_enrol.php:51-54`, `studentlink.php:508-509`).
3. **The roster can flag `extraStudent: true` for a person whose number is shared.** The preview then answers `not_extra_student`. The roster has no one-holder rule; the check does (`class_manage.php:169` against `studentlink.php:528-539`).
4. **Preview and link share one bucket of 30.** A careful operator previews before each link, so the real limit is about 15 links an hour (`student_link.php:126, 155`).
5. **The `other_gender` check counts removed enrolments** (`studentlink.php:578-582`). This is intended by LINK-R5 ("ever been in"). The audit's class list is also capped at 200 and the preview's class list at 50, both silently (`:795, 814`).
6. **An event conflict deletes only the loser's live rows** (`filter deleted_at is null`, `:304-308`). The loser's deleted rows are then moved, so the member can hold a deleted row and a live row for the same event. This is harmless, but visible.
7. **The resolutions check is split.** The route checks the shape before the log and the limit; the model checks the 500 cap and unknown kinds after them (`student_link.php:153-155` against `studentlink.php:159`). So an over-long list counts against the limit, but a malformed one does not.
8. **`member_not_found` also hides "this number is an old one"** (`studentlink.php:512`). An operator who types an extra student's old number after a link gets "No registered member has this token". This is by design, but it is easy to misread in support.
