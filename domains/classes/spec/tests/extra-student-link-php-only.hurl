# The extra-student link for a gender admin, a ladies admin and a class coordinator, on PHP ONLY (issue 169; the reach is issue 170): PHP lets them preview and link within their reach, and a person outside it reads as a person
# who does not exist. The new API refuses all three with 403 "forbidden" until issue 170 (extra-student-link-new-api.hurl). Variables: base_url and auth_<alias> (lk_gadmin 902611, lk_ladmin 902612, lk_coord 902613, assigned class 9811).
# Fixtures: gents extra students 902661 and 902662 in class 9811 and 902664 in 9812, a ladies extra student 902663 in class 9813; members 902631 and 902632 (gents), 902633 (ladies), 902625 (ladies, for the member's gender). Each operator makes at most 8 calls.

# 1. The ladies admin: a gents extra student is outside their reach
GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_ladmin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This student is not an extra student"
jsonpath "$.code" == "not_extra_student"

# 2. The gents admin: a ladies extra student is outside their reach; a ladies member is outside it too (a member who does not exist to them)
GET {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

GET {{base_url}}/admin/extra-students/902661/link/902625
Authorization: {{auth_lk_gadmin}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "No registered member has this token"
jsonpath "$.code" == "member_not_found"

# 3. The coordinator: an extra student of a class that is not assigned to them (class 9812)
GET {{base_url}}/admin/extra-students/902664/link/902631
Authorization: {{auth_lk_coord}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 4. Within the reach: the preview, the link, then the pair is gone (gents admin, gents extra student and member)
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

# 5. The ladies admin links the ladies extra student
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
jsonpath "$.classIds[0]" == 9813

# 6. The coordinator links an extra student of the assigned class
POST {{base_url}}/admin/extra-students/902662/link/902632
Authorization: {{auth_lk_coord}}
{"resolutions": []}
HTTP 200
[Asserts]
jsonpath "$.linked" == true
jsonpath "$.memberToken" == 902632
jsonpath "$.classIds[0]" == 9811

# 7. The manage payload offers the link where the reach covers the class (and the class roster flags the extra students)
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
