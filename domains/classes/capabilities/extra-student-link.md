# Link an extra student to a member

Owner domain: `classes` · Status: partial (the preview and the roster flags are built; the link itself is part 4 of issue 169)

## 1. Purpose
An extra student is a stand-in person a teacher added to a class by name, who never signed in. When the real member registers, an operator links the stand-in to them so the history moves to the member. This part is the read side: the operator's preview of what the link would do, and the two flags the class roster carries so the screen offers the action only where it works.

## 2. Actors and scope
- **Actors:** a super admin (the only reach built today); a gender admin or class coordinator (issue 170).
- **In scope:** the preview, `extraStudent` on every roster student, `can.link` on the manage payload.
- **Out of scope:** the move itself (part 4), the reach of a gender admin and a coordinator (issue 170).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| LINK-R1 | IF the caller is not signed in THEN the preview SHALL answer 401. IF the caller does not hold `students:link` THEN it SHALL answer 403 without a code, before anything is logged or counted. IF the caller holds it only at the gender or assigned reach THEN it SHALL log and count the call and answer 403 with code `forbidden`. It changes nothing | real members must never be merged away | Must | Test: `db/tests/LinkPreviewTests.cs` `An_anonymous_preview_is_401_and_writes_nothing`, `A_caller_without_the_permission_gets_the_plain_403_before_the_log`, `A_holder_of_the_gender_or_assigned_reach_is_logged_counted_and_refused_as_forbidden` |
| LINK-R2 | IF the person is not an extra student (unknown, held by two accounts, a real email, a sign-in identity that is not white space, or signed in) THEN the preview SHALL answer 404 `not_extra_student` and change nothing | only a stand-in account may be removed | Must | Test: `domains/classes/api/domain/ExtraStudent.Tests.cs` `Is_follows_PHPs_four_conditions`; `LinkPreviewTests` `A_person_who_is_not_an_extra_student_is_404_not_extra_student`, `A_sign_in_identity_of_white_space_is_no_identity` |
| LINK-R3 | WHEN an operator asks for the preview THEN the system SHALL answer the member's card (as `GET /admin/members/{token}`), the extra student with the classes they were ever in (at most 50, by code, with whether each is current) and every conflict, and SHALL change nothing | the operator checks they have the right person | Must | Test: `LinkPreviewTests` `The_preview_answers_the_card_the_classes_and_no_conflicts_and_changes_nothing`, `The_preview_runs_on_a_pool_of_one`; `domains/classes/api/ClassesJson.Tests.cs` `The_preview_writes_without_reflection` |
| LINK-R4 | IF the member number is the extra student's own (422 `same_student`), is a guest's or not plain digits (422 `member_is_guest`), is unknown, held by two accounts or an old number of an earlier link (404 `member_not_found`), or belongs to another extra student (422 `member_is_extra_student`) THEN the preview SHALL refuse with that status and code and change nothing. The first failing check, in this order, is the answer | only a real member can hold the history | Must | Test: `LinkPreviewTests` `Each_member_refusal_has_PHPs_status_code_and_text`, `The_first_failing_check_is_the_answer` |
| LINK-R5 | IF the member's gender is known and any class the extra student was ever in (a removed row counts) is of the other known gender THEN the preview SHALL answer 422 `other_gender` | gents' and ladies' records stay apart | Must | Test: `LinkPreviewTests` `A_class_of_the_other_gender_ever_attended_refuses` |
| LINK-R6 | The preview SHALL list as a conflict, in the order membership, attendance, registration, event, quiz, each item both people hold a record for, with a label, the class code, and what each side holds (its latest row; a quiz side is always filled). Two records of the member alone, a name-list attendance row and a deleted event registration are not conflicts | nothing is lost silently | Must | Test: `LinkPreviewTests` `Each_kind_conflicts_once_in_kind_order_with_its_label_and_sides`, `Rows_that_are_not_conflicts_are_not_listed`, `A_side_shows_its_latest_row_and_a_quiz_side_is_always_filled` |
| LINK-R10 | IF the two people have more than 500 conflicts THEN the preview SHALL answer 422 `too_many_conflicts` | a bound on one link | Must | Test: `LinkPreviewTests` `More_than_500_conflicts_refuse_and_500_do_not` |
| LINK-R12 | IF the extra student holds any of the 13 records of the blocker views, a teacher record or a class they teach THEN the preview SHALL answer 422 `unmovable_records` | such a record means this is not only a stand-in | Must | Test: `LinkPreviewTests` `Every_blocker_refuses_with_unmovable_records` |
| LINK-R17 | WHEN a class roster is read THEN every student SHALL carry `extraStudent` (computed from the stored email, even when the caller may not see it, with no one-holder rule), and the manage payload's `can.link` SHALL say whether the caller's reach covers linking | the screen offers the action only where it will work | Must | Test: `db/tests/LinkRosterTests.cs` (all three tests) |
| LINK-R18 | IF one operator asks for more than 30 previews and links together in an hour THEN the system SHALL answer 429 (the bucket `student_link` is shared with the link; a preview the check refuses counts) | a runaway client | Should | Test: `LinkPreviewTests` `Thirty_previews_an_hour_then_429_and_a_refused_preview_counts` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|---|
| LINK-Q1 | Compatibility | The preview answers as PHP does for the same synthetic data (status, fields, messages) | the app is shared | Must | Test: the route's Hurl file on both sides (part 5; not yet written) |

## 5. Rules and permissions
`students:link` is held by roles 1 (all), 3 and 4 (gender), 5 (assigned). The gate passes at any reach. The reach (`domain/LinkReach.cs`) is `all` only until issue 170, so roles 3, 4 and 5 are refused with `forbidden` and `can.link` is false for them.

## 6. Interfaces
- **API:** `GET /admin/extra-students/{token}/link/{member_token}` (`spec/api.yaml`); `extraStudent` on every roster student; `can.link` on `GET /classes/{id}/manage` and `PUT /classes/{id}`.
- **Gateway:** the exact path pattern is routed to this API; `/admin/extra-students/{token}/claim-link` stays on PHP.
- **Events:** none (the preview writes nothing).

## 7. Data
Reads only: `identity.v_users`, `v_token_aliases`, `membership.v_members`, `v_registrations`, the six `v_link_blockers`, `assessment.v_quiz_takings`, `v_quizzes`, and this domain's own tables. `identity.v_users.has_firebase_link` trims white space as PHP does (migration `TrimFirebaseLink`).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| LINK-D1 | The admin log and the limit come before the check; a preview the check refuses still counts against the 30 | PHP |
| LINK-D2 | A number held by two accounts answers `member_not_found`, not `ambiguous_token` | PHP |
| LINK-D3 | A database failure on the preview is 500 `Nothing was changed` | PHP |
| LINK-D4 | The reach of gender admins and coordinators is empty until issue 170 | a held reach that no code checks would be a cross-gender hole |

## 9. Known limitations, gaps and open questions
- **Test gaps:** LINK-Q1 needs the Hurl file (part 5). The classes contract (`tools/classes-contract.sh test` and `parity`) was not run in this change.
- **Differences from PHP:** roles 3, 4 and 5 cannot preview until issue 170 (LINK-D4).
