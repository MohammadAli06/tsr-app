# GET and POST /admin/extra-students/{token}/link/{member_token} contract (issue 169, LINK-R1 to R17 and Q1): the preview and the link of an extra student to the member they really are, for a super admin. Runs against any implementation.
# Variables: base_url and auth_<alias>. LINK fixtures (db/synthetic/classes-link-fixtures.sql, reset by tools/classes-contract.sh: every link here removes an extra student, so every run starts from a full reset). The header of that file maps
# every token. Ten super admins (lk_op1 to lk_op10) share the calls because one operator may preview and link 30 times an hour; no operator makes more than 10 here (lk_op1: 5, with the two links of section 14). lk_plain holds no link permission.
# The gents admin (lk_gadmin 902611), the ladies admin (lk_ladmin 902612) and the coordinators (lk_coord 902613, assigned class 9811; lk_coord2 902617, assigned 9811 and 9813) are in section 13 (issue 170); none makes more than 11 calls.
# After the run tools/classes-contract.sh prints what each linked member holds (build/<side>/link-holdings.txt): the two sides are compared by diffing those files (LINK-Q1).
# Not seen over HTTP: the 30 an hour limit (LINK-R18: it would need 31 calls by one operator and a restart between runs; db/tests), more than 500 conflicts or resolutions (LINK-R10, db/tests), a failure in the middle of the move
# (LINK-R13), an extra student who signs in between the preview and the link (LINK-R11), the search index (LINK-R16) and the quiz sheet import (LINK-R14 second half).

# 1. Without sign-in: 401, for both routes
GET {{base_url}}/admin/extra-students/902651/link/902624
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

POST {{base_url}}/admin/extra-students/902651/link/902624
{"resolutions": []}
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A member without students:link: 403 with no code, for both routes (the body of the link is not read first)
GET {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" not exists

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_plain}}
{"resolutions": "not a list"}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" not exists

# 3. The preview's refusals, in PHP's order (the first check that fails is the answer). lk_op2: 10 calls
GET {{base_url}}/admin/extra-students/902651/link/902651
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The member must be a different person from the extra student"
jsonpath "$.code" == "same_student"

GET {{base_url}}/admin/extra-students/902651/link/0
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "That token belongs to a guest, who never finished registering"
jsonpath "$.code" == "member_is_guest"

GET {{base_url}}/admin/extra-students/902651/link/abc
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.code" == "member_is_guest"

GET {{base_url}}/admin/extra-students/902651/link/-5
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.code" == "member_is_guest"

