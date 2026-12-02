# Submit feedback (screen: "Send feedback")

Owner domain: `platform` · Status: live (sample slice; review built, issue 168)

<!-- Living document: describes TODAY. Rewrite in every PR that changes behaviour. Template: docs/templates/capability.md -->

## 1. Purpose
A signed-in member sends a short message to the TSR team from the app. Each message is stored once, even
when the app has to resend it because a reply was lost, so the team sees every message exactly once.
A reviewer reads the messages, unhandled first, and marks each one handled or unhandled.

## 2. Actors and scope
- **Actors:** member (sends), the app (resends safely), reviewer (reads the queue and marks items; section 3, FEEDBACK-R20 to R33).
- **In scope:** sending one message; safe resend; limits and errors; reviewing: the list and the two marks.
- **Out of scope:** attachments; replies to the member; assigning an item; exporting; an alert for each new message.

## 3. Requirements (current behaviour)
Locations: `C` = `spec/tests/SubmitFeedbackContractTests.cs`, `U` = `api/domain/<Name>.Tests.cs`,
`A` = `app/test/submit_feedback_view_model_test.dart`, `D` = `db/tests/FeedbackReviewTests.cs`, `H` = `spec/tests/feedback-review.hurl` (run by `tools/contract-edge.sh test` and `parity`),
`P` = `domains/access/api/domain/PermissionsSnapshot.Tests.cs`.

**API**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R1 | WHEN a permitted member sends a valid client id and text THEN the system SHALL store the message and return 201 with its id | the core action | Must | Test: C `A_member_sends_feedback_and_gets_201_with_an_id` |
| FEEDBACK-R2 | WHEN the same member sends again with a client id already stored for them THEN the system SHALL return 201 with the stored id and SHALL NOT store a second message | a lost reply must not duplicate a message | Must | Test: C `A_replay_with_the_same_clientId_returns_the_same_id` |
| FEEDBACK-R3 | WHEN a resend carries different text THEN the system SHALL keep the stored text and ignore the new text | the first stored version is the message | Should | Test: none yet (section 9) |
| FEEDBACK-R4 | WHEN a different member sends a client id that another member already used THEN the system SHALL store a new message for them | client ids are unique per member, not globally | Must | Test: none yet (section 9) |
| FEEDBACK-R5 | IF the caller is not signed in THEN the system SHALL return 401 with a `{"detail"}` body | the app shows one error shape | Must | Test: C `Without_sign_in_it_is_401_with_a_detail` |
| FEEDBACK-R6 | IF the caller lacks `feedback:create:self` THEN the system SHALL return 403 with a `{"detail"}` body | permissions go through `access` | Must | Test: none yet (section 9) |
| FEEDBACK-R7 | IF the client id is missing, or after trimming is not 1-36 of `[A-Za-z0-9-]`, THEN the system SHALL return 422 with detail "clientId is required" | the id must be usable as a stored key | Must | Test: C `A_missing_clientId_is_422`; U `ClientId` `Other_ids_are_refused`, `Uuid_like_ids_are_accepted` |
| FEEDBACK-R8 | IF the text is empty or only spaces after trimming THEN the system SHALL return 422 and store nothing | an empty message has no value | Must | Test: C `Empty_text_is_422`; U `FeedbackText` `Empty_text_is_refused` |
| FEEDBACK-R9 | IF the text after trimming is longer than 2000 characters, counted per FEEDBACK-D1, THEN the system SHALL return 422 | bounded storage and review effort | Must | Test: C `Text_over_2000_characters_is_422`; U `FeedbackText` `Exactly_the_limit_is_accepted`, `One_over_the_limit_is_refused`, `Arabic_marks_count_as_code_points_like_php`, `An_emoji_counts_once` |
| FEEDBACK-R10 | The system SHALL store the text with surrounding spaces trimmed | stray spaces are not content | Should | Test: U `FeedbackText` `Text_is_trimmed` |
| FEEDBACK-R11 | IF a resend carries invalid text THEN the system SHALL return 422, even though the client id is already stored | validation runs before the stored-message lookup | Could | Test: none yet (section 9) |
| FEEDBACK-R12 | WHEN a new message is stored THEN the system SHALL publish `platform.feedback_submitted` | other domains react without reading this table | Must | Test: none yet (section 9) |
| FEEDBACK-R13 | WHEN a resend returns a stored message THEN the system SHALL NOT publish an event | one event per message | Must | Test: none yet (section 9) |

