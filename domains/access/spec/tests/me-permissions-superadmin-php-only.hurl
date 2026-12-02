# GET /me/permissions for the super admin on PHP: the number of permissions and the end of the list, which PHP has without search-report:read:all.
# The rest of the answer is asserted in me-permissions.hurl. Runs on PHP only (tools/access-contract.sh parity). Variables as me-permissions.hurl.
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
jsonpath "$.permissions" count == 61
jsonpath "$.permissions[47]" == "sessions:create:all"
jsonpath "$.permissions[48]" == "sessions:read:enrolled"
jsonpath "$.permissions[49]" == "sessions:update:all"
jsonpath "$.permissions[50]" == "spot-quizzes:manage:all"
jsonpath "$.permissions[51]" == "standard-mcqs:update:all"
jsonpath "$.permissions[52]" == "students:enrol:all"
jsonpath "$.permissions[53]" == "students:link:all"
jsonpath "$.permissions[54]" == "students:transfer:all"
jsonpath "$.permissions[55]" == "summary-report:read:all"
jsonpath "$.permissions[56]" == "syllabus:read:all"
jsonpath "$.permissions[57]" == "syllabus:update:all"
jsonpath "$.permissions[58]" == "teachers:lookup:all"
jsonpath "$.permissions[59]" == "teachers:read:all"
jsonpath "$.permissions[60]" == "whatsapp:manage:all"
