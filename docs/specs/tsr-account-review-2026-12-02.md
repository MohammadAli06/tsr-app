# tsr-account since the last check: what tsr-app is now missing (2 Dec 2026)

A read-only review. Nothing here is decided or built. It compares tsr-account `develop` at `a770030d` (30 Nov 2026)
with `c78ff6b4` (15 Nov 2026, app 1.6.1), the copy the new API was last checked against (`docs/status.md`).
Method: `git diff` and `git log` between the two commits, the route table `web/api/mobile/index.php`, `migrations/`,
and the GitHub milestones and issues of both repositories. I read route tables, file lists and PR titles; I did not
read each new PHP model line by line, and I ran nothing.

## 1. Size

- 100 commits, 28 merged pull requests, 191 files, about 17,800 lines added.
- Two releases: 1.6.1+24 (21 Nov) and 1.7.0+25 (27 Nov, live on both stores, both minimums 23).
- tsr-app's app copy (`hosts/app`) was taken on 26 Nov and says 1.6.1+24.

## 2. New API routes: 11, none in tsr-app's API

| Routes | tsr-account | In tsr-app's app copy? |
|---|---|---|
| `GET /admin/feedback`, `POST /admin/feedback/{id}/handle`, `POST .../unhandle` | feedback review queue (issues 891 to 893, PR 1195) | **yes**: the screen is there and calls routes the new API does not have |
| `GET` and `POST /admin/extra-students/{token}/link/{member_token}` | link an extra student to a member (1135, 1197; PRs 1179, 1198, 1218) | **yes**: the dialog is there, the routes are not |
| `GET /reports/student-matrix`, `GET /reports/student-matrix/download` | Student Matrix report, Excel and PDF (1194, 1208) | no |
| `POST` and `GET /admin/extra-students/{token}/claim-link`, `GET /claims/{code}`, `POST /claims/{code}/accept` | a member claims extra-student history by a link (1136; PRs 1234, 1235) | no |

The first two rows are the sharpest gap: on the new API those two screens fail today.

## 3. Changes to what existing routes answer

- Class manage: each student row gains `extraStudent`, and `can` gains `link` (`class_manage.php`).
- This week: the message wording now equals the C-form reminder's (PR 1216; issue 1188 still open).
- Permissions: `students:link` at two scopes with role grants, and a desktop app permission (five migrations).
  The super admin's permission list and the access contract will differ from PHP until these are ported.
- Profile: the country must come from the list (`save_profile.php` and the app).
- `quiz_info.php` reads settings as the website does (PR 1211); tsr-app issue 20 covers that route.

## 4. Schema: 7 migrations

`students_link_permission`, `students_link_role_grant`, `token_aliases` (new table),
`students_link_gender_permissions`, `students_link_gender_role_grants`, `desktop_app_permission`,
`student_claims` (new table).

## 5. App-only changes (no API work)

Form drafts for the C-form and MCQ forms (1190), the country field filter (1187), the Student Matrix and claim
screens, reduce-motion on the quiz banner, the browser build (already in the copy), and the Patrol persona journeys.
Web only: a page about the desktop app, the claim page, the feedback review page.

## 6. Milestones and epics there

tsr-app has no milestone. tsr-account plans by weekly release milestones; two are open:

- **Release 2026-12-05** (2 open of 13): 1188 (This week wording), 1169 (super admins use the app on Windows or Mac).
- **Release 2026-12-12** (13 open): the epic 858 "Links that open the right screen" with features 795 and 859 and
  stories 815 to 817, 860, 861; 1170 (spike: desktop sign-in and notifications); 1168 (search finds the Me tab's
  screens); 1107 (security scoping: join by link before the email is verified); 673 (quiz admin in the app);
  262 (rotate three committed credentials).

Its eight open epics, all created in October, before tsr-app began: 632 one design language; 789 shared class links
lead to one valid join request; 792 one search for what I may see; 793 research from the app; 794 the app in my
language; 858 links that open the right screen; 869 TSR becomes an open-source project; 874 MCQs written once, read
in the member's language.

Overlap with tsr-app's own issues: 869 with epic 41 (and features 42, 43); 673 with issue 33; 1169 and 1170 with
issues 35 and 36; 792 with the search work here.

## 7. What I would carry over, in order (a proposal)

1. **Done 2 Dec 2026:** the PHP reference is `a770030d` and every `parity` script was run: 13 pass, `access` fails on
   the super admin's two new permissions only (`docs/status.md`).
2. **Port the 5 routes the app copy already calls** (feedback review, extra-student link) with their permissions
   and the `token_aliases` table.
3. **Port the other 6 routes** (Student Matrix, claim links) with `student_claims`, then bring `hosts/app` up to
   1.7.0 and to today's `develop` there.
4. **Planning:** do not copy the weekly release milestones (tsr-app has no releases to stores). Mirror the eight
   epics as tsr-app issues only where the work lands here; link the rest by number.

## 8. Not checked

- The new PHP models were not read in full, so rules inside them (who may link or claim, the matrix's figures) are
  not listed here.
- Web-only pages were listed, not compared with tsr-app's static site or Flutter Web plan.
- Whether production has run the 7 migrations.