# a number nobody holds, a retired number, a number two accounts hold: all "not found"
GET {{base_url}}/admin/extra-students/902651/link/999999999
Authorization: {{auth_lk_op2}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902651/link/902691
Authorization: {{auth_lk_op2}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902651/link/902627
Authorization: {{auth_lk_op2}}
HTTP 404
[Asserts]
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902651/link/902655
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "That token belongs to another extra student, not a member"
jsonpath "$.code" == "member_is_extra_student"

# a class of the other gender, ever attended: a gents extra student and a ladies member, and the other way round
GET {{base_url}}/admin/extra-students/902653/link/902625
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The member and the extra student's classes are for different genders"
jsonpath "$.code" == "other_gender"

GET {{base_url}}/admin/extra-students/902654/link/902624
Authorization: {{auth_lk_op2}}
HTTP 422
[Asserts]
jsonpath "$.code" == "other_gender"

# 4. The preview's refusals about the extra student: 404 not_extra_student (a person who is not one, or who cannot be removed). lk_op3: 9 calls
GET {{base_url}}/admin/extra-students/902656/link/902624
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902657/link/902624
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902658/link/902624
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902624/link/902621
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902627/link/902621
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902691/link/902621
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/999999999/link/902621
Authorization: {{auth_lk_op3}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# a guardian link, and a class they teach: records that cannot be moved
GET {{base_url}}/admin/extra-students/902652/link/902624
Authorization: {{auth_lk_op3}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "This extra student has records that cannot be moved. Ask an admin."
jsonpath "$.code" == "unmovable_records"

GET {{base_url}}/admin/extra-students/902659/link/902624
Authorization: {{auth_lk_op3}}
HTTP 422
[Asserts]
jsonpath "$.code" == "unmovable_records"

# 5. The preview's whole shape: the member's card, the extra student's classes (by code; a closed class and a removed one are not current) and a conflict of each kind. lk_op4: 3 calls
GET {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op4}}
HTTP 200
[Asserts]
jsonpath "$.member.token" == 902624
jsonpath "$.member.name" == "Lk Member 902624"
jsonpath "$.member.gender" == 1
jsonpath "$.member.email" == "lk.902624@example.invalid"
jsonpath "$.member.mobile" == "+910000262624"
jsonpath "$.member.city" == "Pune"
jsonpath "$.member.country" == "India"
jsonpath "$.member.registeredOn" == "2025-01-15"
jsonpath "$.member.requestedClass.id" == 9815
jsonpath "$.member.requestedClass.code" == "LK-G-815"
jsonpath "$.member.classesNow" count == 1
jsonpath "$.member.classesNow[0].code" == "LK-G-811"
jsonpath "$.member.classesNow[0].level" == "MIQDAD"
jsonpath "$.member.classesLeft" count == 1
jsonpath "$.member.classesLeft[0].id" == 9812
jsonpath "$.member.classesLeft[0].leftOn" == "2025-10-02"
jsonpath "$.extra.token" == 902651
jsonpath "$.extra.name" == "Lk Member 902651"
jsonpath "$.extra.classes" count == 3
jsonpath "$.extra.classes[0].code" == "LK-G-811"
jsonpath "$.extra.classes[0].name" == "Lk Class One"
jsonpath "$.extra.classes[0].current" == true
jsonpath "$.extra.classes[1].code" == "LK-G-812"
jsonpath "$.extra.classes[1].current" == false
jsonpath "$.extra.classes[2].code" == "LK-G-814"
jsonpath "$.extra.classes[2].current" == false
jsonpath "$.conflicts" count == 6
jsonpath "$.conflicts[0].kind" == "membership"
jsonpath "$.conflicts[0].itemId" == 9811
jsonpath "$.conflicts[0].classCode" == "LK-G-811"
jsonpath "$.conflicts[0].label" == "LK-G-811"
jsonpath "$.conflicts[0].member.status" == "A"
jsonpath "$.conflicts[0].member.joinedOn" == "2025-09-10"
jsonpath "$.conflicts[0].member.removedAt" == null
jsonpath "$.conflicts[0].extra.status" == "A"
jsonpath "$.conflicts[0].extra.joinedOn" == "2025-09-01"
jsonpath "$.conflicts[1].kind" == "membership"
jsonpath "$.conflicts[1].itemId" == 9812
jsonpath "$.conflicts[1].member.status" == "I"
jsonpath "$.conflicts[1].member.removedAt" == "2025-10-02 00:00:00"
jsonpath "$.conflicts[1].extra.removedAt" == "2025-10-01 00:00:00"
jsonpath "$.conflicts[2].kind" == "attendance"
jsonpath "$.conflicts[2].itemId" == 981101
jsonpath "$.conflicts[2].classCode" == "LK-G-811"
jsonpath "$.conflicts[2].label" == "2025-10-06"
jsonpath "$.conflicts[2].member.present" == 0
jsonpath "$.conflicts[2].member.recitation" == 2000
jsonpath "$.conflicts[2].extra.present" == 1
jsonpath "$.conflicts[2].extra.recitation" == 1000
jsonpath "$.conflicts[3].kind" == "registration"
jsonpath "$.conflicts[3].itemId" == 9815
jsonpath "$.conflicts[3].classCode" == "LK-G-815"
jsonpath "$.conflicts[3].member.status" == "Pending"
jsonpath "$.conflicts[3].member.createdAt" == "2025-09-21 10:00:00"
jsonpath "$.conflicts[3].extra.createdAt" == "2025-09-20 10:00:00"
jsonpath "$.conflicts[4].kind" == "event"
jsonpath "$.conflicts[4].itemId" == 982101
jsonpath "$.conflicts[4].classCode" == null
jsonpath "$.conflicts[4].label" == "Lk Event One"
jsonpath "$.conflicts[4].member.status" == "A"
jsonpath "$.conflicts[4].member.completed" == 0
jsonpath "$.conflicts[4].extra.completed" == 1
jsonpath "$.conflicts[5].kind" == "quiz"
jsonpath "$.conflicts[5].itemId" == 982001
jsonpath "$.conflicts[5].classCode" == "LK-G-811"
jsonpath "$.conflicts[5].label" == "Lk quiz one"
jsonpath "$.conflicts[5].member.answered" == 1
jsonpath "$.conflicts[5].member.correct" == 0
jsonpath "$.conflicts[5].member.submittedAt" == "2025-10-12 11:00:00"
jsonpath "$.conflicts[5].extra.answered" == 1
jsonpath "$.conflicts[5].extra.correct" == 1
jsonpath "$.conflicts[5].extra.submittedAt" == "2025-10-12 10:00:00"

# the preview changes nothing: asking again answers the same
GET {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op4}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 6
jsonpath "$.extra.classes" count == 3

# a member without a gender (the other-gender check is skipped) and a preview without conflicts: only the extra student's own rows
GET {{base_url}}/admin/extra-students/902641/link/902621
Authorization: {{auth_lk_op4}}
HTTP 200
[Asserts]
jsonpath "$.member.token" == 902621
jsonpath "$.member.requestedClass" == null
jsonpath "$.member.classesNow" count == 1
jsonpath "$.member.classesNow[0].code" == "LK-G-815"
jsonpath "$.member.classesLeft" count == 0
jsonpath "$.extra.classes" count == 2
jsonpath "$.extra.classes[0].code" == "LK-G-811"
jsonpath "$.extra.classes[0].current" == true
jsonpath "$.extra.classes[1].code" == "LK-G-814"
jsonpath "$.extra.classes[1].current" == false
jsonpath "$.conflicts" count == 0

# 6. The link's refusals, in PHP's order. The guard and the body come first, then the same checks as the preview (and "not an extra student" is 409). lk_op5: 10 calls
POST {{base_url}}/admin/extra-students/902651/link/902651
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The member must be a different person from the extra student"
jsonpath "$.code" == "same_student"

POST {{base_url}}/admin/extra-students/902651/link/0
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.code" == "member_is_guest"

POST {{base_url}}/admin/extra-students/902651/link/902691
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

POST {{base_url}}/admin/extra-students/902651/link/902655
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.code" == "member_is_extra_student"

POST {{base_url}}/admin/extra-students/902656/link/902624
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/902691/link/902621
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 409
[Asserts]
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/902652/link/902624
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.detail" == "This extra student has records that cannot be moved. Ask an admin."
jsonpath "$.code" == "unmovable_records"

POST {{base_url}}/admin/extra-students/902653/link/902625
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.code" == "other_gender"

POST {{base_url}}/admin/extra-students/902654/link/902624
Authorization: {{auth_lk_op5}}
{"resolutions": []}
HTTP 422
[Asserts]
jsonpath "$.code" == "other_gender"

# a refused link changed nothing: the pair still previews
GET {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op5}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 6

# 7. A body that is not a list of {kind, itemId, keep}: 422 invalid_resolutions, before the checks (it is the same for a pair that would be refused). lk_op6: 10 calls
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": "not a list"}
HTTP 422
[Asserts]
jsonpath "$.detail" == "resolutions must be a list of kind, itemId and keep"
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": {"a": 1}}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [1]}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [{"kind": "membership", "itemId": "9811", "keep": "member"}]}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [{"kind": "membership", "itemId": 9811, "keep": "both"}]}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [{"kind": "membership", "itemId": 9811}]}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [{"kind": "nonsense", "itemId": 9811, "keep": "member"}]}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": [{"kind": "membership", "itemId": 9811, "keep": "member"}], "extra": 1}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op6}}
Content-Type: application/json
`not json`
HTTP 422
[Asserts]
jsonpath "$.detail" == "Invalid JSON body"

