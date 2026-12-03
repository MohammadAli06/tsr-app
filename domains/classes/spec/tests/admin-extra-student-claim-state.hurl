# GET /admin/extra-students/{token}/claim-link contract (issue 177, CLAIM-R1 to R4, R9): the newest claim of an extra student as Edit student shows it. Runs against any implementation.
# Variables: base_url and auth_<alias>. The claim fixtures are in the LINK fixtures (db/synthetic/classes-link-fixtures.sql; its header maps every token). The read changes nothing and has no limit; lk_op1 reads 12 times in all the claim files.
# The expiry is compared by its form only: it is a time from the clock of each side.

# 1. Without sign-in: 401
GET {{base_url}}/admin/extra-students/902693/claim-link
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A member without students:link: 403 with no code; a coordinator with no class: 403 with the code forbidden
GET {{base_url}}/admin/extra-students/902693/claim-link
Authorization: {{auth_lk_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" not exists

GET {{base_url}}/admin/extra-students/902693/claim-link
Authorization: {{auth_cl_coord0}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" == "forbidden"

# 3. Not an extra student
GET {{base_url}}/admin/extra-students/902671/claim-link
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/12a/claim-link
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/0/claim-link
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 4. The reach: the gents admin does not reach a ladies student, the ladies admin does; the coordinator of class 9811 reaches 902694 (in 9811) and not 902697 (in 9813)
GET {{base_url}}/admin/extra-students/902697/claim-link
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902697/claim-link
Authorization: {{auth_lk_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.state" == "none"

GET {{base_url}}/admin/extra-students/902694/claim-link
Authorization: {{auth_lk_coord}}
HTTP 200
[Asserts]
jsonpath "$.state" == "valid"

GET {{base_url}}/admin/extra-students/902697/claim-link
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 5. The newest claim decides. 902693 none; 902694 a valid one (an older one cancelled); 902686 valid but past its time; 902695 the newest is used; 902696 waiting for 902677
GET {{base_url}}/admin/extra-students/902693/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "none"
jsonpath "$.expiresAt" == null
jsonpath "$.claimedByToken" == null

GET {{base_url}}/admin/extra-students/902694/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "valid"
jsonpath "$.expiresAt" matches "^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}$"
jsonpath "$.claimedByToken" == null

GET {{base_url}}/admin/extra-students/902686/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "expired"
jsonpath "$.expiresAt" == null
jsonpath "$.claimedByToken" == null

GET {{base_url}}/admin/extra-students/902695/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "none"
jsonpath "$.expiresAt" == null
jsonpath "$.claimedByToken" == null

GET {{base_url}}/admin/extra-students/902696/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"
jsonpath "$.expiresAt" == null
jsonpath "$.claimedByToken" == 902677
