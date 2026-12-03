Plan for issue #177.

A class admin shares a claim link for one extra student, and the member it belongs to opens it in the app and takes over the history, on the new API. Four routes, one table, the claim closed by an admin's link (LINK-R28). Requirements CLAIM-R1 to R33, LINK-R28 and CLAIM-Q1. Built in two features, in order: feature 1 (CLAIM-R1 to R30, LINK-R28), then feature 2 (CLAIM-R31 to R33).

PHP source (tsr-account `develop` at `79e269e9`, read only): `web/models/studentclaims.php` (the claim), `web/api/mobile/routes/student_claims.php` (the four routes), `web/models/studentlink.php` (`link` :147-179, `linkLocked` :221-273, `useClaim` :276-284, `closeClaims` :287-293, `claimAccess` :387-398, `mayAcceptClaim` :404-412, `hasKnownGender` :415-418, `claimView` :426-433), `web/api/mobile/index.php:257-261` (the routes), `migrations/2026_11_29_student_claims.sql`.

## Approach

### 1. Files

| File | Change | Copied from |
|---|---|---|
| `domains/classes/api/domain/LinkMove.cs` | new: the locks, checks, conflicts and writes of the link, moved out of the link slice so the claim can run them too (section 5) | `features/admin-extra-student-link/AdminExtraStudentLink.cs:124-291` |
| `domains/classes/api/domain/StudentClaims.cs`, `StudentClaims.Tests.cs` | new: the claim's rules and reads (section 4) | the state rules of `studentclaims.php:208-238` |
| `domains/classes/api/features/admin-extra-student-claim-share/AdminExtraStudentClaimShare.cs` | new slice | `AdminExtraStudentLinkPreview.cs` (guard, log, limit, reach) |
| `domains/classes/api/features/admin-extra-student-claim-state/AdminExtraStudentClaimState.cs` | new slice | the same |
| `domains/classes/api/features/claim-inspect/ClaimInspect.cs` | new slice | |
| `domains/classes/api/features/claim-accept/ClaimAccept.cs` | new slice | |
| `domains/classes/api/features/admin-extra-student-link/AdminExtraStudentLink.cs` | thin: guard, body, log, limit, reach, then `LinkMove.RunAsync`; answers its outcome | itself |
| `domains/classes/api/domain/StudentLink.cs` | add `ClaimAccessAsync` (PHP `claimAccess`); `LinkStatus` gains `ClaimUnavailable` and `MemberGenderUnknown`; the switch in `StudentLink.Refusal` gets an arm for both (the link slice never produces them: throw `UnreachableException`), or the build fails on the warning | |
| `domains/classes/api/ClassesEntities.cs`, `ClassesContext.cs`, `Migrations/<stamp>_StudentClaims.cs` | the table (section 2) | `Migrations/20261202031401_ClassEvents.cs`; `CheckSql.In` as `ClassesContext.cs:204` |
| `domains/classes/api/ClassesModule.cs`, `ClassesJson.cs`, `ClassesJson.Tests.cs` | map four routes beside the link (`ClassesModule.cs:197-198`); register the answers and the two events; the moved `StudentLinked` and `LinkAudit` keep their property names (`ClassesJson.cs:55-58`, `ClassesJson.Tests.cs:38`) | |
| `domains/classes/api/Planned.cs` | for tasks 6 to 11 only: `MapPlanned` of the four routes (`shared/api/PlannedRoutes.cs:20`); deleted when the last slice lands | plan-176 task 4 |
| `docs/specs/initial-build/operations.csv` | four rows (section 9) | rows 173-174 |
| `hosts/gateway/default.conf` | two blocks beside line 194 (section 9) | line 194 |
| `domains/classes/spec/api.yaml` | four operations after `/admin/extra-students/{token}/link/{member_token}` (line 1292) | |
| `db/synthetic/classes-link-fixtures.sql`, `tools/parity-php/classes-link-fixtures.sql` | the claim fixtures (section "Fixtures") | the rows 902661 to 902667 |
| `db/synthetic/classes-link-holdings.sql`, `tools/parity-php/classes-link-holdings.sql` | three pairs and the claim lines | |
| `tools/classes-contract.sh` | eight aliases (after line 114) | |
| `domains/classes/spec/tests/admin-extra-student-claim-share.hurl`, `-claim-state.hurl`, `claim-inspect.hurl`, `claim-accept.hurl`; section 14 of `extra-student-link.hurl` | contract, both sides | `extra-student-link.hurl` |
| `db/tests/ClaimKit.cs` and `Claim*Tests.cs`, `LinkClaimsTests.cs`; `LinkKit.cs` | the database tests; `LinkKit` truncates and counts the new table | `LinkMoveTests.cs`, `LinkRaceTests.cs` |

No new public type: `Caller` (`shared/api/Caller.cs:9`) and `Permissions` are public already.

### 2. The table: `classes.student_claims` (owner `classes`, expand only)

PHP's nine columns (`2026_11_29_student_claims.sql:20-33`), the repo's conventions:

| Column | Type | Rule |
|---|---|---|
| `id` | integer identity, primary key | the newest claim is the highest id (`studentclaims.php:88`) |
| `code` | citext, at most 32 (convention check) | unique index `uq_student_claims_code` |
| `extra_token` | integer not null | index `idx_student_claims_extra` |
| `created_by` | integer not null | the sharer's `identity.users.id` (plain integer, no foreign key) |
| `status` | citext, default `'valid'` | check `CheckSql.In("status", "valid", "used", "cancelled", "waiting")` |
| `expires_at` | timestamptz not null | always a whole second |
| `claimed_by_token` | integer null | |
| `created_at`, `updated_at` | timestamptz not null, default `now()` | PostgreSQL has no `ON UPDATE`: every statement that changes `status` also sets `updated_at = {now}` |

- Entity `StudentClaim` in `ClassesEntities.cs`; configured in `ClassesContext.cs` beside `class_events`.
- Migration: `dotnet ef migrations add StudentClaims --context ClassesContext --project domains/classes/api --startup-project hosts/api --output-dir Migrations -- --TSR_DB=Host=unused --TSR_FIREBASE_PROJECT_ID=demo-design --environment=Production --migrate`. Its stamp is the day it is made, after the newest migration in the tree (`domains/identity/api/Migrations/20261202035031_TrimFirebaseLink.cs`). The generated files need no edit.
- No view: no other domain reads it. No grant statement: `ClassEvents` has none either. Not checked: where the API role gets its rights on a new table. The table test (TC-CLAIM-X-04) proves it can.
- A text value compared with `code` or `status` needs `::citext` (`domains/CLAUDE.md` rule 6).
- PHP `date()` runs in UTC (`.docker/webapp-php-prod.ini:31`, copied by `.docker/Dockerfile.webapp:67`). So PHP's `expires_at` is a UTC wall time. Its `created_at` and `updated_at` come from MySQL's `current_timestamp()`, in the server's zone (Not checked). Moving the table's data is not part of this build (see "Note for the owner").

### 3. Routes and PHP's order of checks

Every route signs the caller in with the member-creating sign-in (`api_authenticate(true)`): `RequireMember(createsMember: true)`. Sign-in gives 401 "Not authenticated" (`auth.php:110-111`) and 403 "Registration incomplete" for token 0 (`auth.php:159-161`; here `CallerMiddleware.cs:94-96`). Each slice's first line is `caller is null` gives `Problem.Unauthenticated()`.

