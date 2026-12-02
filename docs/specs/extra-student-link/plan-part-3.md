Plan for issue #169, part 3 of 5 (design: docs/specs/extra-student-link/design-notes.md).

# The read side: the preview, `extraStudent` and `can.link`

This part adds `GET /admin/extra-students/{token}/link/{member_token}` and the two fields PHP added to the class roster and the manage payload. It changes no data. It builds on parts 1 and 2 (this branch): `identity.v_token_aliases`, `v_users.has_signed_in`, the six `v_link_blockers` views, `assessment.v_quiz_takings`, `v_quizzes.name`, `classes.class_events` and `class_events_registration`, and the permission `students:link:*`.

**Merge rule.** The gateway block this part adds serves both methods of the path. On a stack built from this part alone, the app's link (POST) would reach an API without the route. So part 3 does not reach `develop` alone: it goes with part 4, on this branch, as parts 1 and 2 did.

## Approach

Everything is in `classes` (design note section 2), except one view change in `identity` (section 7). Nothing is written to another domain, so this part needs no published command.

### 1. Files

| File | Holds |
|---|---|
| `domains/classes/api/domain/ExtraStudent.cs` | `static bool Is(int token, string? email, bool hasFirebaseLink, bool hasSignedIn)`: PHP `isExtraStudent`. False when token <= 0. Email: `PhpText.Trim(email ?? "")` is blank, or equals `$"{token}@thestrongrope.com"` ignoring case (`StringComparison.OrdinalIgnoreCase`, as `strcasecmp`). Then `!hasFirebaseLink && !hasSignedIn`. |
| `domains/classes/api/domain/LinkReach.cs` | The reach, one function that issue 170 extends (below). |
| `domains/classes/api/domain/StudentLink.cs` | The people, the check in PHP's order, the refusal answers, the extra student's classes. Used by the preview now and by the link in part 4. |
| `domains/classes/api/domain/LinkConflicts.cs` | The conflicts: shared items, labels and both sides, per kind. |
| `domains/classes/api/domain/LinkPreview.cs` | The preview answer: member card, extra student, conflicts. |
| `domains/classes/api/domain/MemberCard.cs` | The member card, moved out of `features/admin-member-get/AdminMemberGet.cs` on its second user (rule 6). The records `Card`, `Requested`, `Current`, `Left` move with it. `static async Task<Card> ReadAsync(DbTx tx, int token, CancellationToken ct)` holds the body of today's `LookUpAsync` after the holders check. `AdminMemberGet` keeps the holders check and calls it. |
| `domains/classes/api/features/admin-extra-student-link-preview/AdminExtraStudentLinkPreview.cs` | The slice, class `AdminExtraStudentLinkPreviewSlice`, `MapAdminExtraStudentLinkPreview`. |
| `domains/classes/api/ClassesJson.cs` | Register `LinkPreview.Preview` (TypeInfoPropertyName `LinkPreview`) and the renamed card types (`MemberCard` keeps the name `MemberCard`). Every type behind an `object` field is already registered (`int`, `string`, `Dictionary<string, object?>`); add `long` if a side value uses it (it does not). |
| `domains/classes/api/domain/ClassRoster.cs`, `ManagePayload.cs` | `extraStudent` and `can.link` (section 6). |
| `domains/identity/api/Migrations/<stamp>_TrimFirebaseLink.cs` | `has_firebase_link` trimmed as PHP trims (section 7). |

### 2. The reach (`LinkReach.cs`)

```csharp
// Who the operator may link (PHP StudentLinkModel::reachOf). Issue 169: only the reach all. Issue 170 adds the gender and assigned branches here.
internal sealed record LinkReach(bool All);

internal static class LinkReaches
{
    public static async Task<LinkReach?> OfAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        var reach = await permissions.ReachAsync(caller, "students:link", ct);
        return reach.All ? new LinkReach(true) : null;
    }

    // PHP mayLinkIn. Issue 170 adds the class id and gender parameters.
    public static bool MayLinkIn(LinkReach? reach) => reach is not null;
}
```