POST {{base_url}}/admin/extra-students/902652/link/902624
Authorization: {{auth_lk_op6}}
{"resolutions": "x"}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

# 8. Choices that are not exactly the present conflicts: 409 records_changed, with the present preview, and nothing changes. lk_op7: 8 calls
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{"resolutions": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "The records changed. Check the new list and choose again."
jsonpath "$.code" == "records_changed"
jsonpath "$.preview.member.token" == 902624
jsonpath "$.preview.member.name" == "Lk Member 902624"
jsonpath "$.preview.member.classesNow[0].code" == "LK-G-811"
jsonpath "$.preview.extra.token" == 902651
jsonpath "$.preview.extra.classes" count == 3
jsonpath "$.preview.conflicts" count == 6
jsonpath "$.preview.conflicts[0].kind" == "membership"
jsonpath "$.preview.conflicts[0].itemId" == 9811
jsonpath "$.preview.conflicts[0].member.joinedOn" == "2025-09-10"
jsonpath "$.preview.conflicts[1].itemId" == 9812
jsonpath "$.preview.conflicts[2].kind" == "attendance"
jsonpath "$.preview.conflicts[2].itemId" == 981101
jsonpath "$.preview.conflicts[3].kind" == "registration"
jsonpath "$.preview.conflicts[4].kind" == "event"
jsonpath "$.preview.conflicts[5].kind" == "quiz"
jsonpath "$.preview.conflicts[5].extra.correct" == 1

# no resolutions key at all is the same as an empty list
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"
jsonpath "$.preview.conflicts" count == 6

# one conflict missing
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{"resolutions": [
  {"kind": "membership", "itemId": 9811, "keep": "member"},
  {"kind": "membership", "itemId": 9812, "keep": "member"},
  {"kind": "attendance", "itemId": 981101, "keep": "member"},
  {"kind": "registration", "itemId": 9815, "keep": "member"},
  {"kind": "event", "itemId": 982101, "keep": "member"}
]}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"
jsonpath "$.preview.conflicts" count == 6

# one that is not a conflict (the extra student's own session 981102), and one named twice
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{"resolutions": [
  {"kind": "membership", "itemId": 9811, "keep": "member"},
  {"kind": "membership", "itemId": 9812, "keep": "member"},
  {"kind": "attendance", "itemId": 981101, "keep": "member"},
  {"kind": "attendance", "itemId": 981102, "keep": "member"},
  {"kind": "registration", "itemId": 9815, "keep": "member"},
  {"kind": "event", "itemId": 982101, "keep": "member"},
  {"kind": "quiz", "itemId": 982001, "keep": "member"}
]}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"

POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{"resolutions": [
  {"kind": "membership", "itemId": 9811, "keep": "member"},
  {"kind": "membership", "itemId": 9811, "keep": "extra"},
  {"kind": "membership", "itemId": 9812, "keep": "member"},
  {"kind": "attendance", "itemId": 981101, "keep": "member"},
  {"kind": "registration", "itemId": 9815, "keep": "member"},
  {"kind": "event", "itemId": 982101, "keep": "member"},
  {"kind": "quiz", "itemId": 982001, "keep": "member"}
]}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"

# the right kind with another number is a conflict that is not there
POST {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
{"resolutions": [
  {"kind": "membership", "itemId": 9811, "keep": "member"},
  {"kind": "membership", "itemId": 9812, "keep": "member"},
  {"kind": "attendance", "itemId": 981102, "keep": "member"},
  {"kind": "registration", "itemId": 9815, "keep": "member"},
  {"kind": "event", "itemId": 982101, "keep": "member"},
  {"kind": "quiz", "itemId": 982001, "keep": "member"}
]}
HTTP 409
[Asserts]
jsonpath "$.code" == "records_changed"

# nothing was changed by any of these: the pair still previews with every conflict
GET {{base_url}}/admin/extra-students/902651/link/902624
Authorization: {{auth_lk_op7}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 6
jsonpath "$.extra.classes" count == 3

# 9. A link with no conflicts: 200, the history moves to the member, the extra student is gone. lk_op8: 7 calls
GET {{base_url}}/admin/extra-students/902641/link/902621
Authorization: {{auth_lk_op8}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 0

POST {{base_url}}/admin/extra-students/902641/link/902621
Authorization: {{auth_lk_op8}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902621
jsonpath "$.classIds" count == 2
jsonpath "$.classIds[0]" == 9811
jsonpath "$.classIds[1]" == 9814

# the same pair again: the extra student is gone (preview 404, link 409)
GET {{base_url}}/admin/extra-students/902641/link/902621
Authorization: {{auth_lk_op8}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/902641/link/902621
Authorization: {{auth_lk_op8}}
{"resolutions": []}
HTTP 409
[Asserts]
jsonpath "$.code" == "not_extra_student"

# the retired number is no member (another extra student asks for it), and is an extra student no more
GET {{base_url}}/admin/extra-students/902655/link/902641
Authorization: {{auth_lk_op8}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

# the member's class list now holds the moved history: the member is in class 9811 (an ordinary student), the retired number is not
GET {{base_url}}/classes/9811/students
Authorization: {{auth_lk_op8}}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==902621)].name" == "Lk Member 902621"
jsonpath "$.students[?(@.token==902621)].joinedOn" == "2025-09-01"
jsonpath "$.students[?(@.token==902621)].extraStudent" == false
jsonpath "$.students[?(@.token==902641)]" not exists
jsonpath "$.students[?(@.token==902642)].extraStudent" == true

# the retired number is not found as a member
GET {{base_url}}/admin/members/902641
Authorization: {{auth_lk_op8}}
HTTP 404
[Asserts]
jsonpath "$.detail" matches /\S/

# 10. Conflicts of every kind, kept one way (membership: member, attendance: extra, registration: member, event: extra, quiz: member). lk_op9: 4 calls
GET {{base_url}}/admin/extra-students/902642/link/902622
Authorization: {{auth_lk_op9}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 5
jsonpath "$.conflicts[0].kind" == "membership"
jsonpath "$.conflicts[0].itemId" == 9811
jsonpath "$.conflicts[1].kind" == "attendance"
jsonpath "$.conflicts[1].itemId" == 981101
jsonpath "$.conflicts[2].kind" == "registration"
jsonpath "$.conflicts[2].itemId" == 9815
jsonpath "$.conflicts[3].kind" == "event"
jsonpath "$.conflicts[3].itemId" == 982101
jsonpath "$.conflicts[4].kind" == "quiz"
jsonpath "$.conflicts[4].itemId" == 982001
jsonpath "$.conflicts[4].member.answered" == 2
jsonpath "$.conflicts[4].member.correct" == 2
jsonpath "$.conflicts[4].extra.answered" == 2
jsonpath "$.conflicts[4].extra.correct" == 1

POST {{base_url}}/admin/extra-students/902642/link/902622
Authorization: {{auth_lk_op9}}
{"resolutions": [
  {"kind": "quiz", "itemId": 982001, "keep": "member"},
  {"kind": "event", "itemId": 982101, "keep": "extra"},
  {"kind": "registration", "itemId": 9815, "keep": "member"},
  {"kind": "attendance", "itemId": 981101, "keep": "extra"},
  {"kind": "membership", "itemId": 9811, "keep": "member"}
]}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902622
jsonpath "$.classIds" count == 2
jsonpath "$.classIds[0]" == 9811
jsonpath "$.classIds[1]" == 9812

GET {{base_url}}/admin/extra-students/902642/link/902622
Authorization: {{auth_lk_op9}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# the member's roster in 9812: the moved membership, and the roster of 9811 holds the member once
GET {{base_url}}/classes/9812/students
Authorization: {{auth_lk_op9}}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==902622)]" exists
jsonpath "$.students[?(@.token==902642)]" not exists

# 11. The other choice for every kind (membership: extra, attendance: member, registration: extra, event: member, quiz: extra). lk_op10: 4 calls
GET {{base_url}}/admin/extra-students/902643/link/902623
Authorization: {{auth_lk_op10}}
HTTP 200
[Asserts]
jsonpath "$.conflicts" count == 5

POST {{base_url}}/admin/extra-students/902643/link/902623
Authorization: {{auth_lk_op10}}
{"resolutions": [
  {"kind": "membership", "itemId": 9811, "keep": "extra"},
  {"kind": "attendance", "itemId": 981101, "keep": "member"},
  {"kind": "registration", "itemId": 9815, "keep": "extra"},
  {"kind": "event", "itemId": 982101, "keep": "member"},
  {"kind": "quiz", "itemId": 982001, "keep": "extra"}
]}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902623
jsonpath "$.classIds" count == 2

# a ladies extra student and a ladies member; and an extra student of a ladies and a gents class with a member whose gender is not known (nothing to compare)
GET {{base_url}}/admin/extra-students/902644/link/902625
Authorization: {{auth_lk_op10}}
HTTP 200
[Asserts]
jsonpath "$.member.gender" == 2
jsonpath "$.conflicts" count == 0

POST {{base_url}}/admin/extra-students/902644/link/902625
Authorization: {{auth_lk_op10}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9813

GET {{base_url}}/admin/extra-students/902645/link/902626
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.member.gender" == null
jsonpath "$.extra.classes" count == 2
jsonpath "$.conflicts" count == 0

POST {{base_url}}/admin/extra-students/902645/link/902626
Authorization: {{auth_lk_op1}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.classIds" count == 2
jsonpath "$.classIds[0]" == 9812
jsonpath "$.classIds[1]" == 9813

# 12. The class admin's roster says who is an extra student, and the manage payload says the link is offered (lk_op1: 3 calls above, none here)
GET {{base_url}}/classes/9811/students
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.students[?(@.token==902643)]" not exists
jsonpath "$.students[?(@.token==902623)]" exists
jsonpath "$.students[?(@.token==902651)].extraStudent" == true
jsonpath "$.students[?(@.token==902656)].extraStudent" == false
jsonpath "$.students[?(@.token==902657)].extraStudent" == false
jsonpath "$.students[?(@.token==902658)].extraStudent" == false

GET {{base_url}}/classes/9811/manage
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true
jsonpath "$.students[?(@.token==902651)].extraStudent" == true
jsonpath "$.students[?(@.token==902624)].extraStudent" == false

# 13. The narrower reaches (issue 170, LINK-R19 to R27): the gents admin, the ladies admin and the coordinators preview and link within their reach, and what is outside it reads as a person who does not exist.
# Fixtures: gents extra students 902661 and 902662 in class 9811, 902664 in 9812, 902665 with no gender in 9811, 902666 with only a removed row in 9811; ladies extra students 902663 in 9813 and 902667 in the gents class 9811;
# members 902631 and 902632 (gents), 902633 and 902625 (ladies), 902626 (no gender). Refusals and previews first, then the three links, then the checks after them. Calls: lk_gadmin 9, lk_ladmin 4, lk_coord 6, lk_coord2 5, lk_op10 3.

# 13.1 A body that is not a list is refused first, before the reach
POST {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
{"resolutions": "not a list"}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

# 13.2 The extra student is outside the reach: the answer of a number that is not an extra student (the ladies admin, a gents extra student; the link is 409)
GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_ladmin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_ladmin}}
{"resolutions": []}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# the coordinator: a class that is not assigned to them (9812), and a student whose only row in 9811 is removed
GET {{base_url}}/admin/extra-students/902664/link/902631
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902666/link/902631
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 13.3 An extra student with no gender: refused to the gents admin and the coordinator, allowed to a super admin
GET {{base_url}}/admin/extra-students/902665/link/902631
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902665/link/902631
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902665/link/902631
Authorization: {{auth_lk_op10}}
HTTP 200

# 13.4 The member is outside the reach (a ladies member, a member with no gender, a ladies extra student): the answer of a member who does not exist
GET {{base_url}}/admin/extra-students/902661/link/902625
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902661/link/902626
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902662/link/902625
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902661/link/902663
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902661/link/902663
Authorization: {{auth_lk_op10}}
HTTP 422
[Asserts]
jsonpath "$.code" == "member_is_extra_student"

# 13.5 The coordinator: the member's gender must be a gender of their classes and the extra student's own
GET {{base_url}}/admin/extra-students/902667/link/902633
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "member_not_found"

# a coordinator of both genders: each gender to its own
GET {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_coord2}}
HTTP 200

GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_coord2}}
HTTP 200

# a gents extra student to a ladies member: the gender is in their reach but not the extra student's (a super admin gets other_gender)
GET {{base_url}}/admin/extra-students/902661/link/902625
Authorization: {{auth_lk_coord2}}
HTTP 404
[Asserts]
jsonpath "$.code" == "member_not_found"

GET {{base_url}}/admin/extra-students/902661/link/902625
Authorization: {{auth_lk_op10}}
HTTP 422
[Asserts]
jsonpath "$.code" == "other_gender"

# a ladies extra student in a gents class: inside the reach, then refused by the gender rule
GET {{base_url}}/admin/extra-students/902667/link/902633
Authorization: {{auth_lk_coord2}}
HTTP 422
[Asserts]
jsonpath "$.code" == "other_gender"

# 13.6 The gents admin reaches any class of their gender (902664 is in 9812)
GET {{base_url}}/admin/extra-students/902664/link/902631
Authorization: {{auth_lk_gadmin}}
HTTP 200

# 13.7 The links within the reach: the gents admin (preview, link, then the pair is gone), the ladies admin, the coordinator
GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.member.token" == 902631
jsonpath "$.extra.token" == 902661
jsonpath "$.extra.classes" count == 1
jsonpath "$.extra.classes[0].code" == "LK-G-811"
jsonpath "$.conflicts" count == 0

POST {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902631
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9811

GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.member.gender" == 2
jsonpath "$.extra.classes[0].code" == "LK-L-813"

POST {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_ladmin}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9813

POST {{base_url}}/admin/extra-students/902662/link/902632
Authorization: {{auth_lk_coord}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902632
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9811

# 13.8 The manage payload offers the link where the reach covers the class (and after the links the extra students are gone from the roster)
GET {{base_url}}/classes/9811/manage
Authorization: {{auth_lk_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true
jsonpath "$.students[?(@.token==902661)]" not exists
jsonpath "$.students[?(@.token==902631)].extraStudent" == false

GET {{base_url}}/classes/9813/manage
Authorization: {{auth_lk_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true

GET {{base_url}}/classes/9811/manage
Authorization: {{auth_lk_coord}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true

GET {{base_url}}/classes/9813/manage
Authorization: {{auth_lk_coord2}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true

# the update answer carries it too (the class is saved with its current values)
PUT {{base_url}}/classes/9811
Authorization: {{auth_lk_gadmin}}
{"languageId": 1, "startedOn": "2025-09-01", "format": "Offline", "city": "LkCity", "country": "India", "location": "Lk Hall", "teacher": 902615, "schedules": []}
HTTP 200
[Asserts]
jsonpath "$.can.link" == true

# 14. The link closes the extra student's open claims (issue 177, LINK-R28). lk_op1: 2 calls, 5 in all in this file. 902687 holds a valid claim (C31), 902688 a waiting one (C32, parked by 902677): after the
# link both are used, by the member linked to (902679 and 902670), over the member whose claim was waiting. The holdings files show the claims on both sides (the 12th block).
POST {{base_url}}/admin/extra-students/902687/link/902679
Authorization: {{auth_lk_op1}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902679
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9811

POST {{base_url}}/admin/extra-students/902688/link/902670
Authorization: {{auth_lk_op1}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902670
jsonpath "$.classIds" count == 1
jsonpath "$.classIds[0]" == 9811
