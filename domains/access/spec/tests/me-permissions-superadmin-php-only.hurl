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
jsonpath "$.permissions" count == 63
jsonpath "$.permissions[39]" == "quiz-competition:take:all"
jsonpath "$.permissions[40]" == "quiz-scores:read:self"
jsonpath "$.permissions[41]" == "quiz:admin:all"
jsonpath "$.permissions[42]" == "quiz:reset:all"
jsonpath "$.permissions[43]" == "quizzes:take:enrolled"
jsonpath "$.permissions[44]" == "quran-leaderboard:read:all"
jsonpath "$.permissions[45]" == "registrations:approve:all"
jsonpath "$.permissions[46]" == "registrations:read:all"
jsonpath "$.permissions[47]" == "registrations:reject:all"
jsonpath "$.permissions[48]" == "reports:read:all"
jsonpath "$.permissions[49]" == "sessions:create:all"
jsonpath "$.permissions[50]" == "sessions:read:enrolled"
jsonpath "$.permissions[51]" == "sessions:update:all"
jsonpath "$.permissions[52]" == "spot-quizzes:manage:all"
jsonpath "$.permissions[53]" == "standard-mcqs:update:all"
jsonpath "$.permissions[54]" == "students:enrol:all"
jsonpath "$.permissions[55]" == "students:link:all"
jsonpath "$.permissions[56]" == "students:transfer:all"
jsonpath "$.permissions[57]" == "summary-report:read:all"
jsonpath "$.permissions[58]" == "syllabus:read:all"
jsonpath "$.permissions[59]" == "syllabus:update:all"
jsonpath "$.permissions[60]" == "teachers:lookup:all"
jsonpath "$.permissions[61]" == "teachers:read:all"
jsonpath "$.permissions[62]" == "whatsapp:manage:all"
