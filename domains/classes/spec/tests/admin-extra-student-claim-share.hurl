# POST /admin/extra-students/{token}/claim-link contract (issue 177, CLAIM-R1 to R3, R8): a class admin shares a claim link for one extra student. Runs against any implementation.
# Variables: base_url and auth_<alias>. The claim fixtures are in the LINK fixtures (db/synthetic/classes-link-fixtures.sql, reset on every run by tools/classes-contract.sh; its header maps every token).
# Neither stack sets a public web base (PHP: REDIRECT_URI; the new API: TSR_PUBLIC_WEB_BASE), so no share succeeds here: a share that passes every check answers 500 "Nothing was changed" on both sides (CLAIM-R8). The successful
# share (a random code, the link, the expiry) is checked on the new API only, in db/tests (TC-CLAIM-R5-01). lk_op1 shares 4 times (the limit is 30 an hour per user): restart the API between two runs in an hour.

# Every POST sends Content-Length: 0: the gateway answers a POST with no length 400 before the API sees it (as admin-deletion-confirmation-sent.hurl).

# 1. Without sign-in: 401
POST {{base_url}}/admin/extra-students/902697/claim-link
Content-Length: 0
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A member without students:link: 403 with no code
POST {{base_url}}/admin/extra-students/902697/claim-link
Content-Length: 0
Authorization: {{auth_lk_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" not exists

# 3. A coordinator with no class: students:link passes, the reach is empty: 403 with the code forbidden
POST {{base_url}}/admin/extra-students/902697/claim-link
Content-Length: 0
Authorization: {{auth_cl_coord0}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" == "forbidden"

# 4. Not an extra student: a member, a token that is not plain digits, zero
POST {{base_url}}/admin/extra-students/902671/claim-link
Content-Length: 0
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/12a/claim-link
Content-Length: 0
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

POST {{base_url}}/admin/extra-students/0/claim-link
Content-Length: 0
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 5. Everything passes and there is no public base: 500, and nothing changed (no claim for 902698)
POST {{base_url}}/admin/extra-students/902698/claim-link
Content-Length: 0
Authorization: {{auth_lk_op1}}
HTTP 500
[Asserts]
jsonpath "$.detail" == "Nothing was changed"

GET {{base_url}}/admin/extra-students/902698/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "none"
jsonpath "$.expiresAt" == null
jsonpath "$.claimedByToken" == null