- **The gate is PHP's `api_require('students:link')`**: `permissions.CanAsync(caller, "students:link", AccessTarget.None, ct)`, true at any reach. A caller without it gets `Refusals.NotPermitted()`: 403 `You do not have permission to do that`, with no `code`, before anything else.
- **`null` means "may link no one"** (PHP `reachOf` returns null). The route checks it after the admin log and the limit, as PHP's model does. It answers `MemberLookup.Refusal(403, "You do not have permission to do that", "forbidden")` (`student_link.php:96-97`).
- **Until issue 170, the reach of a holder of only `students:link:gender` (roles 3 and 4) or `students:link:assigned` (role 5) is empty.** So they pass the gate, are logged and counted, then get the coded `forbidden`; `can.link` is false for them.
- **Issue 170** makes `OfAsync` return the gender and class branches (`studentlink.php:346-361`), gives `MayLinkIn` the class id and gender, and adds `extraOutsideReach` at check 1 and `memberOutsideReach` at check 4. Nothing else changes.

### 3. The people and the check (`StudentLink.cs`)

```csharp
internal enum LinkStatus { Ok, NotExtraStudent, SameStudent, MemberIsGuest, MemberNotFound, MemberIsExtraStudent, UnmovableRecords, OtherGender, TooManyConflicts, RecordsChanged }
internal sealed record LinkPerson(int UserId, int Token, string? Name, string? Email, int? Gender, bool HasFirebaseLink, bool HasSignedIn);
internal sealed record LinkCheck(LinkStatus Status, LinkPerson? Extra, LinkPerson? Member);

public static async Task<LinkPerson?> PersonAsync(DbTx tx, int token, CancellationToken ct)   // PHP userByToken
public static async Task<LinkCheck> CheckAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct)   // PHP check
public static IResult Refusal(LinkStatus status, bool isLink)                                  // PHP api_student_link_refuse
internal sealed record ExtraClass(int Id, string Code, object Name, bool Current);                  // the one owner of this record
public static async Task<List<ExtraClass>> ExtraClassesAsync(DbTx tx, int token, CancellationToken ct)   // PHP extraClasses
```

`PersonAsync`: null when token <= 0, or when 0 or 2 rows come back.

```sql
select u.id as "UserId", u.token as "Token", m.name as "Name", u.email as "Email", m.gender::text as "Gender",
       u.has_firebase_link as "HasFirebaseLink", u.has_signed_in as "HasSignedIn"
from identity.v_users u left join membership.v_members m on m.user_id = u.id
where u.token = {token} limit 2
```

`Gender` is mapped with `EnrolmentRules.GenderOf` (PHP `genderOf`: `"1"`/`"Male"` is 1, `"2"`/`"Female"` is 2, else null).

**The order of checks** (`studentlink.php:499-525`). The first that fails is the answer.

1. `extra = PersonAsync(extraToken)`. Null, or `!ExtraStudent.Is(...)`: `NotExtraStudent`.
2. `memberToken == extraToken`: `SameStudent`.
3. `memberToken <= 0`: `MemberIsGuest`. A path that is not plain digits is 0 (`MemberLookup.TokenOf`).
4. `member = PersonAsync(memberToken)`. Null (unknown or shared), or the number is an old one (`select 1 as "Value" from identity.v_token_aliases where old_token = {memberToken} limit 1`): `MemberNotFound`.
5. `ExtraStudent.Is(member)`: `MemberIsExtraStudent`.
6. Any blocker for the extra student: `UnmovableRecords`. One query, `limit 1`:
   ```sql
   select 1 as "Value" from (
     select 1 from identity.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from membership.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from access.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from notifications.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from platform.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from assessment.v_link_blockers where token = {t} or user_id = {id}
     union all select 1 from classes.teachers where token = {t}
     union all select 1 from classes.classes where teacher = {t}) b
   limit 1
   ```
7. Member gender known, and any class the extra student was ever in (removed rows count) has the other known gender: `OtherGender`.
   ```sql
   select distinct c.gender as "Value" from classes.class_students cs join classes.classes c on c.id = cs.class_id
   where cs.token_no = {extraToken} limit 10
   ```
   A class gender is known only when it is 1 or 2.
8. (`TooManyConflicts` and `RecordsChanged` are decided by the caller after the conflicts are read.)

**The refusal answers** (`student_link.php:20-27, 93-116`). Every coded one is `MemberLookup.Refusal(status, detail, code)`, which writes `{"detail", "code"}`.

