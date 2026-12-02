# GET /reports/student-matrix?months=3|6|12 contract: one row per brother per Abuzar or Salman class in the caller's reach, with attendance, MCQs and what he teaches. Runs against any implementation.
# Variables: base_url, auth_<alias> and the dates asked of that side's database by tools/contract-matrix.sh: mx_today, mx_from3, mx_from6, mx_from12. Fixtures: db/synthetic/matrix-fixtures.sql (its header lists every figure).
# mx_coord reaches MX-G-1, MX-G-2, MX-G-10, MX-L-1 (ten rows at 12 months). A super or gents admin answer is large on PHP's synthetic database: each is read once, and asserts on it filter to the MX-* classes.

# TC-MATRIX-R1-01: refused before any row
GET {{base_url}}/reports/student-matrix
HTTP 401
[Asserts]
jsonpath "$.detail" == "Not authenticated"

GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.rows" not exists

GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_teacher}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.rows" not exists

# TC-MATRIX-R3-01: a bad period is 422 after the sign-in and permission checks
GET {{base_url}}/reports/student-matrix?months=7
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months=
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months=03
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months=12.0
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months=6%20
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months%5B%5D=3
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

GET {{base_url}}/reports/student-matrix?months=7
Authorization: {{auth_mx_plain}}
HTTP 403

GET {{base_url}}/reports/student-matrix?months=7
HTTP 401

# TC-MATRIX-R2-01, R4-03, R5-01, R8-01, R9-01, R10-01, R11-01, R12-01, R13-01, R14-01, R15-01, R17-01, R18-01, R19-01, R21-01: the coordinator, 12 months (the default)
GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.months" == 12
jsonpath "$.from" == "{{mx_from12}}"
jsonpath "$.to" == "{{mx_today}}"
jsonpath "$.rows" count == 10
# the order (R21): level, natural class code, name in byte order
jsonpath "$.rows[0].class" == "MX-G-1"
jsonpath "$.rows[0].level" == "SALMAN"
jsonpath "$.rows[1].class" == "MX-G-1"
jsonpath "$.rows[2].class" == "MX-G-2"
jsonpath "$.rows[2].level" == "ABUZAR"
jsonpath "$.rows[2].name" == "Mx Alpha"
jsonpath "$.rows[3].name" == "Mx Delta"
jsonpath "$.rows[4].name" == "Mx Gamma"
jsonpath "$.rows[5].name" == "Mx Twin A"
jsonpath "$.rows[6].name" == "Mx Twin B"
jsonpath "$.rows[7].name" == "mx beta"
jsonpath "$.rows[8].class" == "MX-G-10"
jsonpath "$.rows[9].class" == "MX-L-1"
# R5: only the classes of the reach; R9: none for a number with no account or a removed membership
jsonpath "$.rows[?(@.class=='MX-G-6')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-3')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-5')]" not exists
jsonpath "$.rows[?(@.token=='929027')]" not exists
jsonpath "$.rows[?(@.token=='929025')]" not exists
jsonpath "$.rows[?(@.token=='929030')]" not exists
# R10: ten fields, the token a string, the teacher blank when the class has none
jsonpath "$.rows[2].token" == "929021"
jsonpath "$.rows[2].teacher" == "Mx Teacher Eleven"
jsonpath "$.rows[2].attendance" isInteger
jsonpath "$.rows[2].mcqAttempted" isInteger
jsonpath "$.rows[2].mcqScore" isInteger
jsonpath "$.rows[2].teaches" isString
jsonpath "$.rows[2].conduction" isInteger
jsonpath "$.rows[9].token" == "929029"
jsonpath "$.rows[9].teacher" == null
# R11: a teacher number held by two accounts gives every row of the class twice
jsonpath "$.rows[?(@.class=='MX-G-1')].teacher" count == 2
jsonpath "$.rows[?(@.class=='MX-G-1')].teacher" contains "Mx Teacher One"
jsonpath "$.rows[?(@.class=='MX-G-1')].teacher" contains "Mx Teacher Two"
# R9: a number held by two accounts gives a row for each
jsonpath "$.rows[?(@.token=='929026')].name" count == 2
# Alpha in MX-G-2 (R12, R13, R14, R15, R17, R18): 2 of 4 held sessions, 2 of 2 quizzes, 2 of 5 questions, ABUZAR and MIQDAD, 4 of 5
jsonpath "$.rows[2].attendance" == 50
jsonpath "$.rows[2].mcqAttempted" == 100
jsonpath "$.rows[2].mcqScore" == 40
jsonpath "$.rows[2].teaches" == "ABUZAR, MIQDAD"
jsonpath "$.rows[2].conduction" == 80
# R19: the same Teaches and Conduction on every row of one brother
jsonpath "$.rows[0].teaches" == "ABUZAR, MIQDAD"
jsonpath "$.rows[0].conduction" == 80
jsonpath "$.rows[1].teaches" == "ABUZAR, MIQDAD"
jsonpath "$.rows[1].conduction" == 80
jsonpath "$.rows[0].attendance" == null
jsonpath "$.rows[0].mcqAttempted" == null
jsonpath "$.rows[0].mcqScore" == null
# Delta (status I, not removed: still shown): 0 of 4, 0 of 2, 0 of 5, no teaching
jsonpath "$.rows[3].attendance" == 0
jsonpath "$.rows[3].mcqAttempted" == 0
jsonpath "$.rows[3].mcqScore" == 0
jsonpath "$.rows[3].teaches" == null
jsonpath "$.rows[3].conduction" == null
# Gamma: one row although three memberships; the window starts at the joining day T-50 (R8): 1 of 3; leads a MIQDAD class with no session (R16)
jsonpath "$.rows[4].attendance" == 33
jsonpath "$.rows[4].mcqAttempted" == 0
jsonpath "$.rows[4].mcqScore" == 0
jsonpath "$.rows[4].teaches" == "MIQDAD"
jsonpath "$.rows[4].conduction" == null
# Twin A: no attendance in 4 held sessions
jsonpath "$.rows[5].attendance" == 0
# beta: 2 of 3 (a name-list row counts, R12), no answers
jsonpath "$.rows[7].attendance" == 67
jsonpath "$.rows[7].mcqAttempted" == 0
jsonpath "$.rows[7].mcqScore" == 0
jsonpath "$.rows[7].teaches" == null
jsonpath "$.rows[7].conduction" == null
# 929028: a quiz with no questions: attempted 0, score blank (R13, R14)
jsonpath "$.rows[8].name" == "=1+1 Mx Formula"
jsonpath "$.rows[8].attendance" == null
jsonpath "$.rows[8].mcqAttempted" == 0
jsonpath "$.rows[8].mcqScore" == null
# 929029: nothing to count
jsonpath "$.rows[9].attendance" == null
jsonpath "$.rows[9].mcqAttempted" == null
jsonpath "$.rows[9].mcqScore" == null
jsonpath "$.rows[9].teaches" == null
jsonpath "$.rows[9].conduction" == null

