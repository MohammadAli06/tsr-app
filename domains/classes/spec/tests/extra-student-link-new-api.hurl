# The extra-student link for a gender admin, a ladies admin and a class coordinator, on the NEW API only (issue 169, LINK-R1 and LINK-D4): they hold students:link at the gender or assigned reach, and the reach is empty until
# issue 170, so the preview and the link refuse them with 403 and the code "forbidden", count the call (each makes 6 here, of the 30 an hour) and change nothing. PHP lets each of them link within their reach:
# extra-student-link-php-only.hurl pins that. Variables: base_url and auth_<alias> (lk_gadmin 902611, lk_ladmin 902612, lk_coord 902613); the pairs are in the LINK fixtures and none is linked here.

GET {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" == "forbidden"

GET {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_ladmin}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" == "forbidden"

GET {{base_url}}/admin/extra-students/902662/link/902632
Authorization: {{auth_lk_coord}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.code" == "forbidden"

# the link, with a well-formed body: the same
POST {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
{"resolutions": []}
HTTP 403
[Asserts]
jsonpath "$.code" == "forbidden"

POST {{base_url}}/admin/extra-students/902663/link/902633
Authorization: {{auth_lk_ladmin}}
{"resolutions": []}
HTTP 403
[Asserts]
jsonpath "$.code" == "forbidden"

POST {{base_url}}/admin/extra-students/902662/link/902632
Authorization: {{auth_lk_coord}}
{"resolutions": []}
HTTP 403
[Asserts]
jsonpath "$.code" == "forbidden"

# a body that is not a list is refused first, as on PHP (422 before the reach)
POST {{base_url}}/admin/extra-students/902661/link/902631
Authorization: {{auth_lk_gadmin}}
{"resolutions": "not a list"}
HTTP 422
[Asserts]
jsonpath "$.code" == "invalid_resolutions"

# nothing was linked: the roster still shows the extra students, and the manage payload does not offer the link
GET {{base_url}}/classes/9811/manage
Authorization: {{auth_lk_gadmin}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == false
jsonpath "$.students[?(@.token==902661)].extraStudent" == true
jsonpath "$.students[?(@.token==902662)].extraStudent" == true

GET {{base_url}}/classes/9813/manage
Authorization: {{auth_lk_ladmin}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == false
jsonpath "$.students[?(@.token==902663)].extraStudent" == true

GET {{base_url}}/classes/9811/manage
Authorization: {{auth_lk_coord}}
HTTP 200
[Asserts]
jsonpath "$.can.link" == false
