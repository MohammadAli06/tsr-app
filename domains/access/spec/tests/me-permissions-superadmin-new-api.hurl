# GET /me/permissions for the super admin on the new API: the number of permissions and the end of the list, with search-report:read:all (the search
# report, issue 159), which PHP does not have. The rest of the answer is asserted in me-permissions.hurl. Runs on the new API only
# (tools/access-contract.sh dev|test). Variables as me-permissions.hurl.
POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email": "{{superadmin_email}}", "password": "{{emulator_password}}", "emailVerified": true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email": "{{superadmin_email}}", "password": "{{emulator_password}}", "returnSecureToken": true}
HTTP 200
[Captures]
superadmin_token: jsonpath "$.idToken"

GET {{base_url}}/me/permissions
Authorization: Bearer {{superadmin_token}}
HTTP 200
[Asserts]
jsonpath "$.permissions" count == 64
jsonpath "$.permissions[49]" == "search-report:read:all"
jsonpath "$.permissions[50]" == "sessions:create:all"
jsonpath "$.permissions[51]" == "sessions:read:enrolled"
jsonpath "$.permissions[52]" == "sessions:update:all"
jsonpath "$.permissions[53]" == "spot-quizzes:manage:all"
jsonpath "$.permissions[54]" == "standard-mcqs:update:all"
jsonpath "$.permissions[55]" == "students:enrol:all"
jsonpath "$.permissions[56]" == "students:link:all"
jsonpath "$.permissions[57]" == "students:transfer:all"
jsonpath "$.permissions[58]" == "summary-report:read:all"
jsonpath "$.permissions[59]" == "syllabus:read:all"
jsonpath "$.permissions[60]" == "syllabus:update:all"
jsonpath "$.permissions[61]" == "teachers:lookup:all"
jsonpath "$.permissions[62]" == "teachers:read:all"
jsonpath "$.permissions[63]" == "whatsapp:manage:all"