# TC-MATRIX-R4-03, R12-01, R18-01: 3 months
GET {{base_url}}/reports/student-matrix?months=3
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.months" == 3
jsonpath "$.from" == "{{mx_from3}}"
jsonpath "$.to" == "{{mx_today}}"
jsonpath "$.rows" count == 10
jsonpath "$.rows[2].name" == "Mx Alpha"
jsonpath "$.rows[2].attendance" == 67
jsonpath "$.rows[2].mcqAttempted" == 100
jsonpath "$.rows[2].mcqScore" == 40
jsonpath "$.rows[2].conduction" == 75
jsonpath "$.rows[7].attendance" == 67
jsonpath "$.rows[4].attendance" == 33

# TC-MATRIX-R4-03: 6 months
GET {{base_url}}/reports/student-matrix?months=6
Authorization: {{auth_mx_coord}}
HTTP 200
[Asserts]
jsonpath "$.months" == 6
jsonpath "$.from" == "{{mx_from6}}"
jsonpath "$.to" == "{{mx_today}}"
jsonpath "$.rows" count == 10

# TC-MATRIX-R6-01: a coordinator with no class has no row, and it is not a refusal
GET {{base_url}}/reports/student-matrix?months=6
Authorization: {{auth_mx_empty}}
HTTP 200
[Asserts]
jsonpath "$.rows" count == 0
jsonpath "$.months" == 6
jsonpath "$.from" == "{{mx_from6}}"
jsonpath "$.to" == "{{mx_today}}"

# TC-MATRIX-R5-01, R7-01, R16-01, R17-01: the super administrator, read once; asserts filter to the MX-* classes
GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_super}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-G-6')].name" == "Mx Far"
jsonpath "$.rows[?(@.class=='MX-G-6')].teacher" == null
jsonpath "$.rows[?(@.class=='MX-L-1')].name" == "Mx Lady"
jsonpath "$.rows[?(@.class=='MX-G-3')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-5')]" not exists
jsonpath "$.rows[?(@.token=='929025')]" not exists
jsonpath "$.rows[?(@.token=='929030')]" not exists
jsonpath "$.rows[?(@.name=='Mx Delta')].class" == "MX-G-2"
jsonpath "$.rows[?(@.name=='Mx Delta')].teaches" == null
jsonpath "$.rows[?(@.name=='Mx Gamma')].teaches" == "MIQDAD"
jsonpath "$.rows[?(@.name=='Mx Gamma')].conduction" == null

# TC-MATRIX-R5-01: a gents administrator sees the gents classes (Mxother included), not the ladies class
GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-G-6')].name" == "Mx Far"
jsonpath "$.rows[?(@.class=='MX-L-1')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-3')]" not exists

# TC-MATRIX-R5-01: a ladies administrator sees the ladies class and no MX gents class
GET {{base_url}}/reports/student-matrix
Authorization: {{auth_mx_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.rows[?(@.class=='MX-L-1')].name" == "Mx Lady"
jsonpath "$.rows[?(@.class=='MX-G-1')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-2')]" not exists
jsonpath "$.rows[?(@.class=='MX-G-6')]" not exists