| Status | Preview | Link | `detail` |
|---|---|---|---|
| `not_extra_student` | 404 | 409 | `This student is not an extra student` |
| `member_not_found` | 404 | 404 | `No registered member has this token` (`MemberLookup.NotFound`) |
| `same_student` | 422 | 422 | `The member must be a different person from the extra student` |
| `member_is_guest` | 422 | 422 | `That token belongs to a guest, who never finished registering` |
| `member_is_extra_student` | 422 | 422 | `That token belongs to another extra student, not a member` |
| `unmovable_records` | 422 | 422 | `This extra student has records that cannot be moved. Ask an admin.` |
| `other_gender` | 422 | 422 | `The member and the extra student's classes are for different genders` |
| `too_many_conflicts` | 422 | 422 | `There are too many conflicting records to choose between` |
| `records_changed` | n/a | 409 | part 4 |

The apostrophe in `other_gender` is a plain `'`.

**The extra student's classes** (PHP `extraClasses`, at most 50, by code):

```sql
select c.id as "Id", c.code::text as "Code", c.name as "Name",
       max(case when cs.removed_at is null and cs.status = 'A' and c.status = 'A' then 1 else 0 end) as "IsCurrent"
from classes.class_students cs join classes.classes c on c.id = cs.class_id
where cs.token_no = {token}
group by c.id, c.code, c.name
order by c.code::text limit 50
```

### 4. The conflicts (`LinkConflicts.cs`)

```csharp
internal sealed record LinkConflict(string Kind, int ItemId, string? ClassCode, object Label, Dictionary<string, object?> Member, Dictionary<string, object?> Extra);
public const int MaxConflicts = 500;
public static async Task<List<LinkConflict>?> ReadAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct)  // null: more than 500
```

The kinds, in this order: `membership`, `attendance`, `registration`, `event`, `quiz`. For each kind:

1. Read the shared items, ascending, `limit 501`. If the total so far plus this kind's count is above 500, return null.
2. If there are none, go to the next kind.
3. Read the labels, then each side, for those items.

Table names cannot come from a variable (`Sql` takes values only, and `SqlBoundaryTests` cannot see a built name). Write one method per kind and per step, as plain interpolated SQL.

| Kind | Shared items (`a` is the extra student, `b` the member) | Label and `classCode` | Side fields (wire name: column) |
|---|---|---|---|
| `membership` | `classes.class_students`, `token_no`, item `class_id` | `classes.classes`: label = code, classCode = code | `status`: status, `joinedOn`: joined_on, `removedAt`: removed_at |
| `attendance` | `classes.class_attendance`, `token`, item `session_id`, both sides `extra_student = 0` | `classes.class_sessions s left join classes.classes c on c.id = s.class_id`: label = `s.conducted_on`, classCode = `c.code` | `present`, `recitation` |
| `registration` | `membership.v_registrations`, `token`, item `for_classid` | `classes.classes`: label = code, classCode = code | `status`, `createdAt`: created_at |
| `event` | `classes.class_events_registration`, `token`, item `class_event_id`, both sides `deleted_at is null` | `classes.class_events`: label = name, classCode null | `status`, `completed` |
| `quiz` | `assessment.v_quiz_takings`, `token`, item `quiz_id` | `assessment.v_quizzes q left join classes.classes c on c.id = q.class_id`: label = `q.name`, classCode = `c.code` | `answered`, `correct`, `submittedAt` |

The shared-items shape, shown for membership:

```sql
select distinct a.class_id as "Value" from classes.class_students a
join classes.class_students b on b.class_id = a.class_id and b.token_no = {memberToken}
where a.token_no = {extraToken} order by 1 limit 501
```

- **Item lists** are passed as `int[]` (`where s.id = any({items})`), as `UserDirectory.cs:48` does.
- **One side.** Read `where <token> = {token} and <item> = any({items})` with the kind's filter, `order by id`. When an item has several rows, the last one wins (PHP overwrites in id order). For quiz (PHP `quizSide`, `studentlink.php:736-738`), every item of both sides starts as `{"answered": 0, "correct": 0, "submittedAt": null}`, then takes its row of `v_quiz_takings` (one row per quiz and token), if any.
- **Wire values** (PHP `shown()`; these are raw database values, not `api_cast`):
  - `present`, `recitation`, `completed`, `answered` and `correct` are ints.
  - Every other value is text: a date is `yyyy-MM-dd`, and a timestamp is UTC `yyyy-MM-dd HH:mm:ss` (a space, no `T`).
  - Null stays null.
