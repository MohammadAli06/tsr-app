Plan for issue #169, part 4 of 5 (design: docs/specs/extra-student-link/design-notes.md).

# The move: `POST /admin/extra-students/{token}/link/{member_token}`

This part adds the link: one transaction that deletes the losing side of each conflict, moves the extra student's records to the member, deletes the extra student's notifications and account, and keeps the old number as a pointer. It also makes the quiz sheet import read an old number as the member's. It builds on part 3 (the reach, the check, the conflicts, the preview, `MemberLookup`) and reaches `develop` together with it.

## Approach

The slice is `classes`' (design note section 2). Classes writes its own tables. Every other write is a published command of its owner, run on the classes transaction (`DbTx`).

### 1. Files

| File | Holds |
|---|---|
| `domains/classes/api/features/admin-extra-student-link/AdminExtraStudentLink.cs` | The slice, `AdminExtraStudentLinkSlice`, `MapAdminExtraStudentLink`: the guards, the transaction, classes' own deletes, moves and audit rows, the event. |
| `domains/classes/api/domain/LinkResolutions.cs` | Reading the resolutions as PHP does, and comparing them with the conflicts. |
| `domains/identity/api/IdentityCommands.cs` | Commands 1 and 2. |
| `domains/membership/api/MembershipCommands.cs` | Commands 3 and 4. |
| `domains/assessment/api/AssessmentCommands.cs` (new, `public static class`) | Command 5. |
| `domains/notifications/api/NotificationsCommands.cs` | Command 6. |
| `domains/access/api/AccessCommands.cs` (new, `public static class`; access's first command) | Command 7. |
| `domains/assessment/api/domain/LinkedTokens.cs` | The quiz import's mapping of old numbers (section 6). |
| `hosts/api/tests/PublicSurfaceTests.cs` | Add `AccessCommands` to access, `AssessmentCommands` to assessment. |
| `domains/classes/api/ClassesJson.cs` | Register four records: `Linked` and `LinkRefusedWithPreview` (answers, through `ClassesJson.Answers`), `LinkAudit` (the audit details) and `StudentLinked` (the event), both through `ClassesJson.Default`. |

### 2. The published commands

All take the caller's `DbTx` and plain values (`PublishedCommandTests`). Each checks its input with `ArgumentNullException.ThrowIfNull(tx)` and `ThrowIfNegativeOrZero` on tokens and ids. The only caller is the link slice.

| # | Command (owner) | Signature | What it does |
|---|---|---|---|
| 1 | `IdentityCommands.LockUsersAsync` (identity) | `Task LockUsersAsync(DbTx tx, IReadOnlyList<int> userIds, CancellationToken ct)` | For each id in ascending order, one statement: `select id as "Value" from identity.users where id = {id} for update`. This is PHP's `UPDATE users SET roleid = roleid WHERE id = ?`, lowest id first (`studentlink.php:230-233`). It also holds off a sign-in that would set `lastlogin`. |
| 2 | `IdentityCommands.RetireMemberAsync` (identity) | `Task RetireMemberAsync(DbTx tx, int userId, int oldToken, int memberToken, int linkedBy, CancellationToken ct)` | `delete from identity.users where id = {userId} and token = {oldToken}`. If no row was deleted, it throws `InvalidOperationException` (the check under the lock said the row exists). Then `insert into identity.token_aliases (old_token, member_token, linked_by) values ({oldToken}, {memberToken}, {linkedBy})`; `linked_at` takes its default `now()`. PHP `:264-266`. |
| 3 | `MembershipCommands.MoveRegistrationsAsync` (membership) | `Task MoveRegistrationsAsync(DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromClassIds, IReadOnlyCollection<int> dropToClassIds, CancellationToken ct)` | `delete from membership.class_registrations where token = {fromToken} and for_classid = any({dropFrom})`; the same for `toToken` and `dropTo`; then `update membership.class_registrations set token = {toToken} where token = {fromToken}`. |
| 4 | `MembershipCommands.RemoveProfileAsync` (membership) | `Task RemoveProfileAsync(DbTx tx, int userId, CancellationToken ct)` | `delete from membership.member_profiles where user_id = {userId}` (the profile columns of PHP's `users` row). |
| 5 | `AssessmentCommands.MoveQuizRecordsAsync` (assessment) | `Task MoveQuizRecordsAsync(DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromQuizIds, IReadOnlyCollection<int> dropToQuizIds, CancellationToken ct)` | Deletes from `spot_quiz_submissions` and then `spot_quiz_responses`, `where token = {fromToken} and spot_quiz_id = any({dropFrom})`; the same for `toToken`. Then `update ... set token = {toToken} where token = {fromToken}` on submissions, then responses. Takes no `QuizLock`, as PHP takes none (`:296-302`). |
| 6 | `NotificationsCommands.DeleteInboxAsync` (notifications) | `Task<int> DeleteInboxAsync(DbTx tx, int token, CancellationToken ct)` | `delete from notifications.user_notifications where user_token = {token}`; returns the count (PHP `:263`). |
| 7 | `AccessCommands.RemoveRoleAsync` (access) | `Task RemoveRoleAsync(DbTx tx, int userId, CancellationToken ct)` | `delete from access.user_roles where user_id = {userId}`: what PHP's `users` delete did to `roleid`. |

No `Permissions.Forget` call is needed: `Permissions` is scoped per request, and the removed person is never the caller.

### 3. Reading the resolutions (`LinkResolutions.cs`)

```csharp
internal sealed record Resolution(string Kind, long ItemId, bool KeepMember);
public static bool TryRead(JsonBody body, out List<Resolution> resolutions)   // the route's shape check
public static bool WithinModel(IReadOnlyList<Resolution> resolutions)          // the model's check
public static bool ResolvesExactly(IReadOnlyList<LinkConflicts.LinkConflict> conflicts, IReadOnlyList<Resolution> resolutions)
```

`TryRead` follows `api_student_link_resolutions` (`student_link.php:75-90`):

- A missing or null `resolutions` is an empty list.
- A JSON array is a list. A JSON object is a list only when its keys are exactly `"0"`, `"1"`, ... in order (PHP `array_is_list`), so `{}` is an empty list. Anything else fails.
- Each item must be an object (or a list-shaped array whose `kind`, `itemId` and `keep` are then missing, so it fails), with `kind` a JSON string, `itemId` a whole JSON integer (`PhpValue.IsInt`: not `5.0`, not `"5"`), and `keep` exactly `"member"` or `"extra"`.

`WithinModel` (`assertValidResolutions`, `studentlink.php:595-610`): at most 500, and every `kind` is one of the five kinds.

`ResolvesExactly` (`:613-620`): sort `kind + ":" + itemId` of each list with ordinal order, and compare. A duplicate resolution fails, so it answers `records_changed`, as PHP.

### 4. The link slice

Parameters: `string token, string member_token, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct`.

**The order of the link** (`student_link.php:150-177`, then the model). The first that fails is the answer.

1. No caller: 401.
2. `CanAsync(caller, "students:link", AccessTarget.None)` is false (PHP `api_require`, any reach): 403 `Refusals.NotPermitted()`, no code. The body is not read.
3. `RequestBodies.ReadAsync`: 413 `Request body too large`, or 422 `Invalid JSON body` (PHP `api_body`).
4. `LinkResolutions.TryRead` fails: 422 `{"detail":"resolutions must be a list of kind, itemId and keep","code":"invalid_resolutions"}`. Nothing is logged and the limit is not used.
5. `ClassGuards.LogAdminAccessAsync`.
6. `limit.Allow("student_link", caller.Token, 30, 3600)`: 429 `MemberLookup.Throttled`, no code. This is the preview's bucket.
7. `LinkReaches.OfAsync` is null: 403 `{"detail":"You do not have permission to do that","code":"forbidden"}` (PHP `link` returns `forbidden` before it checks the resolutions, `studentlink.php:155-158`). Until issue 170 this is the answer for roles 3, 4 and 5 (part 3, section 2).
8. `WithinModel` fails: the same 422 `invalid_resolutions`. It has been logged and counted.
9. Before the transaction, read the ids of both people: `select id as "Value" from identity.v_users where token in ({extraToken}, {memberToken}) order by id limit 10` (PHP `userIds`).
10. The transaction (section 5). A refusal from it is `StudentLink.Refusal(status, isLink: true)`: `not_extra_student` is 409 here.
11. A `DbException` or `InvalidOperationException` anywhere in steps 9 and 10: log `student_link.failed` (exception type only), 500 `Nothing was changed`. The transaction was not committed, so nothing changed.
12. Success: 200 `{"linked": true, "memberToken": <TokenOf(member_token)>, "classIds": [...]}` (record `Linked(bool Linked, int MemberToken, IReadOnlyList<int> ClassIds)`, registered in `ClassesJson`). Then log `student_link.linked classCount={n}` (PHP `:331`; no name, email or number).

`records_changed` is 409 `{"detail":"The records changed. Check the new list and choose again.","code":"records_changed","preview":<the preview>}`. Record `LinkRefusedWithPreview(string Detail, string Code, LinkPreview.Preview Preview)`, registered in `ClassesJson`. The preview is built inside the transaction with part 3's `LinkPreview.BuildAsync`.

### 5. The transaction, in order (`studentlink.php:221-273`)

`await using var tx = await source.BeginAsync(ct);` Every early return disposes it without a commit, which rolls back.

1. `set local lock_timeout = '5s'`.
2. **Advisory lock** `select pg_advisory_xact_lock(7200001, {token})`, the two-key form enrolment uses (`AdminMemberEnrol.cs:168`), once for each distinct token above 0, lowest first. This is the lock of `POST /admin/members/{token}/enrolments`, so a link and an enrolment by number of either person run one after the other. PHP ties the link's lock to `enrolLocked` (`:230`).
3. **Command 1**, `IdentityCommands.LockUsersAsync(tx, ids)`, with the ids of section 4, step 9.
4. *Issue 1136 hooks in here: `useClaim`, before the checks (`:234-237`).*
5. `StudentLink.CheckAsync`, again. Not `Ok`: return the refusal.
6. `LinkConflicts.ReadAsync`, again. Null: `too_many_conflicts`.
7. `ResolvesExactly` fails: `records_changed` with the fresh preview.
8. **The class ids** the extra student was ever in, before anything changes: `select distinct class_id as "Value" from classes.class_students where token_no = {extra} and class_id is not null order by class_id limit 200` (`:811-818`).
9. **The losing side of each conflict**, in the order of the resolutions. The loser is the extra student when `keep` is `member`, else the member. For classes' kinds:
   - membership: `delete from classes.class_students where token_no = {loser} and class_id = {item}`
   - attendance: `delete from classes.class_attendance where token = {loser} and session_id = {item} and extra_student = 0`
   - event: `delete from classes.class_events_registration where token = {loser} and class_event_id = {item} and deleted_at is null`
   - registration and quiz: collect the item ids into the "drop from" and "drop to" lists for commands 3 and 5.
10. **Classes' moves**, in PHP's `MOVES` order:
    - `update classes.class_students set token_no = {member} where token_no = {extra}`
    - `update classes.class_attendance set token = {member} where token = {extra} and extra_student = 0`
    - `update classes.class_events_registration set token = {member} where token = {extra}` (deleted rows too)
    - `update classes.student_transfers set token_no = {member} where token_no = {extra}`
11. **Command 3**, then **command 5**.
12. **Command 6**: the extra student's notifications.
13. **Command 4**, then **command 7**, then **command 2**. Command 2 is the last published command; the rollback test injects its failure there.
14. **The audit rows**, one per class id of step 8: `insert into classes.class_audit_log (class_id, action, details, performed_by) values ({classId}, 'updated', {details}::jsonb, {operatorToken})`, with `details` = `{"change":"student_linked","fromToken":<extra>,"toToken":<member>}`, serialized from a record (`LinkAudit(string Change, int FromToken, int ToToken)`) through `ClassesJson.Default` (PHP `:311-323`). Follow `ClassDeactivate.cs:141` for the parameter.
15. *Issue 1136 hooks in here: `closeClaims` when no claim code was given (`:268-270`).*
16. **The event** `classes.student_linked` {fromToken, toToken, classIds, linkedBy} through `Outbox.WriteAsync(tx, ..., ClassesJson.Default.StudentLinked, clock, ct)`.
17. `tx.CommitAsync(ct)`.

**What is left alone** (design note section 1): name-list attendance rows (`extra_student = 1`), the actor columns (`added_by`, `removed_by`, `transferred_by`, `modified_by`, `performed_by`), `class_sessions.teacher`, `teachers_history`, `admin_access_log`. An extra student never signed in, so it never acted.

**Search after the commit.** Nothing is sent to search. The feed is a full reconcile every 10 minutes with no per-change queue, by the owner's earlier decision (`domains/search/CLAUDE.md`, "The feed"). No code can ask it for an earlier run. After a link:

- The extra student leaves the results at once: `SearchEngine` re-checks every person hit against `membership.v_members`, and the row is gone.
- The member's new classes appear in the index within one reconcile (10 minutes).
- The event `classes.student_linked` is this side's hand-off, not PHP's. It has no consumer yet.

See "Deliberate differences" 1.

### 6. The quiz sheet import reads an old number as the member's (`quizadmin.php:1271-1330`)

`domains/assessment/api/domain/LinkedTokens.cs`:

```csharp
public const int Chunk = 500;   // PHP TOKEN_CHUNK and MAX_TOKENS
public static async Task<IReadOnlyDictionary<int, int>> ResolveAsync(DbTx tx, IReadOnlyCollection<int> tokens, CancellationToken ct)
public static void WithLinkedTokens(JsonObject participantsDocument, IReadOnlyDictionary<int, int> resolved)   // changes the document in place
public static QuizSettings WithLinkedExcludedTokens(QuizSettings settings, IReadOnlyDictionary<int, int> resolved)
```

- **`ResolveAsync`** works in chunks of 500 distinct tokens: `select old_token as "Old", member_token as "Member" from identity.v_token_aliases where old_token = any({chunk})`. A token without an alias maps to itself.
- **The participants** (PHP `withLinkedTokens`). In `AdminQuizDownload`, build the document with `ParticipantsDocument` as today, collect its tokens, call `ResolveAsync`, then `WithLinkedTokens(document, resolved)`, then `QuizStateStore.SaveAsync(tx, QuizStateStore.Participants, document, ...)`.
  - Each row's `token` text is read with `PhpValue.IntOfText`, as PHP's `intval`.
  - A row whose number maps to another number gets its `token` node replaced by `JsonValue.Create(memberToken)`: a JSON integer, as PHP writes `$live`.
  - Every other row stays exactly as downloaded (text). `Submission` does not change.
  - `FeasibilityAsync` re-reads the saved document, and `ParticipantsOf` reads both forms (`QuizOverview.Text` turns a number into its text). So mapping before the save is enough, as on PHP.
- **The excluded tokens** (PHP `withLinkedExcludedTokens`). In `QuizAdmin.FeasibilityAsync`, before `QuizEligibility.Compute`. That covers the download, `GET /admin/quiz` and the draws, which are all of PHP's `feasibility()` callers.
  - `excluded_tokens` is replaced in a deep clone of the settings by the mapped numbers, distinct, in first-seen order, joined with `;`.
  - The stored settings are not changed.
  - `QuizEligibility.CanTakePart` (quiz info) stays unmapped, as PHP's `canTakePart` (`:1353`).
- **Dependencies.** Assessment already reads `identity.v_users`, so reading `v_token_aliases` adds no dependency.

## Data and migrations

None. Every table and view exists (parts 1 and 2). The limited role already holds `DELETE` on every table of each schema (`shared/api/DomainContexts.cs`), so no grant is needed for the first delete of `identity.users`, `member_profiles` and `user_roles`.

## API changes

- **`operations.csv`**: `POST,/admin/extra-students/{token}/link/{member_token},classes,create,built`, after the GET row.
- **`hosts/gateway/default.conf`**: no change. Part 3's block serves both methods.
- **`domains/classes/spec/api.yaml`**: the `post` with body `{resolutions: [{kind, itemId, keep}]}`. Answers: 200 `{linked, memberToken, classIds}`, 401, 403, 404, 409 (`not_extra_student`, and `records_changed` with `preview`), 413, 422, 429, 500.
- **`ClassesModule.Dependencies`** gains `"assessment"`, and `Tsr.Classes.Api.csproj` gains its project reference. Assessment depends on access, notifications and platform only, so there is no cycle.
- **Documents (same PR):**
  - `domains/classes/CLAUDE.md`: 98 operations; the event `classes.student_linked`; the commands used (all seven); advisory lock 7200001 is also used by the link; the dependency.
  - `domains/identity/CLAUDE.md`, `membership`, `assessment`, `notifications` and `access`: each command and its caller. In identity, note that `users` rows are deleted by the link.
  - `domains/assessment/CLAUDE.md`: `v_token_aliases` is read by the import.
  - `domains/classes/capabilities/extra-student-link.md`: rewritten for the link.
  - `domains/search/CLAUDE.md`: one line saying the link sends nothing to search.

## Decisions taken as PHP

| # | Decision | PHP source |
|---|---|---|
| D1 | The order: permission, body shape, log, limit, model checks (500 and kinds), then under the lock the check, the conflicts and the resolutions. `not_extra_student` is 409. | `student_link.php:150-177`; `studentlink.php:147-273` |
| D2 | A bad shape is not logged and not counted. Over 500 resolutions or an unknown kind is logged and counted. Both are 422 `invalid_resolutions`. | `student_link.php:153-155, 166-167` (design note quirk 7) |
| D3 | A duplicate resolution answers 409 `records_changed`. | `:613-620` (quirk 1) |
| D4 | One bucket, `student_link`, 30 an hour, for preview and link together. | `student_link.php:126, 155` (quirk 4) |
| D5 | The lock order: `pg_advisory_xact_lock(7200001, token)` on both numbers, lowest first (the enrolment's lock here), then both users' rows, lowest id first, one statement each. | `:230-233` |
| D11 | An empty reach is 403 code `forbidden`, after the log and the limit and before the 500 and kind checks. | `student_link.php:96-97`; `studentlink.php:155-159` |
| D6 | An event conflict deletes the loser's live rows only. The loser's deleted rows are then moved. | `:304-308` (quirk 6) |
| D7 | The audit list holds at most 200 classes, the ones ever enrolled, read before the move; action `updated`, PHP's details. | `:254, 311-323, 811-818` |
| D8 | The answer's `memberToken` is the path's number, parsed as PHP. | `student_link.php:157, 176` |
| D9 | The import maps the downloaded tokens and `excluded_tokens`, not the quiz-info check. A mapped token is written as a JSON integer. | `quizadmin.php:1074, 1156, 1296-1328, 1353` |
| D10 | An old number is honoured only by the import; everywhere else it is "not found". | issue 169 decision; `:512` |

## Deliberate differences from PHP

1. **Search freshness (LINK-R16).** PHP touches its search outbox for both people after the commit (`studentlink.php:326-332`). Here nothing is sent. This rests on the owner's earlier decision that the search feed is a full reconcile every 10 minutes with no per-change queue (`domains/search/CLAUDE.md`, "The feed"). The extra student leaves the results at once; the member's new classes appear within one reconcile (10 minutes). The event `classes.student_linked` is this side's hand-off, not PHP's, and has no consumer yet. Recorded in the capability document; part 5 checks the end state after a worker restart.
2. **One PHP delete is three deletes here.** `users`, `member_profiles` and `user_roles` (commands 2, 4 and 7), in the same transaction. The end state is the same.
3. **Claims** (issue 1136) are not built. On PHP every admin link also closes open claims for the extra student. The two hook points are marked in section 5.
4. **The reach** of `students:link:gender` and `students:link:assigned` is empty until issue 170 (part 3, difference 1). Roles 3, 4 and 5 get PHP's `forbidden` answer, after the log and the limit.

## Risks and rollback

- **The widest transaction yet**: five owners, seven commands. A forgotten table leaves orphan rows. TC-LINK-R7-02 lists every table of design note section 1 and fails on any row left behind.
- **Concurrency PHP also has** (design note risk 6): attendance recorded for the extra student between the conflict read and the move can give the member two rows for one session. The advisory lock does not cover conduction. Parity copies it.
- **Empty counterparts on a real database** (part 2 risk): until the data load copies `students`, `quiz_registrations` and `quiz_responses`, `unmovable_records` cannot see them. Do not link on a database loaded before part 2.
- **A link cannot be undone**, here or on PHP. Rolling back the code leaves links already made in place. Their `token_aliases` rows and audit rows say what was done.
- **Rollback.** Revert the commit. No migration to undo.

## Verification plan

**Proves:** LINK-R7, R8, R9, R10 (the resolutions), R11, R13, R14 (pointer, no reissue after a link, the import), R15, R18 (link and preview share the limit). It also proves R1 and R2 for the link, and R16 for what this API controls: the source and the query-time re-check.
**Prepares:** R16 end to end with Elasticsearch, LINK-Q1 and the cross-route order (part 5).

Database tests use `TestApi` in process, as the limited role, with members 9165xx and classes, sessions, events and quizzes 9165xx. "Both people unchanged" means a snapshot of every row, in every table of design note section 1, that holds either token or either user id, compared before and after.

| Case | Covers | Method and where | Given / When / Then | Result |
|---|---|---|---|---|
| TC-LINK-R10-02 | R10 | Unit: `domains/classes/api/domain/LinkResolutions.Tests.cs` `TryRead_accepts_what_PHP_accepts` (TestCases) | Bodies `{}`, `{"resolutions":null}`, `[]`, `{}` as the value, `{"0":{...},"1":{...}}` accepted; `"x"`, `{"a":{...}}`, `[["membership",1,"member"]]`, `kind` 1, `itemId` `"5"` and `5.0`, `keep` `"both"` refused. | [x] |
| TC-LINK-R9-01 | R9 | Unit: `LinkResolutions.Tests.cs` `ResolvesExactly_needs_each_conflict_once` | Same set in another order: true. One missing, one extra, one duplicated: false. | [x] |
| TC-LINK-R1-04 | R1 | `db/tests/LinkMoveTests.cs` `The_link_refuses_callers_without_the_permission_before_reading_the_body` (TestCases: anonymous 401; role 0 403 with no code) | Given a valid pair and the body `not json`, and a fresh factory. When each caller posts. Then 401 or the plain 403 (not 422), no admin log row, the bucket unused, both people unchanged. | [x] |
| TC-LINK-R1-05 | R1 | `LinkMoveTests` `A_holder_of_the_gender_or_assigned_reach_is_logged_counted_and_refused_as_forbidden_before_the_model_checks` (TestCases: roles 3, 4, 5) | Given a valid pair in a class they manage, a body of 501 well-formed resolutions, and a fresh factory. When each caller posts. Then 403 `{"detail":"You do not have permission to do that","code":"forbidden"}` (not 422), one admin log row, `TrackedMembers` is 1, both people unchanged. | [x] |
| TC-LINK-R7-01 | R7 | `LinkMoveTests` `A_link_keeps_the_chosen_side_and_moves_everything_else` | Given extra 916501 and member 916502 with one conflict of each kind (keep member for membership, attendance and quiz; keep extra for registration and event), plus non-conflicting rows of each MOVES table, a deleted event row and a transfer for the extra. When the super admin posts the five resolutions. Then 200 `{"linked":true,"memberToken":916502,"classIds":[...]}`; the kept side's rows are the member's, the losing side's are gone, and every other row now holds 916502. | [x] |
| TC-LINK-R7-02 | R7, R8 | `LinkMoveTests` `No_row_of_the_old_number_or_id_is_left` | After TC-LINK-R7-01's link. When every table of design note section 1 is searched for 916501 or the extra's user id. Then none is found, except: `token_aliases.old_token`, the audit details, and the name-list attendance row (`extra_student = 1`). `identity.users`, `member_profiles` and `user_roles` (the extra was given role 7) have no row of the extra student. | [x] |
| TC-LINK-R8-01 | R8 | `LinkMoveTests` `The_inbox_goes_and_name_list_rows_stay` | Given two `user_notifications` of 916501 and a name-list attendance row holding 916501 with `extra_student = 1`. When linked. Then no notification of 916501 remains, and the name-list row is unchanged. | [x] |
| TC-LINK-R9-02 | R9 | `LinkMoveTests` `Choices_that_do_not_name_the_conflicts_answer_records_changed_with_the_preview` (TestCases: one missing, one extra, a duplicate) | Given two conflicts. When posted. Then 409 `records_changed` with its text, `preview` equals the GET preview's body, and both people unchanged. | [x] |
| TC-LINK-R10-03 | R10, R18 | `LinkMoveTests` `Over_500_choices_or_an_unknown_kind_are_422_after_the_log_and_a_bad_shape_before_it` | 501 resolutions, and kind `foo`: 422 `invalid_resolutions`, one admin log row each, each counted. `{"resolutions":"x"}`: 422, no log row, not counted. Both people unchanged. | [x] |
| TC-LINK-R10-04 | R10 | `LinkMoveTests` `More_than_500_conflicts_refuse_the_link` | Given 501 conflicts and 500 well-formed resolutions. When posted. Then 422 `too_many_conflicts`, unchanged. | [x] |
| TC-LINK-R11-01 | R11, R2 | `LinkMoveTests` `An_extra_student_who_became_real_is_409_not_extra_student` (TestCases: `lastlogin` set, a real email, a Firebase uid) | Given a preview answered 200, then the change. When posted with that preview's resolutions. Then 409 `not_extra_student`, unchanged. | [x] |
| TC-LINK-R2-04 | R2, R4, R5, R12 | `LinkMoveTests` `The_link_answers_each_check_refusal_as_PHP` (one TestCase per status) | Given part 3's refusal pairs. When posted. Then the same status and code as the preview, except `not_extra_student` is 409; unchanged. | [x] |
| TC-LINK-R13-01 | R13 | `LinkMoveTests` `A_failure_at_the_last_command_leaves_both_people_as_they_were` (TestCases: a trigger raising on insert into `identity.token_aliases`; and on insert into `platform.outbox`, the last write) | Given TC-LINK-R7-01's pair and a failing trigger. When posted. Then 500 `Nothing was changed`, the snapshot of both people equals the one before, and no alias, audit row or event exists. TearDown drops the trigger. | [x] |
| TC-LINK-R13-02 | R13 | `LinkMoveTests` `Two_links_of_one_extra_student_at_once_link_once` | Given one extra student and two members. When both links are posted at the same time. Then one is 200, the other is 409 `not_extra_student`, and the extra student's records are all with the first member. | [x] |
| TC-LINK-R13-03 | R13 (regression) | `LinkMoveTests` `The_link_runs_on_a_pool_of_one` | Given a data source with one connection. When a link with conflicts is posted. Then 200. | [x] |
| TC-LINK-R14-01 | R14 | `LinkMoveTests` `The_old_number_points_to_the_member_and_is_found_nowhere_else` | After a link by the synthetic super admin 900003. Then `token_aliases` has (916501, 916502, 900003, a time); `GET /admin/members/916501` is 404; a preview with 916501 as extra is 404 `not_extra_student`. Then a real member's `users` row holding 916501 is inserted, so the number is found as a person: a preview with 916501 as member is still 404 `member_not_found`, from the alias check alone (`studentlink.php:512`). | [x] |
| TC-LINK-R14-02 | R14 | `LinkMoveTests` `A_linked_highest_number_is_never_issued_again` | Given H = the maximum token over `identity.users` and `identity.token_aliases`, read at run time, and an extra student given token H+1 (so it is the highest whatever other tests hold). When linked, then `IdentityCommands.CreateMemberAsync` runs in a new transaction. Then the new token is above H+1, and no `users` row holds H+1. The test's member and alias are deleted in TearDown. | [x] |
| TC-LINK-R14-03 | R14 | Unit: `domains/assessment/api/domain/LinkedTokens.Tests.cs` `Mapped_tokens_become_the_members_as_numbers_and_the_rest_stay_as_downloaded` | Given a participants `JsonObject` with day rows `"916501"`, `" 900200"` and `"abc"`, and 916501 mapped to 916502. When `WithLinkedTokens` runs. Then the first row's `token` is the JSON number 916502, and the other two are unchanged text. `excluded_tokens` `"916501;916502;7"` becomes `"916502;7"`. | [x] |
| TC-LINK-R14-04 | R14 | `db/tests/LinkImportTests.cs` `A_sheet_row_with_an_old_number_counts_for_the_member_and_an_old_winner_is_still_excluded` (fake `ISheets`, as `TestSheetsQuizTests`) | Given an alias (916501, 916502), a sheet row for 916501, and settings excluding 916503 aliased to 916504. When `POST /admin/quiz/download` runs. Then the participants document holds 916502; the feasibility excludes 916504; `GET /quiz/info` for 916504 still says `can_take_part` true (PHP leaves it unmapped). | [x] |
| TC-LINK-R15-01 | R15 | `LinkMoveTests` `One_audit_row_per_class_ever_attended` | Given the extra student in A now, B removed, and a row with a null class. When linked by 900003. Then exactly two `class_audit_log` rows (A and B), action `updated`, details `{"change":"student_linked","fromToken":916501,"toToken":916502}`, performed_by 900003; and the answer's `classIds` is [A, B]. One outbox row `classes.student_linked` holds the same ids. | [x] |
| TC-LINK-R16-01 | R16 | `db/tests/LinkSearchTests.cs` `After_a_link_search_drops_the_extra_student_and_shows_the_member_in_the_new_class` | After a link. Then `SearchDocumentSource` yields no `person:916501` and the member's document holds class A. `SearchEngine` with a fake index returning both tokens as hits answers only 916502, showing A. | [x] |
| TC-LINK-R18-02 | R18 | `LinkMoveTests` `Previews_and_links_share_thirty_an_hour` | Given a fresh factory. When the super admin asks 29 previews and one link (200). Then the next link is 429 `Too many lookups. Please wait a while and try again.`, and nothing more is changed. | [x] |
| TC-LINK-R7-03 | R7 (regression) | `db/tests/PublishedCommandsTests.cs`, one test per new command | Given rows of two tokens. When each command runs on a transaction. Then only the named token's rows change, and an id or token of 0 throws. | [x] |

**Gates (root `CLAUDE.md`, "Done means"):**

- `dotnet build TsrApp.slnx` with zero warnings.
- These unit tests pass: `dotnet test domains/classes/api/tests`, `domains/assessment/api/tests`, `domains/identity/api/tests`, `domains/membership/api/tests`, `domains/access/api/tests`, `domains/notifications/api/tests` and `hosts/api/tests` (`PublicSurfaceTests`, `PublishedCommandTests`, the module dependency check, `SqlBoundaryTests`, the route catalog).
- `dotnet test db/tests` passes (Docker).
- `tools/classes-contract.sh test` and `tools/assessment-contract.sh test` pass on a synthetic stack (regression; the link's own Hurl file is part 5).
- `flutter analyze` is not affected: no Dart change.

**Gate results (2 Dec 2026, worktree):** `dotnet build TsrApp.slnx` 0 warnings, 0 errors. Unit tests: classes 610, assessment 201, identity 95, membership 262, access 150, notifications 182, `hosts/api/tests` 323, all passed. `dotnet test db/tests` 1779 passed (the link's own: `LinkMoveTests`, `LinkCommandsTests`, `LinkSearchTests`, and `LinkImportTests` inside `TestSheetsTests`). Not run: `tools/classes-contract.sh`, `tools/assessment-contract.sh` and every Hurl file (no stack was to be touched); the contract gate is open. TC-LINK-R16-01 proves the source and the query-time re-check only; Elasticsearch end to end is part 5.

**Fixtures part 5 will need**, on top of part 3's (`db/synthetic/link-fixtures.sql`, `tools/parity-php/link-fixtures.sql`, tokens 9169xx):

- A pair with every MOVES table filled and one conflict of each kind, plus a deleted event row, a transfer, two notifications and a name-list attendance row. The comparison script reads what the member holds afterwards on both sides.
- A pair whose records change between preview and link: the Hurl file adds one attendance row between them.
- An extra student holding the highest synthetic token, for the "not reissued" check.
- A quiz sheet fixture (`sheets-fixtures.sql`) with an old number in a response row and in `excluded_tokens`.
- The fixtures must be reset before each run: a link deletes its extra student. The reset re-inserts them, as `classes-bulk-cleanup.sql` does.

## Tasks

- [x] Write the failing tests: `LinkResolutions.Tests.cs`, `LinkedTokens.Tests.cs`, `LinkMoveTests.cs`, `LinkImportTests.cs`, `LinkSearchTests.cs` and the command tests. See each fail because the route, command or mapping is missing.
- [x] The seven published commands, with `PublicSurfaceTests`. Then run each domain's unit tests and the command tests.
- [x] `LinkResolutions` and the slice's guards, up to the transaction: the order of steps 1 to 8. Then run the refusal tests.
- [x] The transaction (section 5): locks, re-checks, deletes, moves, commands, audit, event. Add `assessment` to `Dependencies`, plus the catalog row, `api.yaml` and the JSON records. Then run `LinkMoveTests` and `LinkSearchTests`.
- [x] The quiz import mapping in `AdminQuizDownload` and `QuizAdmin.FeasibilityAsync`. Then run `LinkImportTests` and the assessment contract.
- [x] Rewrite the capability document and the six `CLAUDE.md` files. Run the gates and record each result here.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