**App**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R14 | IF the text is empty THEN the app SHALL NOT send it | save a pointless round trip | Should | Test: A `empty text cannot be sent and never reaches the API` |
| FEEDBACK-R15 | IF the text is over the limit (FEEDBACK-R9) THEN the app SHALL NOT send it | immediate feedback to the member | Should | Test: A `text over the limit cannot be sent` |
| FEEDBACK-R16 | WHEN a send gets no answer and the member retries THEN the app SHALL reuse the same client id | makes the retry a safe resend (FEEDBACK-R2) | Must | Test: A `a retry after no answer reuses the same client id, so it is a safe replay` |
| FEEDBACK-R17 | WHEN a message is sent THEN the app SHALL clear the text and thank the member | confirms success | Should | Test: A `a sent message clears the text and thanks the member` |
| FEEDBACK-R18 | WHEN a message is sent THEN the app SHALL use a new client id for the next message | the next message is a new message | Must | Test: A `the next message after a sent one gets a new client id` |
| FEEDBACK-R19 | WHEN the API refuses a message THEN the app SHALL show the API's detail | the member sees why | Should | Test: A `a refusal shows the API detail` |

**Review (issue 168; routes `GET /admin/feedback`, `POST /admin/feedback/{id}/handle` and `/unhandle`)**

| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| FEEDBACK-R20 | IF the caller is not signed in, or is signed in without the feedback review permission, THEN the system SHALL refuse to list or mark feedback, show no item and change nothing | the messages are members' own words | Must | Test: H "no sign-in", "without feedback:review"; D `A_caller_without_feedback_review_changes_nothing_and_leaves_no_audit_row`, `The_list_needs_a_sign_in`, `A_mark_needs_a_sign_in` |
| FEEDBACK-R21 | WHEN a reviewer asks for a page of the list THEN the system SHALL answer the items of that page, each with its text, when it was sent, the sender's name and member number, whether it is handled, and when and by which reviewer it was handled | a reviewer sees who said what and what is done | Must | Test: H "the page fields"; D `The_list_carries_each_field_with_html_decoded_text_and_the_sender` |
| FEEDBACK-R22 | The system SHALL order the list: unhandled items first, newest sent first; then handled items, most recently handled first; equal items by sent time, newest first, and then the newer item first | one list a reviewer works down | Must | Test: H "the order"; D `Unhandled_items_come_first_newest_first_then_handled_items_newest_handled_first`, `Equal_times_are_ordered_by_id_newest_first` |
| FEEDBACK-R23 | WHEN a reviewer asks for a page THEN the system SHALL answer the number of unhandled items and the number of handled items in the whole list, and the page number and page size it used | the screen shows what is left | Must | Test: H "counts and paging"; D `Paging_and_counts_cover_the_whole_queue` |
| FEEDBACK-R24 | The system SHALL use a page size of 50 when none is asked for, SHALL bring a page size below 1 up to 1 and one above 100 down to 100, and SHALL read a page number below 1 as page 1 | a bad number must not fail the list | Must | Test: U `FeedbackReview` `Paging_reads_query_values_as_php`, `The_offset_of_a_huge_page_does_not_overflow`; H "bad paging numbers" |
| FEEDBACK-R25 | WHEN a reviewer marks an unhandled item handled THEN the system SHALL record it as handled, with the time and the reviewer, and answer the item | the item moves below the unhandled ones | Must | Test: H "handle"; D `Handling_stores_the_time_and_the_reviewers_user_id` |
| FEEDBACK-R26 | WHEN a reviewer marks a handled item unhandled THEN the system SHALL clear its handled time and its reviewer and answer the item | a mark made by mistake is undone | Must | Test: H "unhandle"; D `Unhandling_clears_the_time_and_the_reviewer` |
| FEEDBACK-R27 | WHEN a reviewer marks an item that is already in the state asked for THEN the system SHALL change nothing and answer the item as it is | a repeated tap is harmless | Must | Test: H "repeat marks"; D `A_repeated_mark_changes_nothing_and_logs_nothing`, `Two_reviewers_marking_at_once_log_one_change` |
| FEEDBACK-R28 | WHILE an item has no sender account, a sender with no member number, a sender with no name, or a sender whose account deletion is complete, the system SHALL answer "Former member" as the name and no member number | a deleted account leaves its feedback | Must | Test: H "former members"; U `FeedbackReview` `IsFormerMember_follows_php`; D `A_missing_sender_a_blank_name_and_a_completed_deletion_all_read_as_a_former_member` |
| FEEDBACK-R29 | IF the item named does not exist, or its number is not a positive whole number of at most 18 digits, THEN the system SHALL answer that the item was not found and change no item. A number that is not well formed is refused before anything is recorded or counted; a well-formed number of an item that does not exist is recorded and counted as PHP does | a stale list or a bad link | Must | Test: H "not found"; U `FeedbackReview` `IdOf_accepts_1_to_18_ascii_digits_above_0`; D `A_malformed_id_records_nothing_and_a_missing_one_records_only_the_audit_row`, `A_missing_id_uses_up_one_of_the_120_marks_and_a_malformed_one_uses_none` |
| FEEDBACK-R30 | IF one reviewer asks for the list more than 120 times in an hour, or marks more than 120 times in an hour (counted separately), THEN the system SHALL refuse the request and change nothing | a runaway client must not hammer the list | Should | Test: D `The_list_allows_120_calls_an_hour_per_reviewer`, `Marks_allow_120_calls_an_hour_across_handle_and_unhandle` |
| FEEDBACK-R31 | IF the list cannot be read or a mark cannot be saved THEN the system SHALL say that something went wrong and leave every item as it was | no half-saved mark | Must | Test: D `A_list_that_cannot_be_read_answers_500`, `A_mark_that_cannot_be_saved_answers_500_and_changes_nothing` |
| FEEDBACK-R32 | WHEN a reviewer reads the list or marks an item THEN the system SHALL record the admin action under the rule every admin action follows, and for a mark SHALL also record which item, which reviewer and, on unhandling, who had handled it and when | a mark can be traced | Must | Test: D `A_super_admins_list_writes_an_audit_row_and_a_named_reviewer_leaves_none`, `A_super_admins_marks_each_write_an_audit_row_and_a_named_reviewer_leaves_none`, `A_first_handle_logs_one_line_with_the_item_and_the_reviewer`, `Marks_log_the_item_the_reviewer_and_the_previous_handler` |
| FEEDBACK-R33 | WHILE a person holds the feedback review permission and no other admin permission, the system SHALL still tell the app to show them the Manage tab | otherwise a reviewer who is given only this permission has no way to the list (owner's decision, 2 Dec 2026; PHP does not do this) | Must | Test: P `An_admin_module_permission_gives_the_manage_tab_and_three_of_them_only_at_scope_all` (`feedback:review:all`), `There_are_PHPs_18_admin_module_permissions_the_search_report_and_feedback_review` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| FEEDBACK-Q1 | Security | Checks run in this order: signed in (401), permitted (403), client id valid (422), text valid (422), then lookup or store | no information leaks to unauthorised callers | Must | Inspection: `api/features/submit-feedback/SubmitFeedback.cs` `HandleAsync` |
| FEEDBACK-Q2 | Privacy | The message text never appears in events, logs or telemetry; the event carries only `feedbackId`, `userId`, `submittedAt` | the text is member-written and may hold personal data | Must | Inspection: `SubmitFeedback.cs` `FeedbackSubmitted`; Test: none yet for logs/telemetry (section 9) |
| FEEDBACK-Q3 | Reliability | Two simultaneous sends with the same member and client id store one message | concurrent retries happen on poor networks | Must | Inspection: `SubmitFeedback.cs` `StoreOnceAsync` (unique key plus duplicate-key recovery); Test: none yet (section 9) |
| FEEDBACK-Q4 | Reliability | The event exists if and only if the message was stored (same transaction) | no lost or phantom events | Must | Inspection: `SubmitFeedback.cs` `InsertAsync`, `shared/api/Outbox.cs` |
| FEEDBACK-Q5 | Compatibility | Store-live app builds keep working: no field or route removed or renamed; errors stay `{"detail"}` | installed apps cannot be updated at once | Must | Test: every case in C passes against each release |
| FEEDBACK-Q6 | Compatibility | For the same synthetic data, listing and both marks answer on the new API as on PHP: status, fields, order and messages (the Manage tab of FEEDBACK-R33 excepted) | the app must not notice which side answers | Must | Test: H, on both sides (`tools/contract-edge.sh test` and `parity`); `hosts/api/tests` (`RouteSurfaceTests`, `GatewayTests`, `SqlBoundaryTests`); `db/tests/PublishedViewsTests.cs` |


## 5. Rules and permissions
- Sending needs `feedback:create:self` (held by every registered member).
- Reviewing needs `feedback:review` (action `feedback:review:all`: held by role 1 and by a named grant). A holder gets the Manage tab (FEEDBACK-R33). Only the privileged roles (1, 3, 4, 5, 7) leave an admin access row; a role 0 reviewer with a named grant leaves none, as PHP.

## 6. Interfaces
- **Screen:** Send feedback (`app/lib/features/submit_feedback/`).
- **API:** `POST /feedback` `{clientId, text}` → 201 `{id}`; errors per FEEDBACK-R5 to R9. Contract tests: `spec/tests/`.
- **Review API:** `GET /admin/feedback?page=&pageSize=` → `{items, counts, page, pageSize}`; `POST /admin/feedback/{id}/handle` and `/unhandle` → `{item}`; errors 401, 403, 404 "Feedback item not found", 429, 500. Slices `features/admin-feedback-list` and `features/admin-feedback-mark`; shared reads and rules `api/domain/FeedbackReview.cs`; shapes in `spec/api.yaml`.
- **Events:** publishes `platform.feedback_submitted` `{feedbackId, userId, submittedAt}` through the outbox.

## 7. Data
- **Table:** `feedback` (owned by `platform`): `user_id`, `client_id`, `message`, `created_at`, `handled_at`, `handled_by`;
  unique `(user_id, client_id)`.
- **Review reads:** `membership.v_members` (the sender) and `identity.v_completed_deletions` (a completed deletion), views only. A mark sets or clears `handled_at` and `handled_by` (a `users.id`) in one transaction that locks the row.
- **PII:** `message` is member-written free text and may contain personal data.
- **Account deletion:** `user_id` and `handled_by` are plain integers, not foreign keys (a domain never references another
  domain's tables), so deleting the `identity.users` row does not touch the message. Clearing `user_id` and the text is the job
  of identity's erasure event, which platform does not handle yet (see section 9).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| FEEDBACK-D1 | Text length is counted in Unicode code points | matches PHP `mb_strlen`, so both implementations accept the same messages |
| FEEDBACK-D2 | Resends are recognised by an app-generated client id | the app can resend safely without an extra round trip |
| FEEDBACK-D3 | Missing or malformed fields return 422, never 400 | one error shape for the app |
| FEEDBACK-D4 | The review answers as PHP does (feedback_admin.php, models/feedback.php): the list order ends with the higher id; `text` and `sender.name` are HTML-decoded; times are UTC `yyyy-MM-ddTHH:mm:ss` with no zone; there is no `handledByName`; `handledBy` is the reviewer's `users.id` | the store-live app already reads these shapes |
| FEEDBACK-D5 | Handle and unhandle share one limit of 120 an hour per reviewer (bucket `feedback_toggle`); the list has its own 120 (`feedback_list`). A refused call is not counted. The limit is in memory per API process (PHP keeps it in a file) | as PHP |
| FEEDBACK-D6 | A malformed id is 404 before the audit row and the count; a well-formed id of no item writes the audit row and counts, then 404 | as PHP (it audits before it looks the item up) |
| FEEDBACK-D7 | An empty `pageSize=` reads as 0 and becomes 1, not 50; junk such as `abc` reads as 0; `2abc` reads as 2 | PHP's `(int)` cast |
| FEEDBACK-D8 | A former member is a null or 0 user, a missing or 0 member number, a blank name after PHP's trim, or a completed deletion of the number; "Former member" is enough until erasure of feedback is built (completing a deletion already erases the member's feedback) | as PHP |
| FEEDBACK-D9 | Not PHP, and invisible in a normal run: a mark runs in one transaction with `select ... for update` (two reviewers cannot both log a change); the handled time is the API's clock, not the database's `NOW()`; a page number so large that PHP's offset becomes a float answers an empty page; an empty message text is not mapped to PHP's `0`; an unexpected failure is caught as a database or timeout failure (PHP catches everything), logged as `feedback.list_failed` or `feedback.update_failed` and answered 500 | safer; same answers |
| FEEDBACK-D10 | A holder of only `feedback:review` gets `navigation.manage` true (FEEDBACK-R33), and this API sends the permission in the admin module list, which PHP does not | owner's decision, 2 Dec 2026 |

## 9. Known limitations, gaps and open questions
- **Test gaps:** FEEDBACK-R3, R4, R6, R11, R12, R13; Q2 (automated PII check of logs and telemetry); Q3 (concurrent sends).
- **Erasure:** completing an account deletion erases the member's feedback (`PlatformCommands.EraseFeedbackAsync`, called by identity); until then a deleted member's items read "Former member" (FEEDBACK-D8).
- **Test gap:** no test reliably proves the row lock of a mark (`Two_reviewers_marking_at_once_log_one_change` would probably pass without it: the window is too small to hit in one process).
- **Review:** the revision header `X-Permissions-Revision` of a member who holds only `feedback:review` differs between PHP and the new API while the gateway splits paths (the app may fetch its permissions again more often). `feedback:review:all` is not in the grantable list (`admin-permission-member.hurl`), so a grant by name needs a direct database insert today. PHP's limit file is hourly: do not run the parity side more than about 10 times an hour.