- **A non-quiz side with no row** is an empty dictionary, written as `{}` (PHP `(object) []`). Through the route it does not arise, because a shared item has rows on both sides; it is kept because PHP's code has it.
- **A label with no row** is `""` with classCode null. A label goes through `PhpCast.Text` (PHP's `text` cast; so `""` becomes 0, as `api_cast` does). classCode goes through `PhpCast.StrOrNull`. The attendance label is the date as `yyyy-MM-dd`.
- **The member's own duplicates** never conflict: the join needs both tokens.

### 5. The preview slice

Route: `routes.MapGet("/admin/extra-students/{token}/link/{member_token}", HandleAsync).RequireMember(createsMember: true)`. Parameters: `string token, string member_token, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, ILogger<ClassesLog> log, CancellationToken ct`.

**The order of the preview** (`student_link.php:122-143`):

1. No caller: 401 (`Problem.Unauthenticated()`).
2. `CanAsync(caller, "students:link", AccessTarget.None)` is false: 403 `Refusals.NotPermitted()` (no code).
3. `ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct)`.
4. `limit.Allow("student_link", caller.Token, 30, 3600)` is false: 429 `MemberLookup.Throttled` (`Too many lookups. Please wait a while and try again.`), no code. The bucket name `student_link` is shared with the link (part 4).
5. `LinkReaches.OfAsync` is null: 403 `{"detail":"You do not have permission to do that","code":"forbidden"}` (PHP's model, `studentlink.php:120-123`).
6. In one short transaction (`await using var tx = await source.BeginAsync(ct)`; read only, never committed):
   1. `CheckAsync(tx, TokenOf(token), TokenOf(member_token))`. Not `Ok`: `StudentLink.Refusal(status, isLink: false)`.
   2. `LinkConflicts.ReadAsync`. Null: the `too_many_conflicts` refusal.
   3. `LinkPreview.BuildAsync(tx, check, conflicts, ct)`. Answer 200 with `ClassesJson.Answers.LinkPreview`.
7. A `DbException` or `InvalidOperationException` in step 6: log `student_link.preview_failed` (a `LoggerMessage`, the exception type only), then 500 `Nothing was changed`.

**The answer** (`api_student_link_preview_view`), keys in this order:

```json
{ "member": <MemberCard.Card>,
  "extra": { "token": 0, "name": "", "classes": [ { "id": 0, "code": "", "name": "", "current": true } ] },
  "conflicts": [ { "kind": "", "itemId": 0, "classCode": null, "label": "", "member": {}, "extra": {} } ] }
```

```csharp
internal sealed record Preview(MemberCard.Card Member, Extra Extra, IReadOnlyList<LinkConflicts.LinkConflict> Conflicts);
internal sealed record Extra(int Token, object Name, IReadOnlyList<StudentLink.ExtraClass> Classes);
```

`ExtraClass(int Id, string Code, object Name, bool Current)` is owned by `StudentLink`, beside `ExtraClassesAsync` that builds it.

- The names go through `PhpCast.Text`.
- `member` is `MemberCard.ReadAsync(tx, memberToken)`: the same card as `GET /admin/members/{token}` (PHP `api_member_enrol_view(memberCard(...))`).

### 6. `extraStudent` and `can.link`

**`extraStudent`** is on every student row that `ClassRoster.StudentWire` writes: the manage payload, `GET /classes/{id}/students`, and every roster answer of the student actions. PHP does the same (`class_manage.php:164-176`, called at `:220`, `:295`).

- `ClassRoster.ActiveAsync` adds `u.has_firebase_link as "HasFirebaseLink", u.has_signed_in as "HasSignedIn"` to its select and to its `group by`.
- `Student` gains `bool ExtraStudent`, computed in `ActiveAsync`'s row reader with `ExtraStudent.Is(token, email, ...)`, from the stored email, before any blanking.
- `StudentWire` writes `wire["extraStudent"] = s.ExtraStudent` after `mcqAdmin`. A caller without `classes:update` still gets the flag: PHP computes it before blanking the email.
- The other readers of `ActiveAsync` (`TransferRoster`, `ConductionData`, `ClassStudentsPerformance`) only gain the record field. Their answers do not change.
- No one-holder rule, as PHP's roster (design note section 8, quirk 3).

**`can.link`** is on the manage payload only (`class_manage.php:236`). In `ManagePayload.BuildAsync`, after `var wire = can.ToWire();`, set `wire["link"] = LinkReaches.MayLinkIn(await LinkReaches.OfAsync(permissions, caller, ct));`. It goes last, as PHP's `$can['link']`. `ClassRoster.Can` does not change, so the roster answers do not gain it. It is false for a caller whose reach is empty (section 2).

### 7. A sign-in identity of spaces only (identity)

PHP trims the uid before testing it (`studentlink.php:107`). `v_users.has_firebase_link` tests only `<> ''`. This part makes the view match PHP, so the link and the roster flag agree with PHP.

- New identity migration `TrimFirebaseLink` (the root `CLAUDE.md` command, `--context IdentityContext`; an empty model change, SQL written in, as `PublishTokenAliases`). Part 1's applied migration is not edited.
  ```sql
  create or replace view identity.v_users as
  select id, token, email, createdon as created_on,
         (btrim(coalesce(firebase_uid, ''), E' \t\n\r\x0B') <> '') as has_firebase_link,
         (lastlogin is not null) as has_signed_in
  from identity.users;
  ```
  The character list is PHP `trim`'s, without NUL (PostgreSQL text holds none). `Down` restores the `<> ''` form with `create or replace`.
- **Other readers.** No code reads `has_firebase_link` today: a search of every `*.cs` and `*.sql` file finds it only in the two identity migrations that define it. `membership.v_members` is built on `v_users` but does not select the column. So no other answer changes.

## Data and migrations

One migration, identity `TrimFirebaseLink`: a view replaced with the same columns, the same types and the same order. Part 2's views and tables are read as they are.

## API changes

- **`docs/specs/initial-build/operations.csv`**: `GET,/admin/extra-students/{token}/link/{member_token},classes,create,built`, after the two `/admin/members` rows.
- **`hosts/gateway/default.conf`**, after the two `/admin/members` blocks:
  `location ~ ^/admin/extra-students/[^/]+/link/[^/]+$ { proxy_pass http://new_api; }   # classes (preview; the link is part 4)`.
  Not a prefix: `/admin/extra-students/{token}/claim-link` stays on PHP. `GatewayTests` requires the block for the catalog row.
- **`domains/classes/spec/api.yaml`**:
  - the path with its `get`: 200 `ExtraStudentLinkPreview`, 401, 403, 404 and 422 `CodedDetail`, 429, 500;
  - the schemas `ExtraStudentLinkPreview` and `LinkConflict` (`member` and `extra` are free objects);
  - `extraStudent: boolean` on the roster's student schema;
  - `link: boolean` on the manage payload's `can`.
  Fields are only added (rule 7).
- **`ClassesModule`**: map the slice. `Dependencies` unchanged: classes reads the other domains through views only in this part.
- **`domains/classes/CLAUDE.md`**: the operation and slice counts (97), the `admin-*` row, the views read (`identity.v_token_aliases`, the six `v_link_blockers`, `assessment.v_quiz_takings`, `membership.v_registrations`), the files in "Where things are".
- **`domains/classes/capabilities/extra-student-link.md`** (new, from `docs/templates/capability.md`): what the preview, `extraStudent` and `can.link` do today, LINK-R1 to R6, R10, R12, R17 and R18 as they apply to the preview, each with its test, and the decisions and differences below.

## Decisions taken as PHP

| # | Decision | PHP source |
|---|---|---|
| D1 | The check order and every status, code and message as in the tables above. `not_extra_student` is 404 on the preview. | `studentlink.php:499-525`; `student_link.php:20-27, 93-116` |
| D2 | A shared member number answers `member_not_found` (404), not `ambiguous_token`. | `userByToken`, `:528-539` |
| D3 | A path that is not plain digits is 0. For the member it answers `member_is_guest`. | `member_enrol.php:51-54` |
| D4 | The admin log and the limit come before the check. A preview refused by the check still counts against the 30. | `student_link.php:124-126` |
| D5 | The `other_gender` check counts removed enrolments, and reads at most 10 distinct class genders. | `:571-591` |
| D6 | Conflicts are capped at 500 over all kinds. A side shows its latest row. The extra student's classes are capped at 50. | `:628-671, 702-729, 786-808` |
| D7 | `extraStudent` uses the stored email and has no one-holder rule. | `class_manage.php:164-176` |
| D8 | A database failure on the preview is 500 `Nothing was changed`. | `student_link.php:134-137` |
| D9 | The gate passes `students:link` at any reach. An empty reach is logged and counted, then answers 403 code `forbidden`. | `student_link.php:46-51, 96-97`; `studentlink.php:120-123` |
| D10 | A sign-in identity made only of white space is no sign-in identity. | `studentlink.php:107` |

## Deliberate differences from PHP

1. **The reach of `students:link:gender` and `students:link:assigned` is empty until issue 170.** Roles 3, 4 and 5 hold these (part 1), so on PHP they may preview and link within their gender or classes. Here they get PHP's answer for an operator whose reach covers nothing (D9), and `can.link` is false for them. A held reach that no code checks would be a cross-gender hole (`2026_11_25_students_link_gender_permissions.sql:5-9`). Issue 170 fills the reach in `LinkReaches.OfAsync`.

## Risks and rollback

- **The member card moves.** `GET /admin/members/{token}` must answer byte for byte as before: its Hurl file and `classes-contract.sh` are the regression check.
- **Every roster answer gains `extraStudent`.** Hurl files that pin a roster row's keys must gain it. Run the whole classes contract on both sides; PHP already sends the field.
- **Speed.** The blocker query scans `students`, `quiz_registrations`, `quiz_responses` and `class_registrations_languages`, which have no index on the key (part 2 risk). These tables are small. If the preview is slow on the test stack, measure it with `explain` and record the result; add no index in this part.
- **Rollback.** Revert the commit and run `TrimFirebaseLink`'s `Down`. No data was written.

## Verification plan

**Proves (for the preview):** LINK-R1, R2, R3, R4, R5, R6, R10 (the 500-conflict cap), R12, R17, and R18 for the preview's share of the limit.
**Prepares:** R9 and R11 (the check and the conflicts are re-run under the lock in part 4); R7 (the conflicts the resolutions must name); LINK-Q1 (part 5).

Database tests use `TestApi` in process, as the limited role, with synthetic members 9164xx and classes, sessions and quizzes 9164xx. Each test inserts its rows and deletes them in TearDown. "Nothing changed" means a row count per table of design note section 1 for both tokens and user ids, taken before and after.

| Case | Covers | Method and where | Given / When / Then | Result |
|---|---|---|---|---|
| TC-LINK-R2-01 | R2, R11 (prepares), R17 | Unit: `domains/classes/api/domain/ExtraStudent.Tests.cs` `Is_follows_PHPs_four_conditions` (TestCases) | Given (token, email, link, signed in) for: blank, null, `" 916401@THESTRONGROPE.com "`, a real email, another number's stand-in, a Firebase link, signed in, token 0. When `Is` runs. Then true only for the first three. | [x] |
| TC-LINK-R1-01 | R1 | `db/tests/LinkPreviewTests.cs` `An_anonymous_preview_is_401_and_writes_nothing` | Given no sign-in. When the preview is asked. Then 401, and no `platform.admin_access_log` row. | [x] |
| TC-LINK-R1-02 | R1 | `LinkPreviewTests` `A_caller_without_the_permission_gets_the_plain_403_before_the_log` | Given a role 0 member and a valid pair, and a fresh factory. When the preview is asked. Then 403 `{"detail":"You do not have permission to do that"}` with no `code`, no admin log row, `MemberRateLimit.TrackedMembers` is 0, and nothing changed. | [x] |
| TC-LINK-R1-03 | R1 | `LinkPreviewTests` `A_holder_of_the_gender_or_assigned_reach_is_logged_counted_and_refused_as_forbidden` (TestCases: gents admin role 3, ladies admin role 4, coordinator role 5) | Given each caller, a valid pair in a class they manage, and a fresh factory. When the preview is asked. Then 403 `{"detail":"You do not have permission to do that","code":"forbidden"}`, one admin log row for the caller, `TrackedMembers` is 1, and nothing changed. | [x] |
| TC-LINK-R3-01 | R3 | `LinkPreviewTests` `The_preview_answers_the_card_the_classes_and_no_conflicts_and_changes_nothing` | Given extra 916401 (stand-in email, in class A now and class B removed) and member 916402 (name, gender 1, city, email, mobile, in class C). When the super admin asks. Then 200; `member` equals `GET /admin/members/916402`'s body; `extra` is token 916401 with classes A (current true) and B (false) by code; `conflicts` is `[]`; nothing changed. | [x] |
| TC-LINK-R6-01 | R6, R3 | `LinkPreviewTests` `Each_kind_conflicts_once_in_kind_order_with_its_label_and_sides` | Given both people in class A; attendance in one session (each `extra_student = 0`); a registration for A each; a live event registration each; quiz Q with a submission for the extra student and a response for the member. When the preview is asked. Then five conflicts in order membership, attendance, registration, event, quiz, with PHP's labels (code, session date, code, event name, quiz name), classCodes, and side fields in PHP's formats (ints for present, recitation, completed, answered and correct; `yyyy-MM-dd HH:mm:ss` for times). | [x] |
| TC-LINK-R6-02 | R6 | `LinkPreviewTests` `Rows_that_are_not_conflicts_are_not_listed` | Given the member twice in class A and the extra student not in it; a name-list attendance row (`extra_student = 1`) holding the extra's number in a session the member attended; an event row of the extra student deleted. When the preview is asked. Then `conflicts` is `[]`. | [x] |
| TC-LINK-R6-03 | R6 | `LinkPreviewTests` `A_side_shows_its_latest_row_and_a_quiz_side_is_always_filled` | Given two rows of the extra student for class A (ids ascending, statuses `I` then `A`), and quiz Q with only a submission for the extra student and only a response (incorrect) for the member. When the preview is asked. Then the membership extra side shows `A`; the quiz extra side is `{"answered":0,"correct":0,"submittedAt":"<time>"}` and the member side `{"answered":1,"correct":0,"submittedAt":null}` (PHP `quizSide`). | [x] |
| TC-LINK-R2-03 | R2, R17 | `LinkPreviewTests` `A_sign_in_identity_of_white_space_is_no_identity` | Given extra 916412 with `firebase_uid` `"  \t"` and a stand-in email. When `identity.v_users` is read and the preview is asked. Then `has_firebase_link` is false and the preview is 200; with `firebase_uid` `" x "` it is 404 `not_extra_student`. | [x] |
| TC-LINK-R2-02 | R2 | `LinkPreviewTests` `A_person_who_is_not_an_extra_student_is_404_not_extra_student` (TestCases: unknown number, a number held by two accounts, a real email, a Firebase link, signed in) | Given each extra student. When the preview is asked. Then 404 `{"detail":"This student is not an extra student","code":"not_extra_student"}`, and nothing changed. | [x] |
| TC-LINK-R4-01 | R4 | `LinkPreviewTests` `Each_member_refusal_has_PHPs_status_code_and_text` (TestCases) | Given a valid extra student and member paths: its own number (422 `same_student`), `0` and `abc` (422 `member_is_guest`), unknown (404 `member_not_found`, `No registered member has this token`), a number held by two accounts (404 `member_not_found`), an old number 916411 in `token_aliases` that a real member's `users` row also holds, so only the alias check refuses it (404 `member_not_found`, `studentlink.php:512`), another extra student (422 `member_is_extra_student`). When the preview is asked. Then each answers as listed, with the exact text of the table, and nothing changed. | [x] |
| TC-LINK-R12-01 | R12 | `LinkPreviewTests` `Every_blocker_refuses_with_unmovable_records` (15 TestCases: the 13 view sources of part 2, `teachers.token`, `classes.teacher`) | Given a clean pair plus one blocker row of that source for the extra student. When the preview is asked. Then 422 `unmovable_records` with its text. | [x] |
| TC-LINK-R5-01 | R5 | `LinkPreviewTests` `A_class_of_the_other_gender_ever_attended_refuses` (TestCases) | Given member gender 1 and the extra student's only class gender 2, removed: 422 `other_gender`. Member gender unknown: 200. Class gender 0: 200. Member `"Male"` and class 2: 422. | [x] |
| TC-LINK-R10-01 | R10 | `LinkPreviewTests` `More_than_500_conflicts_refuse_and_500_do_not` | Given 500 attendance conflicts (`generate_series` sessions). When the preview is asked. Then 200 with 500 conflicts. Given one more membership conflict. Then 422 `too_many_conflicts`. | [x] |
| TC-LINK-R4-02 | R4, R2, R5, R10, R12 | `LinkPreviewTests` `The_first_failing_check_is_the_answer` (TestCases of pairs) | Given two failures at once: not extra and same number, so `not_extra_student`; guest path and an extra with a blocker, so `member_is_guest`; old number and blocker, so `member_not_found`; member is an extra and blocker, so `member_is_extra_student`; blocker and other gender, so `unmovable_records`; other gender and 501 conflicts, so `other_gender`. Then each answers the first. | [x] |
| TC-LINK-R18-01 | R18 | `LinkPreviewTests` `Thirty_previews_an_hour_then_429_and_a_refused_preview_counts` | Given a fresh factory. When the super admin asks 29 valid previews and one refused by the check (404). Then all 30 answer as usual, and the 31st is 429 `Too many lookups. Please wait a while and try again.` with no code. | [x] |
| TC-LINK-R17-01 | R17 | `db/tests/LinkRosterTests.cs` `The_manage_payload_flags_extra_students_and_offers_the_link_to_the_super_admin` | Given class A with extra 916401 and member 916402. When the super admin reads `GET /classes/A/manage`. Then `students[]` has `extraStudent` true for 916401 and false for 916402, after `mcqAdmin`; `can.link` is true and is the last key of `can`. | [x] |
| TC-LINK-R17-02 | R17 | `LinkRosterTests` `A_gender_admin_or_coordinator_is_not_offered_the_link` (TestCases: roles 3 and 5 with reach on class A) | Given each caller may manage class A. When they read the manage payload. Then `can.link` is false (their reach is empty until issue 170). | [x] |
| TC-LINK-R17-03 | R17 | `LinkRosterTests` `The_students_list_carries_the_flag_even_with_the_email_hidden` | Given a teacher of class A (no `classes:update`). When they read `GET /classes/A/students`. Then 916401's `email` is null and `extraStudent` is true. A number held by two accounts in the roster is flagged true (PHP quirk 3). | [x] |
| TC-LINK-R3-02 | R3 (regression) | `db/tests/LinkPreviewTests.cs` `The_preview_runs_on_a_pool_of_one` (as `MembershipPoolTests`) | Given a data source with at most one connection. When a full preview with conflicts is asked. Then 200, no pool timeout. | [x] |
| TC-LINK-R3-03 | R3 (regression) | `domains/classes/api/ClassesJson.Tests.cs` (new; classes has no JSON test yet) `The_preview_writes_without_reflection` | Given a preview with one conflict of each side shape. When written with `JsonSerializer.Serialize(value, ClassesJson.Answers.LinkPreview)` (the generated context throws on a runtime type it does not list). Then it writes, with keys in PHP's order. | [x] |
| TC-LINK-R17-04 | R17, R3 (regression) | `tools/classes-contract.sh test` and `parity` | Given the stacks. When the classes contract runs. Then it passes: the member card and every roster answer are unchanged apart from the added field. | [ ] |

**Gates (root `CLAUDE.md`, "Done means"):**

- `dotnet build TsrApp.slnx` with zero warnings.
- `dotnet test domains/classes/api/tests` and `dotnet test hosts/api/tests` pass (`GatewayTests`, `SqlBoundaryTests`, the route catalog tests).
- `dotnet test db/tests` passes (Docker).
- `tools/classes-contract.sh test` passes on a synthetic stack, and `parity` on PHP. The new route's own Hurl file is part 5.
- `flutter analyze` is not affected: no Dart change.

**Fixtures part 5 will need** (`db/synthetic/link-fixtures.sql` and its PHP twin `tools/parity-php/link-fixtures.sql`, tokens 9169xx, emails on `.invalid` or the stand-in form):

- a clean extra student with one conflict of each kind against a member;
- one extra student per refusal (signed in, real email, Firebase link, shared number, each blocker kind once, a removed class of the other gender);
- a second extra student as a member; an old number in `token_aliases` that a `users` row also holds; an extra student whose sign-in identity is white space; 501 conflicts for one pair;
- a gents admin and a coordinator who manage the roster class;
- a class with an extra student on its roster.

## Tasks

- [x] Write the failing tests: `ExtraStudent.Tests.cs`, `LinkPreviewTests.cs` and `LinkRosterTests.cs`, and the JSON test. See each fail because the route or field is missing.
- [x] Move the member card to `domain/MemberCard.cs`. Run the classes unit tests and the `admin-member-get` Hurl file: unchanged.
- [x] Add the identity migration `TrimFirebaseLink`, then `ExtraStudent`, `LinkReach` and `StudentLink`, with the check in PHP's order and the refusal table. Run the unit tests and `PublishedViewsTests`.
- [x] Add `LinkConflicts`, `LinkPreview` and the preview slice, with the catalog row, the gateway block, the JSON registration and `api.yaml`. Run `db/tests` and `hosts/api/tests`.
- [ ] Add `extraStudent` to the roster and `can.link` to the manage payload. Then run the classes contract on both sides. (done; the classes contract was not run: not allowed in this session)
- [x] Write `capabilities/extra-student-link.md` and update `domains/classes/CLAUDE.md`. Run the gates and record each result here.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