**POST /admin/extra-students/{token}/claim-link** (share; `student_claims.php:68-86`, `studentclaims.php:35-72`)
1. `permissions.CanAsync(caller, "students:link", AccessTarget.None)`. If false: `Refusals.NotPermitted()`, 403 `{"detail":"You do not have permission to do that"}` with no code (`response.php:244-251`). Nothing is logged or counted (CLAIM-R1).
2. `ClassGuards.LogAdminAccessAsync` (`ClassGuards.cs:81-82`). Platform's command swallows its own failure (`PlatformCommands.cs:41-50`), as `audit.php:24-31` does (CLAIM-R12).
3. `limit.Allow("student_claim", caller.UserId, 30, 3600)`. If refused: 429 `MemberLookup.Throttled`, "Too many lookups. Please wait a while and try again." (`member_enrol.php:57-62`; `MemberLookup.cs:14`). PHP keys this limit by `users.id`, so the key here is `caller.UserId`, not the token the link uses. The bucket name keeps the two keys apart (CLAIM-R11).
4. Everything below is inside `try`. `catch (Exception e) when (e is not OperationCanceledException)` writes `student_claim.share_failed error={ErrorType}` and answers 500 "Nothing was changed" (`student_claims.php:75-80`; PHP catches `Throwable`).
5. `reach = LinkReaches.OfAsync(permissions, caller)`. If null: 403 `{"detail":"You do not have permission to do that","code":"forbidden"}` (`studentlink.php:389-392`, `student_claims.php:53-55`) (CLAIM-R2).
6. `extraToken = MemberLookup.TokenOf(token)`: 1 to 18 plain digits, else 0 (`member_enrol.php:51-54`; `MemberLookup.cs:27`). In a short read-only transaction: `StudentLink.ClaimAccessAsync(tx, reach, extraToken)`. It is `PersonAsync` (null for 0 or below, none or two accounts), `IsExtra`, and the existing `ExtraOutsideReachAsync` (`StudentLink.cs:115-133`). If any fails: 404 `not_extra_student`, "This student is not an extra student" (`studentlink.php:393-396`, `student_claims.php:56-58`) (CLAIM-R3, R4).
7. `base = (configuration["TSR_PUBLIC_WEB_BASE"] ?? "").TrimEnd('/')`, read as `MeGuide.cs:64` reads it. If empty: write `student_claim.unexpected_result` and answer 500 "Nothing was changed" (`studentclaims.php:42-45` gives `not_configured`, then `student_claims.php:59-60`) (CLAIM-R8).
8. `code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))` (`studentclaims.php:47`; the same call as `MemberParentLinkCreate.cs:61`). `now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds())`. `expires = now.AddDays(7)` (`studentclaims.php:19, 48`).
9. One transaction:
   - `MemberLock.TakeAsync(tx, extraToken)` (section 6);
   - `update classes.student_claims set status = 'cancelled', updated_at = {now} where extra_token = {extraToken} and status in ('valid', 'waiting')`;
   - insert the claim (`created_by` = `caller.UserId`), returning `id`;
   - write the outbox event `classes.student_claim_shared` {claimId, extraToken, sharedBy (the caller's token)}, never the code;
   - commit (`studentclaims.php:50-64`) (CLAIM-R5, R6, R7).
10. Answer 200 `{"code", "url": base + "/claim/" + code, "expiresAt": StudentClaims.Stamp(expires)}` (`studentclaims.php:66-71`, `student_claims.php:30-33`). `Stamp` is `value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", InvariantCulture)` (PHP `datetime` cast, `response.php:94-102`).

**GET /admin/extra-students/{token}/claim-link** (state; `student_claims.php:92-109`, `studentclaims.php:80-99`)
- Steps 1 and 2 as the share. There is no limit (CLAIM-R11). Step 4's catch writes `student_claim.state_failed` and answers 500 "Nothing was changed" (CLAIM-R10). Steps 5 and 6 as the share.
- Then `select id, status, expires_at, claimed_by_token from classes.student_claims where extra_token = {extraToken} order by id desc limit 1`, in the same read-only transaction.
- `state = StudentClaims.AdminState(row, now)`. It is `none` with no row, or when `StateOf` is `used` or `cancelled`. `expiresAt` is set only for `valid`; `claimedByToken` only for `waiting`.
- Answer 200 `{"state", "expiresAt", "claimedByToken"}`, with nulls written (CLAIM-R9).

**GET /claims/{code}** (open; `student_claims.php:124-142`, `studentclaims.php:108-123`)
1. `limit.Allow("student_claim_inspect", caller.UserId, 60, 3600)`. If refused: 429 "Too many tries. Please wait a while and try again." (`student_claims.php:112-117`). It counts before the code is read (CLAIM-R28).
2. `try`. The catch writes `student_claim.inspect_failed` and answers 500 "Please try again" (CLAIM-R29).
3. `row = StudentClaims.ByCodeAsync(source, code)`. It is null when the code fails `^[0-9a-f]{32}\z`, or when no row has it. Null answers `{"state":"not_found","extra":null}` (CLAIM-R16).
4. `state = StateSeenBy(row, caller.Token, now)`. Anything but `valid` answers `{"state": state, "extra": null}` (CLAIM-R19).
5. The sharer's reach, read before any transaction:
   - `sharerToken = StudentClaims.TokenOfUserAsync(source, row.CreatedBy)`, from `identity.v_users` by id;
   - if the user is gone: `refused` (PHP `reachOf` finds no role);
   - else `reach = LinkReaches.OfAsync(permissions, new Caller(row.CreatedBy, sharerToken))`.
   PHP's `mayAcceptClaim` does not refuse a sharer token of 0 or below (`studentclaims.php:119`); only the accept does (`:150-153`). That split is kept.
6. If `reach` is null, or `caller.Token <= 0`: `refused` (`studentlink.php:406-409`) (CLAIM-R14, R18).
7. Short read-only transaction: `check = StudentLink.CheckAsync(tx, reach, row.ExtraToken, caller.Token)`. If `check.Status != Ok`, or `check.Member.Gender is null`: `{"state":"refused","extra":null}` (`studentlink.php:410-411, 415-418`) (CLAIM-R18).
8. Else answer `{"state":"valid","extra":{"name": PhpCast.Text(extra.Name), "classes": StudentLink.ExtraClassesAsync(...)}}` (`studentlink.php:426-433`, `:786-808`; the `text` cast turns an empty name into `0`, `PhpCast.cs:9`) (CLAIM-R17).

**POST /claims/{code}/accept** (accept; `student_claims.php:148-170`, `studentclaims.php:137-197`)
1. `limit.Allow("student_claim_accept", caller.UserId, 20, 3600)`, the same 429 text (CLAIM-R28).
2. `try`. The catch writes `student_claim.accept_failed` and answers 500 "Nothing was changed" (CLAIM-R29).
3. If `caller.Token <= 0`: `not_registered` (`studentclaims.php:139-141`), before the code (CLAIM-R14).
4. `row = ByCodeAsync`. If null: `not_found`.
5. `state = StateSeenBy(row, caller.Token, now)`. If not `valid`, that state is the outcome: `waiting` (their own) is a success; the others are refusals (CLAIM-R25, R26).
6. `sharerToken`. If missing, or 0 or below: `refused` (`studentclaims.php:150-153`).
7. `reach = LinkReaches.OfAsync(permissions, new Caller(row.CreatedBy, sharerToken))`. If null: `refused` (PHP `link` returns `forbidden`, `studentlink.php:155-158`, which `outcomeOf` makes `refused`).
8. `LinkMove.RunAsync(source, new LinkMove.Request(row.ExtraToken, caller.Token, sharerToken, [], reach, Claim: code), clock, ct)` (section 5). Its outcome maps as `outcomeOf` does (`studentclaims.php:166-178`):
   - `Ok`: `linked`.
   - `TooManyConflicts` or `RecordsChanged`: `StudentClaims.WaitAsync`.
   - `ClaimUnavailable`: `StudentClaims.UnavailableStateAsync`.
   - Anything else: `refused`.
9. `WaitAsync` runs in its own short transaction. It runs `update classes.student_claims set status = 'waiting', claimed_by_token = {member}, updated_at = {now} where code = {code}::citext and status = 'valid' and expires_at > {now}`. If one row changed, it writes `classes.student_claim_waiting` {claimId, extraToken, memberToken}, commits and returns `waiting`. Else it returns `UnavailableStateAsync` (`studentclaims.php:181-189`) (CLAIM-R24, R27).
10. `UnavailableStateAsync` reads the claim again and returns its `StateOf`. If that is not `expired`, `used`, `cancelled` or `waiting`, it returns `expired` (`studentclaims.php:192-197`).
11. `linked` and `waiting` answer 200 `{"state": ...}`. The others answer `{"detail", "code": state}` with PHP's status and text (`student_claims.php:21-28`):

| State | Status | Detail |
|---|---|---|
| `not_found` | 404 | This link was not found |
| `expired` | 410 | This link has expired. Ask for a new one. |
| `used` | 410 | This link has already been used |
| `cancelled` | 410 | This link was cancelled. Ask for a new one. |
| `refused` | 409 | This link can no longer be accepted. Ask for a new one. |
| `not_registered` | 422 | Finish registering before you accept this link |

The answer types are records in each slice, registered in `ClassesJson` (`ClaimShared`, `ClaimState`, `ClaimView` with `ClaimExtra`, `ClaimOutcome`). Refusals use `MemberLookup.Refusal` (`MemberLookup.cs:38`), the `{detail, code}` shape.

### 4. `domain/StudentClaims.cs`

Pure rules, unit tested:
- `CodePattern`, `^[0-9a-f]{32}\z`. PHP's `$` also accepts a trailing newline. The row lookup then finds nothing, so the answer is the same.
- `ExpiryOf(now)` (whole seconds plus 7 days), `Stamp`.
- `StateOf(status, expiresAt, now)`: `valid` with `expiresAt <= now` is `expired`; otherwise the stored status (`studentclaims.php:232-238`).
- `StateSeenBy(row, member, now)`: `waiting` held by someone else is `used` (`:222-229`).
- `AdminState`.
- `AcceptRefusal(state)`, the table above.
- `OutcomeOf(LinkStatus)`.

Reads and writes, on a `DbTx` or the data source:
- `ByCodeAsync`, `TokenOfUserAsync`, `NewestAsync`;
- `UseAsync(tx, code, extra, member, now)` (PHP `useClaim`: `status = 'used'`, `claimed_by_token`, `updated_at`, `where code and extra_token and status = 'valid' and expires_at > now`; true when one row changed);
- `CloseAsync(tx, extra, member, now)` (PHP `closeClaims`);
- `WaitAsync`, `UnavailableStateAsync`.

The comparison time is always the injected `TimeProvider`, never the database's `now()`, so a fixed clock can reach "expiry equals now" (CLAIM-R20).

### 5. The move, shared without a slice calling a slice

`domains/CLAUDE.md` rule 1: the claim cannot call the link slice. The move's private methods (`AdminExtraStudentLink.cs:124-291`) move to `domain/LinkMove.cs`. Their second user is the accept (rule 6).

```csharp
internal static class LinkMove
{
    internal sealed record Request(int ExtraToken, int MemberToken, int OperatorToken, IReadOnlyList<Resolution> Resolutions, LinkReach Reach, string? Claim);
    internal sealed record Outcome(LinkStatus Status, LinkPreview.Preview? Preview, IReadOnlyList<int> ClassIds);
    public static Task<Outcome> RunAsync(NpgsqlDataSource source, Request request, TimeProvider clock, CancellationToken ct);
}
```

- `RunAsync` reads the user ids (`UserIdsAsync`, today :148-152), then runs one transaction:
  - the locks of today's `PrepareAsync` (:171-190);
  - **with a claim**: `StudentClaims.UseAsync` right after the locks. False means `ClaimUnavailable` (`studentlink.php:234-237`; the hook comment at :192);
  - `StudentLink.CheckAsync`. A status other than `Ok` is returned;
  - **with a claim**: `check.Member.Gender is null` gives `MemberGenderUnknown` (`studentlink.php:243-245`);
  - the conflicts. Null gives `TooManyConflicts`;
  - `ResolvesExactly`. False gives `RecordsChanged`. The preview is built only without a claim: the claim never shows it, and PHP builds it and throws it away;
  - `ApplyAsync`, unchanged, plus, **without a claim**, `StudentClaims.CloseAsync(tx, from, to, now)` after the audit rows and before the outbox write (the hook at :233; `studentlink.php:268-270`). This is LINK-R28;
  - commit only on `Ok`; dispose (roll back) otherwise.
- The link slice keeps its guards. It maps the outcome:
  - `Ok` gives the 200 `LinkDone`;
  - `RecordsChanged` gives 409 with the preview (today :205-210);
  - anything else gives `StudentLink.Refusal(status, isLink: true)`.
  `LogLinked` stays in the slice. The accept logs the same line, `student_link.linked classCount={n}`, as PHP does for a claim (`studentlink.php:331`, in `afterCommit`).
- The move's event `classes.student_linked` names the sharer as `linkedBy`. The audit rows and the alias name the sharer too, because `OperatorToken` is the sharer's token (`studentclaims.php:155-162`) (CLAIM-R23).
- Task 2 makes this move with no behaviour change. `LinkMoveTests`, `LinkRaceTests`, `LinkReachTests` and `extra-student-link.hurl` are its guards.

### 6. Locking (CLAIM-R7, R27)

- **Share.** PHP locks the extra student's `users` row (`studentclaims.php:52-53`), the row `linkLocked` also locks (`studentlink.php:231-233`). Here the share takes `MemberLock` (7200001) on the extra student's number, one lock and nothing else. The link and the accept already take that lock for both numbers (`AdminExtraStudentLink.cs:185-188`). So two shares, a share and an accept, or a share and a link run one after the other. A single lock cannot form a cycle with the link's ordered set. The share's transaction sets `lock_timeout = '5s'` first, as the link does (`AdminExtraStudentLink.cs:171`; it applies to advisory locks), and `LinkMove` keeps the link's. A share or an accept that waits longer answers its failure text (500). So the race tests (TC-CLAIM-R7-01, R27-01) assert the wait for about 1 second and commit the held transaction well inside 5 seconds.
- **Accept.** It runs the link's whole lock set (section 5). `UseAsync` runs under them, first, and is conditional on `status = 'valid' and expires_at > now`. So a claim cancelled, used, made waiting or expired while the accept waited moves nothing (CLAIM-R27).
- **Waiting write.** It is one conditional update. It loses to any change committed before it, as PHP's does.
- **Kept from PHP (oddity O9).** The share's access check runs before its lock (`studentclaims.php:37-40` before `:50`). A share racing a link can leave a valid claim for a number that was just retired. Accepting it is then `refused` (`not_extra_student` inside the check).

### 7. LINK-R28 in the existing link

See section 5: `CloseAsync` runs in the link's transaction, after the audit rows. It sets every `valid` or `waiting` claim of the extra student to `used`, `claimed_by_token` = the member linked to, and `updated_at`. Nothing else in the link slice changes. LINK-R8 gains one exception: claim rows keep the old number in `extra_token`, as PHP keeps them. `LinkMoveTests.MemberColumnsAsync` (`LinkMoveTests.cs:284-306`) finds `classes.student_claims.extra_token` and `claimed_by_token`. Its test seeds no claim, so it still passes. The capability text of LINK-R8 is updated.

### 8. Limits, the admin record, logging (CLAIM-R11, R12, R28, R30)

- Three new buckets in `MemberRateLimit` (in memory per process, `MemberRateLimit.cs:30`): `student_claim` 30, `student_claim_inspect` 60, `student_claim_accept` 20, each an hour, keyed by `caller.UserId` as PHP (`'user' . id`). The link's `student_link` bucket is separate.
- The admin record: share and state only, as PHP (`student_claims.php:72, 96`). Open and accept write none. The recorded path holds the extra student's number, never a code (`PlatformCommands.cs:36`).
- Event log lines, `[LoggerMessage]` with the error type only:
  - `student_claim.share_failed error={ErrorType}`, `state_failed`, `inspect_failed`, `accept_failed`;
  - `student_claim.unexpected_result`;
  - on a claim's move, the link's own `student_link.linked classCount={ClassCount}` (PHP `studentlink.php:331`).
  None takes a code, name, email or number. ASP.NET's own categories log at Warning (`hosts/api/HostLogging.cs:15-17`), so no request path is written by the API. The dev and test gateway's nginx access log writes `/claims/<code>`; production has no gateway. Not checked: the production reverse proxy's access log (PHP's Apache logs the same paths).
- Outbox payloads never hold the code. Error bodies are the fixed texts above.

### 9. Catalog, gateway, `api.yaml`

`operations.csv` (auth `create`, as rows 173-174), `planned` in task 6 and `built` as each slice lands:

```
POST,/admin/extra-students/{token}/claim-link,classes,create,built
GET,/admin/extra-students/{token}/claim-link,classes,create,built
GET,/claims/{code},classes,create,built
POST,/claims/{code}/accept,classes,create,built
```

`operation-domains.csv` and `permission-map.csv` hold no link row today (checked), so none is added there.

`hosts/gateway/default.conf`, after line 194:

```
location ~ ^/admin/extra-students/[^/]+/claim-link$ { proxy_pass http://new_api; }   # classes (claim share and state)
location ~ ^/claims/[^/]+(/accept)?$ { proxy_pass http://new_api; }   # classes (claim open and accept; the code is one segment)
```

The pattern matches PHP's router, which reads `{code}` as `([^/]+)` (`index.php:323`). PHP has no other `/claims` route (`index.php:260-261`). Line 194's comment "(preview; the link is part 4)" becomes "(preview and link)".

`api.yaml`: the four operations. The 200 bodies are as in section 3. Errors:
- share and state: 401, 403 (no code, or `forbidden`), 404 `not_extra_student`, 429 (share only), 500;
- open: 401, 429, 500;
- accept: 401, 404, 409, 410, 422, 429, 500.

Each one is `{"detail"}` or `{"detail","code"}`. `expiresAt` is a local date and time with a `T` and no zone, in UTC.

### 10. Events (written in the transaction of the change)

| Event | Payload | Written by |
|---|---|---|
| `classes.student_claim_shared` | claimId, extraToken, sharedBy | POST .../claim-link |
| `classes.student_claim_waiting` | claimId, extraToken, memberToken | POST /claims/{code}/accept (records clash) |
| `classes.student_linked` (existing) | fromToken, toToken, classIds, linkedBy (the sharer on a claim) | the link, and an accept that moves |

## Feature 2: the claim link's web address (CLAIM-R31 to R33)

Per the issue's decision, PHP keeps serving the page and the app-link files on its account host. **No code is built here.** What PHP serves, read only:
- `web/.htaccess:15-17` sends `^claim/([^/]+)$` to `claim.php` (CLAIM-R32).
- `web/claim.php:14-31` is static:
  - `Cache-Control: no-store`, `<meta name="robots" content="noindex">`;
  - title "The Strong Rope app", heading "Open this link in The Strong Rope app";
  - the store badges from `app_promo.php`.
  It never reads the code (CLAIM-R31).
- `web/.well-known/assetlinks.json:1-13` hands every address on the host to the Android app.
- `web/.well-known/apple-app-site-association:6-11` lists `/join/*`, `/mcq/*`, `/link/*` and the guide, not `/claim/*` (CLAIM-R33, oddity O2).

Done means the links the new API shares carry PHP's account host:
- TC-CLAIM-R5-01 proves the link is the setting, then `/claim/`, then the code.
- `docs/deployment.md:39` (`TSR_PUBLIC_WEB_BASE`) says the production value must be `https://` plus the host (and port) of PHP's `REDIRECT_URI`, with no path. PHP builds it that way (`functions.php:1383-1398`). This repo takes the setting as written, trimming a final `/`.
- TC-CLAIM-R31-01 to R33-01 are inspections of the PHP files above. The parity stack serves only the mobile API vhost (`compose.parity.yml:87`), so they cannot be run here.
- Not checked: the production value of `REDIRECT_URI`.

## Deliberate differences from PHP

| # | Difference | Reason |
|---|---|---|
| D1 | The event log lines carry no request path and no member number. PHP's `log_event` writes the path and the session's member (`functions.php:896-908`), so its `inspect_failed`, `accept_failed` and `unexpected_result` lines carry the code | CLAIM-R30: the code is a bearer secret |
| D2 | Two outbox events (section 10); PHP writes none | the classes rule "each write writes its rows and one outbox row" (`domains/classes/CLAUDE.md`) |
| D3 | The share locks with `MemberLock` 7200001; PHP locks the `users` row | the same order of work; the link already takes this lock |
| D4 | The waiting write is a short transaction with its event; PHP's is one statement outside a transaction | the event; the conditional update is the same |
| D5 | `TSR_PUBLIC_WEB_BASE` is used as written, less a final `/`. PHP builds `https://host[:port]` from `REDIRECT_URI` | the repo's setting for every share link (`MemberParentLinkCreate.cs:85`, `ClassCards.cs:61`) |
| D6 | A claim's `records_changed` builds no preview; PHP builds one and discards it | no visible difference |
| D7 | The accept takes the link's lock set, and the person is three deletes | existing link differences (`extra-student-link.md:85`) |
| D8 | Limits are in memory per API process; PHP's are files per host | existing (`MemberRateLimit.cs:3-9`) |
| D9 | A failure in reading permissions before `try` is a host 500 (no `{"detail"}`); in PHP `can()` denies | the existing access rule (`domains/access/CLAUDE.md`, "a database error is a 500"); only the reach read inside `try` is caught |

## PHP oddities kept (one test each)

| # | Oddity | PHP | Req. | Test |
|---|---|---|---|---|
| O1 | "Finish registering" is reached only by a negative number | `auth.php:159-161`, `studentclaims.php:139` | R13, R14 | TC-CLAIM-R14-01 |
| O2 | iPhones do not open claim links in the app | `apple-app-site-association:6-11` | R33 | TC-CLAIM-R33-01 |
| O3 | A new share ends a waiting claim; an expired claim becomes `cancelled` | `studentclaims.php:54-56` | R6 | TC-CLAIM-R6-01 |
| O4 | An admin's link credits the member linked to, over the waiting member | `studentlink.php:287-293` | LINK-R28 | TC-LINK-R28-02 |
| O5 | The share's limit text says "Too many lookups" | `member_enrol.php:60` | R11 | TC-CLAIM-R11-01 |
| O6 | The state read fails with "Nothing was changed" | `student_claims.php:102` | R10 | TC-CLAIM-R10-01 |
| O7 | A waiting claim never expires | `studentclaims.php:232-238` | R25 | TC-CLAIM-R25-02 |
| O8 | A race answers `waiting` to a member whose claim is not waiting for them | `studentclaims.php:188, 196` | R27 | TC-CLAIM-R27-01 (d) |
| O9 | The share checks access before its lock, so it can leave a claim for a number just retired | `studentclaims.php:37-50` | R7 | by inspection (section 6) |
| O10 | Opening does not check the sharer's member number; accepting does | `studentclaims.php:119` against `:150-153` | R18, R21 | TC-CLAIM-R21-01 (b) |
| O11 | An empty extra-student name shows as `0` | `response.php` `text` cast | R17 | TC-CLAIM-R17-02 |
| O12 | An upper-case copy of a real code is `not_found` | `studentclaims.php:21, 210` | R16 | TC-CLAIM-R16-03 |

## Risks and rollback

- **The move's extraction.** It is the riskiest step. It is its own task with the existing link tests as guards, before any claim code.
- **The base on the synthetic stacks.** Neither the test stack (`docker-compose.test.yml:19-26`) nor the PHP parity API (`tools/parity-php/compose.parity.yml:90-99`) sets a base. So a share is 500 on both sides; the contract relies on this (CLAIM-R8; open question 1).
- **Rate limits across runs.** Each claim member makes at most 10 accepts and 12 opens a run, so two runs fit in an hour. Restart both APIs between runs, as the link already says (`docs/testing.md:36`).
- **Parallel Hurl files** (`docs/testing.md:32`). Each claim file owns its own members and claims (fixture table below). No two files change the same row. The claim rows add students to 9811, 9812 and 9814, and C11's link moves rows in them. Checked: every roster assert in `extra-student-link.hurl` filters by token (`[?(@.token==...)]`, lines 560-702 and 896-928), none counts a whole roster, and no other Hurl file names a class from 9811 to 9829.
- **Rollback.** Revert the PR. The migration only adds a table; `Down` drops it.

## Verification plan

Test cases per ISO/IEC/IEEE 29119-3. Levels:
- **Unit**: `domains/classes/api/domain/StudentClaims.Tests.cs`, `ClassesContext.Tests.cs`, `ClassesJson.Tests.cs` (`dotnet test domains/classes/api/tests`).
- **DB**: `db/tests/Claim*Tests.cs` and `LinkClaimsTests.cs` (`dotnet test db/tests`). Testcontainers, their own rows, never the fixture files.
- **Hurl**: the four shared claim files and `extra-student-link.hurl` section 14, on both sides (`tools/classes-contract.sh parity`, then `test`).
- **Inspection**: reading the code or PHP's files.

DB kit (`db/tests/ClaimKit.cs`):
- `LinkKit.SeedAsync` (admin 916400, extra 916401, member 916402, classes 916401 to 916403), plus tokens 916501 to 916599 (unused: checked in `db/tests`, `db/synthetic`, `tools`, every Hurl file).
- `LinkKit.ResetAsync` truncates `classes.student_claims`, and `LinkKit.Tables` counts it.
- Two kit builders in `ClaimKit`. `WithBase()`: the setting `TSR_PUBLIC_WEB_BASE` = `https://account.example.invalid/` (as `ClassGuideShareUrlTests.cs:23`). `WithoutBase()`: no such setting (TC-CLAIM-R8-01, R8-03's db twin, and the first half of R30-01). Both use the services hook (`MembershipTestKit.cs:21`) to replace `TimeProvider` with a movable clock (as `TestCalendarTests.cs:41`) and add the `CapturedLogs` provider (copied from `IdentityFailureTests.cs:171-210`).
- Claims are inserted as the owner with fixed codes `cdb00000000000000000000000000001` and up.
- Failures use the trigger pattern of `LinkMoveTests.cs:466-489`. Races use the held-transaction pattern of `LinkRaceTests.cs:33-56`.
- One exception to the root `CLAUDE.md` token rule (tokens 900000 and up): TC-CLAIM-R14-01 needs a negative member number, -916501, and TC-CLAIM-R21-01 (b) a negative sharer number, -916520. Each is a db-test row only, with an `.invalid` email, never in a fixture file or the seed. The synthetic guard allows it (`tools/data-load/test/require-synthetic.sh` checks emails only).

### Fixtures (Hurl, the same rows on both sides)

Added to `classes-link-fixtures.sql` on each side. The file already resets tokens 902600 to 902699 and classes 9811 to 9829 every run. Free ranges, checked by grep over `db/tests`, `db/synthetic`, `tools`, `domains/*/spec/tests`:
- tokens 902670 to 902690 and 902692 to 902698 (902691 and 902699 are used);
- `class_students` ids 982578 to 982592 (982578 to 982589 appear nowhere; 98259x appears only in `db/synthetic/lectures/lectures.ndjson`, another kind of id);
- codes `c1a1...` (no match anywhere).

Claim ids are not fixed. Rows are inserted oldest first, so the newest is the last inserted.
- Emails: `lk.<token>@example.invalid` for members; the extra students' stand-in `<token>@thestrongrope.com`, as the file does today.
- `created_by` is `(select id from identity.users where token = T)` on the new side, and `(SELECT id FROM users WHERE token = T)` on PHP.
- Valid expiry: new `date_trunc('second', now() at time zone 'UTC') + interval '3 days'` written as timestamptz `at time zone 'UTC'`; PHP `UTC_TIMESTAMP() + INTERVAL 3 DAY`. Expired: minus 1 day.
- The reset adds:
  - `DELETE FROM classes.student_claims WHERE extra_token BETWEEN 902600 AND 902699` (PHP `student_claims`);
  - the admin-log delete widened to `token BETWEEN 902601 AND 902617 OR token = 902678`;
  - on the new side, the outbox delete of the two claim events whose `extraToken` is in range.

Members (gender '1' unless said), with the alias in `tools/classes-contract.sh`:

| Token | Alias | What | Used by |
|---|---|---|---|
| 902671 | `cl_m1` | accepts C11 (linked) | claim-accept |
| 902672 | `cl_m2` | holds a row in 9811 (982581): clashes with 902682 | claim-accept |
| 902673 | `cl_m3` | the refused and spent accepts | claim-accept |
| 902674 | `cl_nog` | no gender | claim-accept, claim-inspect (reads only) |
| 902675 | `cl_lady` | gender '2' | claim-accept, claim-inspect (reads only) |
| 902676 | `cl_m6` | the opener | claim-inspect |
| 902677 | | holds the waiting claims C26 and C33 (no sign-in) | |
| 902678 | `cl_coord0` | role 5, no class (new: `user_roles` 5, no rule; PHP: `roleid` 5, no `class_access` row) | share, state |
| 902679 | | linked to by section 14 (no sign-in) | link section 14 |
| 902670 | | linked to by section 14 (no sign-in) | link section 14 |

Extra students (gents '1' unless said) and claims (sharer `lk_op1` 902601 unless said):

| Token | Rows | Claims (code `c1a1` + 26 zeros + the number) | File |
|---|---|---|---|
| 902681 | 9811 current (982578), 9812 removed (982579) | C11 valid | claim-accept |
| 902682 | 9811 (982580) | C12 valid | claim-accept |
| 902683 | 9811 (982582) | C13 valid | claim-accept |
| 902689 | none; holds a guardian link, as 902652 does (a blocker) | C14 valid | claim-accept |
| 902685 | 9811 (982586) | C15 valid, sharer `lk_plain` 902614 (no link permission) | claim-accept |
| 902686 | 9811 (982587) | C17 cancelled, C18 used (by 902671), then C16 valid but expired (newest) | claim-accept, state (reads) |
| 902692 | 9811 (982590) | C19 valid, sharer `lk_coord` 902613 (class 9811) | claim-accept |
| 902684 | 9811 current (982583), 9812 removed (982584), 9814 (closed class) current (982585) | C21 valid, sharer `lk_coord` | claim-inspect |
| 902690 | none | C23 cancelled, C24 used (by 902671), C25 waiting (902676), C26 waiting (902677), C22 valid but expired | claim-inspect |
| 902693 | none | none | state |
| 902694 | 9811 (982592) | C28 cancelled, then C27 valid | state |
| 902695 | none | C29 valid, then C30 used (newest) | state |
| 902696 | none | C33 waiting (902677) | state |
| 902697 | ladies, 9813 (982591) | none | state, share |
| 902698 | none | none | share |
| 902687 | 9811 (982588) | C31 valid | link section 14 |
| 902688 | 9811 (982589) | C32 waiting (902677) | link section 14 |

C20 (`c1a1...20`) is a code no row holds.

Holdings (both sides):
- `link_pairs` gains (902681, 902671), (902687, 902679), (902688, 902670).
- A twelfth block prints one line per claim of extra students 902670 to 902698, by code: `claim code=<code> extra=<t> status=<s> claimed_by=<t|null> by=<sharer token>`. The sharer is printed as a token, because user ids differ by side; no time is printed.

Calls per alias: `lk_op1` 5 link-bucket calls (3 today plus 2), 4 shares, 12 state reads; `cl_m3` 8 accepts and 1 open; `cl_m6` 9 opens.

### How the two sides are compared when values differ (CLAIM-Q1)

- No Hurl share succeeds (the base is unset on both sides), so no random code or expiry reaches a Hurl assert.
- Fixture codes are fixed and the same on both sides, so opening, accepting and the state read compare by value. The holdings files compare what each person and claim holds afterwards.
- The state read's `expiresAt` is compared by form only: `matches "^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}$"`.
- The successful share is checked on the new side only (TC-CLAIM-R5-01): code by form, `url` by value from the code, expiry exactly 7 days after a fixed clock. PHP's form is by inspection (`studentclaims.php:47-71`, `student_claims.php:30-33`).
- Open question 1 asks whether to set a synthetic base on both stacks. If yes, Hurl adds:
  - `$.code` `matches "^[0-9a-f]{32}$"`;
  - `$.url` `matches "^https://[^/]+/claim/[0-9a-f]{32}$"`;
  - `$.expiresAt` `toDate "%Y-%m-%dT%H:%M:%S" daysAfterNow == 6`.
  Hurl 8.1.0 is installed; Not checked that `daysAfterNow` rounds down as assumed.

### Test cases

"Fails first" says why the case fails before its task builds the behaviour. In tasks 8 to 11 every route answers the 501 placeholder after sign-in. Regression guards pass already and must keep passing.

| Case | Covers | Level | Given / When / Then | Fails first because |
|---|---|---|---|---|
| TC-CLAIM-X-01 | table | Unit | Given `ClassesContextTests.Expected` with `student_claims`. When the model is read. Then the tables equal the list | the entity does not exist |
| TC-CLAIM-X-02 | routes | Unit | Given the four catalog rows. When `RouteSurfaceTests` and `GatewayTests.Every_catalog_path_reaches_the_new_api` run. Then every row is routed and reaches the new API | rows exist before `Planned.cs` and the gateway blocks |
| TC-CLAIM-X-03 | JSON | Unit | Given each answer and event type. When it is written with reflection off. Then the JSON is the expected text | the types are not registered |
| TC-CLAIM-X-04 | table | DB `ClaimTableTests` | Given the migrated database. When the columns, keys and checks are read, and a row is written as the API role. Then the nine columns, types, nulls and defaults are as section 2; the primary key is `id`; `code` is unique; `status 'expired'` and a 33-character code are refused (check violation); the API role can select, insert and update | no table |
| TC-CLAIM-X-05 | pool | DB `ClaimAcceptTests` | Given a data source of one connection. When each of the four routes runs once (share 200, state 200, open valid, accept linked). Then none hangs | 501; a path holding two connections would time out |
| TC-CLAIM-R1-01 | R1 | DB `ClaimShareTests` | Given no sign-in, then a member with no role. When they share and read the state for 916401. Then 401 "Not authenticated"; then 403 body exactly `{"detail":"You do not have permission to do that"}`; no `admin_access_log` row and no claim | 401 passes on the placeholder (guard); the 403 is 501 |
| TC-CLAIM-R1-02 | R1 | Hurl share, state | When signed out, and `lk_plain`, share and read 902697. Then 401; then 403 with no `code` | 501 on the new side |
| TC-CLAIM-R2-01 | R2, R11, R12 | DB `ClaimShareTests` | Given role 5 with no class access rule. When it shares and reads the state. Then 403 `{"detail":"You do not have permission to do that","code":"forbidden"}`, one admin row each, no claim. When it shares 29 more times. Then the 30th further share is 429: the forbidden share counted | 501 |
| TC-CLAIM-R2-02 | R2 | Hurl share, state | When `cl_coord0` shares and reads 902697. Then 403 code `forbidden` | 501 |
| TC-CLAIM-R3-01 | R3 | DB `ClaimShareTests` (TestCases) | When the super admin shares and reads with token `abc`, `0`, `-5`, `%20916401`, 19 digits, an unknown 916598, the member 916402, a number two accounts hold, an extra student who signed in, one with a real email, one with a sign-in identity. Then each is 404 `{"detail":"This student is not an extra student","code":"not_extra_student"}` and no claim exists | 501 |
| TC-CLAIM-R3-02 | R3 | Hurl share, state | When `lk_op1` shares and reads 902671 (a member), `12a`, `0`. Then 404 `not_extra_student` | 501 |
| TC-CLAIM-R4-01 | R4 | DB `ClaimShareTests` (TestCases) | Given classes A, B (gents), D (ladies); a coordinator rule over A; each extra student added with the gender its row names (`LinkKit`'s default is none), a role 5 row's extra with gender '1' unless it says none. When each operator shares. Then 200: role 3 for a gents extra, role 4 for a ladies extra, role 5 for an extra in A, role 1 for an extra with no gender. And 404 `not_extra_student`: role 3 for a ladies or no-gender extra, role 4 for a gents one, role 5 for an extra in B, removed from A, or with no gender in A | 501 |
| TC-CLAIM-R4-02 | R4 | Hurl state | When `lk_gadmin` reads 902697 (ladies), `lk_ladmin` reads 902697, `lk_coord` reads 902694 (in 9811) and 902697. Then 404, 200 `none`, 200 `valid`, 404 | 501 |
| TC-CLAIM-R5-01 | R5, R31 | DB `ClaimShareTests` | Given the base `https://account.example.invalid/` and a clock at 2026-12-03T10:15:30.789Z. When the super admin shares 916401. Then 200 with exactly the keys `code`, `url`, `expiresAt`; `code` matches `^[0-9a-f]{32}$`; `url` is `https://account.example.invalid/claim/` + code; `expiresAt` is `2026-12-10T10:15:30`; the row is `valid`, extra 916401, `created_by` the admin's user id, `expires_at` 2026-12-10 10:15:30+00, `claimed_by_token` null | 501 |
| TC-CLAIM-R5-02 | R5 | DB `ClaimShareTests` | When two shares of 916401 are made. Then the two codes differ | 501 |
| TC-CLAIM-R5-03 | R5, R20 | Unit | `ExpiryOf(2026-12-03T10:15:30.789Z)` is 2026-12-10T10:15:30Z. `Stamp` of it is `2026-12-10T10:15:30`. `Stamp` of a +05:30 value writes its UTC time | no rule |
| TC-CLAIM-R6-01 | R6, O3 | DB `ClaimShareTests` | Given claims of 916401: A valid, B waiting, C used, D valid but expired. When the super admin shares. Then A, B, D are `cancelled` with `updated_at` set; C stays `used`; one `valid` row is new; exactly one claim is open; one outbox `classes.student_claim_shared` whose payload has no code. When D's code is opened. Then `cancelled` | 501 |
| TC-CLAIM-R7-01 | R7 | DB `ClaimRaceTests` | Given a held transaction holding `pg_advisory_xact_lock(7200001, 916401)`. When two shares start. Then both wait (timeout assert). When the hold commits. Then both are 200, one claim `valid` and one `cancelled` | without the lock neither waits and both stay valid |
| TC-CLAIM-R8-01 | R8, R30 | DB `ClaimFailureTests` | Given no base setting and a valid claim of 916401. When the super admin shares. Then 500 `{"detail":"Nothing was changed"}`; the claim is still valid; no new row; the log has `student_claim.unexpected_result` | 501 |
| TC-CLAIM-R8-02 | R8, R30 | DB `ClaimFailureTests` | Given the base, a valid claim, and a trigger failing inserts into `classes.student_claims`. When the super admin shares. Then 500 "Nothing was changed"; the old claim is still valid (the cancel rolled back); no outbox row; the log has `student_claim.share_failed` with the type only | 501 |
| TC-CLAIM-R8-03 | R8 | Hurl share | When `lk_op1` shares 902698. Then 500 "Nothing was changed". When it reads 902698. Then 200 `none` | 501 |
| TC-CLAIM-R9-01 | R9 | DB `ClaimStateTests` (TestCases) | Given the newest claim of 916401 is: none; valid (expiry E); valid but expired; waiting by 916402; used (an older one valid); cancelled. When the super admin reads. Then the body is exactly `{"state":"none","expiresAt":null,"claimedByToken":null}`, `{"state":"valid","expiresAt":"<E>","claimedByToken":null}`, `expired`, `{"state":"waiting","expiresAt":null,"claimedByToken":916402}`, `none`, `none`; the claims' snapshot is unchanged | 501 |
| TC-CLAIM-R9-02 | R9 | Hurl state | When `lk_op1` reads 902693, 902694, 902686, 902695, 902696. Then `none`; `valid` with `expiresAt` by form; `expired`; `none`; `waiting` with `claimedByToken` 902677 | 501 |
| TC-CLAIM-R10-01 | R10, O6, R30 | DB `ClaimFailureTests` | Given `classes.student_claims` renamed by the owner (restored in TearDown). When the state is read. Then 500 `{"detail":"Nothing was changed"}`; the log has `student_claim.state_failed` | 501 |
| TC-CLAIM-R11-01 | R11, R12, O5 | DB `ClaimShareTests` | Given one operator. When it makes 30 previews of the link, then 30 shares (10 for an unknown number), then one more share, then 31 state reads. Then the shares are 200 or 404, the 31st share is 429 `{"detail":"Too many lookups. Please wait a while and try again."}` with no new claim but with its admin row, and every state read is 200 | 501 |
| TC-CLAIM-R12-01 | R12 | DB `ClaimShareTests` | When the super admin shares and reads 916401, and shares an unknown number. Then three admin rows with paths `/admin/extra-students/916401/claim-link` and the unknown number's | 501 |
| TC-CLAIM-R12-02 | R12 | DB `ClaimFailureTests` | Given a trigger failing inserts into `platform.admin_access_log`. When the super admin shares and reads. Then 200 and 200, and the claim exists | 501 |
| TC-LINK-R28-01 | LINK-R28 | DB `LinkClaimsTests` | Given claims of 916401: cancelled, used (by 916403), valid. When the super admin links 916401 to 916402. Then 200; the valid claim is `used` by 916402 with `updated_at` moved; the other two are unchanged | the link leaves the claim valid |
| TC-LINK-R28-02 | LINK-R28, O4 | DB `LinkClaimsTests` | Given a claim waiting for 916403. When 916401 is linked to 916402. Then the claim is `used`, `claimed_by_token` 916402 | as above |
| TC-LINK-R28-03 | LINK-R28 | DB `LinkClaimsTests` | Given a valid claim and a link refused with `records_changed`. Then the claim is unchanged | guard: passes before and after; pins that the close is in the transaction |
| TC-LINK-R28-04 | LINK-R28, Q1 | Hurl link section 14, holdings | When `lk_op1` links 902687 to 902679 and 902688 to 902670 (`{"resolutions": []}`). Then 200 each; the holdings show C31 `used` by 902679 and C32 `used` by 902670 on both sides | the new side leaves both open |
| TC-CLAIM-R13-01 | R13 | DB `ClaimOpenTests` | When open and accept are called signed out, and by a `users` row with token 0. Then 401 "Not authenticated", then 403 "Registration incomplete" | guard: the placeholder's `RequireMember()` finds the existing token-0 row and gives the same 403 (`CallerMiddleware.cs:65-96`, the non-creating path) |
| TC-CLAIM-R13-02 | R13 | Hurl inspect, accept | When signed out, C21 is opened and C11 accepted. Then 401 | guard on the new side (placeholder) |
| TC-CLAIM-R14-01 | R14, O1 | DB `ClaimOpenTests` | Given a member with token -916501 (email `cl.neg@example.invalid`), signed in. When they accept a valid claim, and accept `zz`. Then 422 `{"detail":"Finish registering before you accept this link","code":"not_registered"}` both times (before the code). When they open the valid claim. Then `{"state":"refused","extra":null}`; an expired one: `expired` | 501 |
| TC-CLAIM-R15-01 | R15 | DB `ClaimAcceptTests` | Given a claim of 916401 shared "for" 916402. When 916403 (gents, in reach) accepts. Then `linked` to 916403. The table has no column naming an intended member (X-04) | 501 |
| TC-CLAIM-R16-01 | R16 | Unit | `CodePattern`: 32 lower hex accepted; 31, 33, upper case, `g`, an Arabic-Indic digit, a leading space and a trailing newline refused | no rule |
| TC-CLAIM-R16-02 | R16 | Hurl inspect, accept | When `cl_m6` opens C20 and `abc`. Then 200 `{"state":"not_found","extra":null}`. When `cl_m3` accepts C20. Then 404 `{"detail":"This link was not found","code":"not_found"}` | 501 |
| TC-CLAIM-R16-03 | R16, O12 | DB `ClaimOpenTests`; Hurl inspect | When the upper-case copy of a valid code is opened and accepted. Then `not_found` (the column is citext: without the pattern check it would match). Hurl: `cl_m6` opens `C1A1...21`: `not_found` | 501 |
| TC-CLAIM-R17-01 | R17 | Hurl inspect | When `cl_m6` opens C21. Then `state` `valid`; `extra.name` 902684's name; `extra.classes` in code order: 9811 `current` true, 9812 (removed) false, 9814 (closed class) false; each with `id`, `code`, `name`, `current` only | 501 |
| TC-CLAIM-R17-02 | R17, O11 | DB `ClaimOpenTests` | Given an extra student in 51 classes, then one with an empty name. When a member in reach opens. Then 50 classes, and `name` is `0`; the claims and both people are unchanged | 501 |
| TC-CLAIM-R18-01 | R18 | Hurl inspect | When `cl_lady` and `cl_nog` open C21. Then `{"state":"refused","extra":null}` | 501 |
| TC-CLAIM-R18-02 | R18 | DB `ClaimOpenTests` (TestCases) | Given a valid claim. When the member opens after: the sharer's role is removed; the extra student signed in; the extra holds a blocker; the member's number is held by two accounts; the member's number is an old number; the extra was ever in a ladies class. Then `refused`, `extra` null | 501 |
| TC-CLAIM-R19-01 | R19 | Hurl inspect | When `cl_m6` opens C22, C23, C24, C25, C26. Then `expired`, `cancelled`, `used`, `waiting`, `used`; `extra` null each | 501 |
| TC-CLAIM-R20-01 | R20 | Unit | `StateOf("valid", T, T)` is `expired`; `StateOf("valid", T, T - 1 ms)` is `valid`; `waiting` past T stays `waiting` | no rule |
| TC-CLAIM-R20-02 | R20 | DB `ClaimOpenTests` | Given a claim expiring at T and a movable clock. When the clock is T-1s: open `valid`, state `valid`. When it is T: open `expired`, state `expired`, accept 410 `expired`; nothing moves | 501 |
| TC-CLAIM-R21-01 | R21, O10 | DB `ClaimAcceptTests` (TestCases) | Given a valid claim by the super admin (by a coordinator whose rule covers class A for h, i; by a gents admin for j, k; by the super admin for n; wherever the sharer is not the super admin the extra student is added with gender '1' and is in class A, because `LinkKit.SeedAsync` gives no gender, `db/tests/LinkKit.cs:57,66`). When a member accepts after: (a) the sharer's role is removed; (b) the sharer's token is set to -916520, a db-test row only (the role still applies: only token 0 holds nothing, `permissions.php:442-443`, `Permissions.cs:123`; so opening still answers `valid`, O10); (c) the sharer's account is deleted; (d) the extra signed in; (e) the extra got a real email; (f) the extra got a sign-in identity; (g) the extra holds a blocker; (h) the extra left the coordinator's class; (i) the coordinator's member is gender 2; (j) the extra's gender is changed to 2; (k) cleared; (l) the member's number is held by two accounts; (m) the member's number is an old number; (n) the member has no gender (super admin sharer); (o) the extra was ever in a ladies class. Then 409 `{"detail":"This link can no longer be accepted. Ask for a new one.","code":"refused"}`; the claim is still `valid`; `LinkKit.SnapshotAsync` is unchanged | 501 |
| TC-CLAIM-R21-02 | R21 | Hurl accept | When `cl_nog` accepts C13, `cl_m3` C14 (blocker) and C15 (sharer without permission), `cl_lady` C19 (coordinator). Then 409 `refused` each. When `lk_op1` reads 902689. Then `valid` (the claim was left valid) | 501 |
| TC-CLAIM-R21-03 | R21 | DB `ClaimAcceptTests` | Given a claim shared by the super admin, a member with no gender and 501 conflicts with the extra student. When they accept. Then 409 `refused`, not `waiting` (the gender check comes before the conflicts) | 501 |
| TC-CLAIM-R21-04 | R21 | Inspection | "The member is the extra student" and "the member is another extra student" cannot be reached by a signed-in caller: sign-in gives the account a sign-in identity, and an extra student has none (`ExtraStudent.Is`). The check is `StudentLink.CheckAsync`, proved by `LinkMoveTests` `same_student` and `member_is_extra_student` (`LinkMoveTests.cs:439-441`) | |
| TC-CLAIM-R22-01 | R22 | DB `ClaimAcceptTests` | Given an extra student with no conflict with the member, holding a class row, attendance, a registration, an event registration, a quiz submission and answer, a transfer and an inbox row. When the member accepts. Then 200 `{"state":"linked"}`; the rows equal those an admin's link of the same seed leaves (the test seeds, links as the admin and lists the rows, resets, seeds again, accepts and lists again; the listing is `LinkMoveTests.RowsAsync`, `LinkMoveTests.cs:112`, moved to `LinkKit` in task 10 because it is private today); the extra student's account is gone; the claim is `used` by the member | 501 |
| TC-CLAIM-R22-02 | R22, R23, Q1 | Hurl accept, holdings | When `cl_m1` accepts C11. Then 200 `{"state":"linked"}`. When `cl_m1` opens C11. Then `used`; accepts again: 410 `used`. When `lk_op1` reads 902681. Then 404 `not_extra_student`. Holdings pair 902681 to 902671: the moved rows, alias `linked_by=902601`, audit `by=902601`, claim C11 `used` by 902671, equal on both sides | 501 |
| TC-CLAIM-R23-01 | R23 | DB `ClaimAcceptTests` | Given an extra student of gender '1' in class A, a member of gender '1', and a claim shared by coordinator 916510 (role 5, a class access rule covering A). When member 916402 accepts. Then `linked`. Then the audit rows' `performed_by`, the alias's `linked_by` and the event's `linkedBy` are 916510; the claim's `claimed_by_token` is 916402 | 501 |
| TC-CLAIM-R24-01 | R24 | DB `ClaimAcceptTests` | Given the extra student and the member both in class A (one conflict). When the member accepts. Then 200 `{"state":"waiting"}`; the snapshot is unchanged; the claim is `waiting`, `claimed_by_token` the member; one outbox `classes.student_claim_waiting` without the code | 501 |
| TC-CLAIM-R24-02 | R24 | DB `ClaimAcceptTests` | Given 501 shared sessions (the setup of `LinkMoveTests.More_than_500_conflicts_refuse_the_link`). When the member accepts. Then `waiting` | 501 |
| TC-CLAIM-R24-03 | R24 | Hurl accept | When `cl_m2` accepts C12. Then 200 `{"state":"waiting"}` | 501 |
| TC-CLAIM-R25-01 | R25, R19 | Hurl accept | After R24-03: `cl_m2` accepts C12 again: 200 `waiting`; `cl_m3` accepts C12: 410 `{"detail":"This link has already been used","code":"used"}`; `cl_m3` opens C12: `used`; `cl_m2` opens C12: `waiting`; `lk_op1` reads 902682: `waiting`, `claimedByToken` 902672 | 501 |
| TC-CLAIM-R25-02 | R25, O7 | DB `ClaimAcceptTests` | Given a claim waiting for the member with `expires_at` a day past. When the member accepts, opens, and the admin reads. Then `waiting`, `waiting`, `waiting`; nothing changes | 501 |
| TC-CLAIM-R26-01 | R26 | Hurl accept | When `cl_m3` accepts C16, C17, C18. Then 410 with `expired` "This link has expired. Ask for a new one.", `cancelled` "This link was cancelled. Ask for a new one.", `used` "This link has already been used" | 501 |
| TC-CLAIM-R26-02 | R26 | DB `ClaimAcceptTests` (TestCases) | The same three states: the exact bodies; the snapshot and the claim are unchanged | 501 |
| TC-CLAIM-R27-01 | R27, O8 | DB `ClaimRaceTests` (TestCases) | Given a valid claim and a held transaction holding `pg_advisory_xact_lock(7200001, extra)`. When the member accepts. Then it waits. When the held transaction (a) cancels the claim, (b) sets `expires_at` a day past, (c) marks it `used` by another, (d) marks it `waiting` for another, then commits. Then (a) 410 `cancelled`, (b) 410 `expired`, (c) 410 `used`, (d) 200 `waiting`; no record moved; the claim is as the held transaction left it | an accept that trusts its first read links on a dead claim |
| TC-CLAIM-R27-02 | R27 | Inspection | `WaitAsync`'s update is conditional on `status = 'valid' and expires_at > now`, and falls back to `UnavailableStateAsync` (section 3 step 9); the window between the move's rollback and that update cannot be held open by a test | |
| TC-CLAIM-R28-01 | R28 | DB `ClaimOpenTests` | When one member opens `x` 60 times, then once more. Then 60 answers `not_found`, the 61st 429 `{"detail":"Too many tries. Please wait a while and try again."}`. When they accept `x` 20 times, then a valid claim. Then 20 answers 404, the 21st 429, and the claim is still `valid` | 501 |
| TC-CLAIM-R29-01 | R29, R30 | DB `ClaimFailureTests` | Given a trigger failing the outbox insert of `classes.student_linked`. When the member accepts (no conflict). Then 500 `{"detail":"Nothing was changed"}`; both people, their records and the claim (`valid`) are as before; the log has `student_claim.accept_failed` | 501 |
| TC-CLAIM-R29-02 | R29, R30 | DB `ClaimFailureTests` | Given `classes.student_claims` renamed. When a claim is opened. Then 500 `{"detail":"Please try again"}`; the log has `student_claim.inspect_failed` | 501 |
| TC-CLAIM-R29-03 | R29 | DB `ClaimFailureTests` | Given one conflict and a trigger failing updates to `status = 'waiting'`. When the member accepts. Then 500 "Nothing was changed"; the claim is `valid`; no record moved | 501 |
| TC-CLAIM-R30-01 | R30 | DB `ClaimFailureTests` | One test method that runs its own steps and depends on no other test (each db test builds a new kit in `[SetUp]`, and NUnit promises no order). With a kit that has no base: the share of R8-01. With a kit that has the base: the failing share of R8-02, the failing state read, open and accept (the triggers of R10-01 and R29-01 to R29-03), then one success of each route. Then no captured log line of either kit holds the code, the extra student's or member's name, email or number as text | 501 |
| TC-CLAIM-R30-02 | R30 | Inspection | Every `[LoggerMessage]` of the four slices and `LinkMove` takes only an error type or a count; the two event payloads hold no code (also asserted in R6-01 and R24-01); every error body is a fixed text (asserted by every refusal case) | |
| TC-CLAIM-Q1-01 | Q1 | Hurl | `tools/classes-contract.sh parity`, then `test`: every claim file and section 14 pass on both sides | the new side answers 501 |
| TC-CLAIM-Q1-02 | Q1 | Holdings | `diff build/test/link-holdings.txt build/parity-php/link-holdings.txt` prints nothing, the claim block included | the new side's claims differ |
| TC-CLAIM-R31-01 | R31 | Inspection | `web/claim.php:14-31`: no-store, noindex, the title, the heading, the text, the badges; it reads no code. With R5-01 (the link is the base, then `/claim/`, then the code) and the deployment row, the new API's links reach it | |
| TC-CLAIM-R32-01 | R32 | Inspection | `web/.htaccess:17`: `^claim/([^/]+)$` only | |
| TC-CLAIM-R33-01 | R33, O2 | Inspection | `assetlinks.json:3` `handle_all_urls`; `apple-app-site-association:6-11` without `/claim/*` | |

Regression guards (pass before, must still pass): TC-CLAIM-R13-01, R13-02, TC-LINK-R28-03, the 401 half of R1-01, every existing `Link*Tests` class, `extra-student-link.hurl` sections 1 to 13, and the holdings diff for the eight existing pairs. Every other runnable case must fail on its assertion first, after task 6 has made the routes answer 501.

### Traceability

| Requirement | Test cases |
|---|---|
| CLAIM-R1 | R1-01, R1-02 |
| CLAIM-R2 | R2-01, R2-02 |
| CLAIM-R3 | R3-01, R3-02 |
| CLAIM-R4 | R4-01, R4-02 |
| CLAIM-R5 | R5-01, R5-02, R5-03 |
| CLAIM-R6 | R6-01 |
| CLAIM-R7 | R7-01 |
| CLAIM-R8 | R8-01, R8-02, R8-03 |
| CLAIM-R9 | R9-01, R9-02 |
| CLAIM-R10 | R10-01 |
| CLAIM-R11 | R2-01, R11-01 |
| CLAIM-R12 | R2-01, R11-01, R12-01, R12-02 |
| LINK-R28 | TC-LINK-R28-01, TC-LINK-R28-02, TC-LINK-R28-03, TC-LINK-R28-04 |
| CLAIM-R13 | R13-01, R13-02 |
| CLAIM-R14 | R14-01 |
| CLAIM-R15 | R15-01 |
| CLAIM-R16 | R16-01, R16-02, R16-03 |
| CLAIM-R17 | R17-01, R17-02 |
| CLAIM-R18 | R18-01, R18-02 |
| CLAIM-R19 | R19-01, R25-01 |
| CLAIM-R20 | R5-03, R20-01, R20-02 |
| CLAIM-R21 | R21-01, R21-02, R21-03, R21-04 |
| CLAIM-R22 | R22-01, R22-02 |
| CLAIM-R23 | R22-02, R23-01 |
| CLAIM-R24 | R24-01, R24-02, R24-03 |
| CLAIM-R25 | R25-01, R25-02 |
| CLAIM-R26 | R26-01, R26-02 |
| CLAIM-R27 | R27-01, R27-02 |
| CLAIM-R28 | R28-01 |
| CLAIM-R29 | R29-01, R29-02, R29-03 |
| CLAIM-R30 | R8-01, R8-02, R10-01, R29-01, R29-02, R30-01, R30-02 |
| CLAIM-R31 | R5-01, R31-01 |
| CLAIM-R32 | R32-01 |
| CLAIM-R33 | R33-01 |
| CLAIM-Q1 | Q1-01, Q1-02, R22-02, TC-LINK-R28-04 |
| Repo rules (table, routes, JSON, pool) | X-01 to X-05 |

The gates ("Done means"):
- [ ] `dotnet build TsrApp.slnx` has zero warnings.
- [ ] `dotnet test domains/classes/api/tests` and `dotnet test hosts/api/tests` pass.
- [ ] `dotnet test db/tests` passes, at least `Claim*`, `LinkClaims`, every `Link*` class and `PlannedRoutesTests`.
- [ ] `tools/classes-contract.sh parity` passes, then `tools/classes-contract.sh test`; the two `link-holdings.txt` files are identical.
- [ ] `flutter analyze hosts/app shared/app domains/platform/app` is clean (no Flutter change expected).

## Living documents

- New `domains/classes/capabilities/claim-link.md` from `docs/templates/capability.md`:
  - CLAIM-R1 to R33 and Q1 with their tests;
  - §5 who may share (the link's reach) and who may accept (the sharer's reach, as it is now, plus a known gender);
  - §6 the four routes, the gateway lines, the two events, PHP serving the page and the app-link files;
  - §7 the table;
  - §8 D1 to D9;
  - §9 the oddities O1 to O12, the test gaps (the share's success is not compared on PHP; R21-04, R27-02, O9 by inspection), and open question 1.
- `domains/classes/capabilities/extra-student-link.md`:
  - status "built" (line 3);
  - out of scope without the claims (line 11);
  - add LINK-R28;
  - LINK-R8's exception for claim rows (line 23);
  - §6 gateway without "claim-link stays on PHP" (line 60);
  - §9 differences without "claims are not closed" (line 85).
- `domains/classes/CLAUDE.md`:
  - `admin-*` count 17 to 19, and two `claim-*` slices;
  - the table list (17 tables);
  - the Settings row (`TSR_PUBLIC_WEB_BASE` is read by the share too);
  - the advisory-lock row (7200001 also taken by the share);
  - the two events;
  - "Where things are" (`StudentClaims.cs`, `LinkMove.cs`, the claim tests and Hurl files, the claim fixtures).
- `docs/status.md`: the four routes built, the catalog count (+4); "claim links" leaves the not-ported list (line 62).
- `docs/testing.md:36`: the claim files share the link fixtures and their restart note (accept 20 and open 60 an hour per member).
- `docs/deployment.md:39`: the production value of `TSR_PUBLIC_WEB_BASE` (feature 2).
- `docs/specs/capability-map/README.md`: the claim link row (Not checked whether a row exists for the extra-student link).

## Tasks

Feature 1:
- [x] 1. Preconditions, read only. The PHP checkout is `develop` at `79e269e9` or later. Check that `tsr_synth` has `student_claims` (`SHOW TABLES LIKE 'student_claims'`). Likely present: the 2 Dec parity run passed PHP links that call `closeClaims` (`build/classes-parity.log`). Not checked. If missing, ask Asif before applying `migrations/2026_11_29_student_claims.sql` to it.
- [x] 2. Move the move, no behaviour change: `domain/LinkMove.cs` from `AdminExtraStudentLink.cs:124-291`; the slice maps the outcome; the type paths in `ClassesJson.cs:55-58` and `ClassesJson.Tests.cs:38`. No new test. Gates: `dotnet test domains/classes/api/tests`, `dotnet test db/tests --filter Link`, `tools/classes-contract.sh test` (link file unchanged).
- [x] 3. The table:
  - TC-CLAIM-X-01 (edit `Expected`) and `db/tests/ClaimTableTests.cs` (X-04): see them fail;
  - the entity, the context, the migration (the command in section 2);
  - `LinkKit` truncates and counts `classes.student_claims`.
  Green.
- [x] 4. Pure rules: `StudentClaims.Tests.cs` (R5-03, R16-01, R20-01, plus `AdminState`, `AcceptRefusal` and `OutcomeOf` tables) against a `StudentClaims` that compiles with no rule; see them fail; write the rules.
- [x] 5. LINK-R28: `db/tests/LinkClaimsTests.cs` (LINK-R28-01 to 03); see 01 and 02 fail; `StudentClaims.CloseAsync` and its call in `LinkMove` without a claim. `db/tests --filter Link` green.
- [x] 6. The routes as placeholders:
  - the four catalog rows as `planned` (see X-02 fail);
  - `domains/classes/api/Planned.cs` mapping them, registered in `ClassesModule`;
  - the two gateway blocks;
  - `api.yaml`.
  `hosts/api/tests` green.
- [ ] 7a. Fixtures: the claim rows in both `classes-link-fixtures.sql` files (header map, the reset lines); the eight aliases; the holdings pairs and claim block on both sides. `tools/classes-contract.sh parity --prepare` and `test --prepare` both load cleanly.
- [ ] 7b. PHP first: the four claim Hurl files, and section 14 of `extra-student-link.hurl` with its header's call counts (`lk_op1` plus 2). `tools/classes-contract.sh parity` passes. Name in the PR any expected value PHP corrected.
- [ ] 8. Share and state tests: `ClaimKit.cs`, `ClaimShareTests.cs`, `ClaimStateTests.cs`, `ClaimRaceTests.cs` with R7-01 only, the share and state cases of `ClaimFailureTests.cs`. See each fail on 501 (R13 guards pass).
- [ ] 9. Share and state slices:
  - `StudentLink.ClaimAccessAsync`, `StudentClaims` reads;
  - the two slices, their JSON registrations (X-03), their catalog rows `built`, their lines out of `Planned.cs`.
  Task 8's tests green; R7-01 green.
- [ ] 10. Open and accept tests: `ClaimOpenTests.cs`, `ClaimAcceptTests.cs`, `ClaimRaceTests.cs` (R27-01), the rest of `ClaimFailureTests.cs` (R29, R30-01), X-05; `LinkMoveTests.RowsAsync` moves to `LinkKit` (for R22-01; `LinkMoveTests` stays green). See each fail on 501.
- [ ] 11a. The open slice: the sharer's reach, the view. The open cases green.
- [ ] 11b. The accept:
  - `LinkMove` with a claim (`UseAsync`, `MemberGenderUnknown`);
  - `WaitAsync`, `UnavailableStateAsync`;
  - the accept slice;
  - delete `Planned.cs`; every row `built`.
  Every db test, `hosts/api/tests` green.
- [ ] 12. New side: `tools/classes-contract.sh test`; diff the holdings (Q1-02). Restart both APIs before a second run in the hour.
- [ ] 13. Living documents (section above, without the deployment row) and the slices' header comments. Run every gate; record the results in the PR.

Feature 2:
- [ ] 14. `docs/deployment.md:39` row for `TSR_PUBLIC_WEB_BASE`, and the claim capability's §6 lines on PHP's page and files. Check TC-CLAIM-R31-01 to R33-01 by reading the PHP files again at the commit the PR names.

## Open questions for the owner

1. **The share's success is not compared with PHP.** Neither synthetic stack sets a public base, so a share answers 500 on both sides. The contract compares that refusal; the successful share is checked on the new side only. Setting a synthetic base on both stacks (`TSR_PUBLIC_WEB_BASE` in `docker-compose.test.yml` and the lane override; `REDIRECT_URI` in `compose.parity.yml`) would compare it too. It would also change asserts in other files on both sides, at least `class-guide.hurl:52,66`, `me-guide.hurl:47`, and the join, MCQ and guardian-invite links. [Default: leave the stacks as they are; CLAIM-Q1 is met for open, accept and state, and for the share by form on the new side only.]

Nothing else blocks. Everything else follows PHP, as listed above.

Checked: a sharer whose token is exactly 0 holds nothing on both sides (`permissions.php:442-443`; `Permissions.cs:123`), so opening and accepting their claim are both `refused`. A negative token keeps its role on both sides.

Note for the owner (not built here): moving `student_claims` at cut-over. Without it, every open claim link stops working when the data moves. `tools/data-load` reads every datetime column in one source zone (`tools/data-load/test/assert-tz.sql:1`). PHP writes `expires_at` in UTC (`date()`), but `created_at` and `updated_at` come from MySQL's clock. So the table needs a load line (`tools/data-load/tables.txt`, `sql/60-classes.sql`, beside `class_events` at `:32` and `:4`) and a per-column zone rule, with its own check in `test/assert-tz.sql`. That is data-load work for its own issue.

Not checked:
- Whether `MembershipTestKit` can sign in a negative token (TC-CLAIM-R14-01; `MembershipTestKit.cs:57-61` signs in by `uid-<token>` and an email made from the token). If it cannot, R14 is checked by the unit order test of `AcceptRefusal` plus inspection of step 3 of the accept, and the case is named as a gap.
- The production reverse proxy's access log.
- The exact form a PHP enum takes in this repo beyond `CheckSql.In` (followed as `ClassesContext.cs:204`).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
