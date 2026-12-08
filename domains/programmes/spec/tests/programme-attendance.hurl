# Run on the synthetic stack with the access-contract variables for the auth emulator.
GET {{base_url}}/admin/programmes/1
HTTP 401

POST {{emulator_url}}/projects/{{project_id}}/accounts
Authorization: Bearer owner
Content-Type: application/json
{"email":"{{superadmin_email}}","password":"{{emulator_password}}","emailVerified":true}
HTTP *

POST {{emulator_url}}/accounts:signInWithPassword?key=local
Content-Type: application/json
{"email":"{{superadmin_email}}","password":"{{emulator_password}}","returnSecureToken":true}
HTTP 200
[Captures]
admin: jsonpath "$.idToken"

POST {{base_url}}/admin/programmes/1
Authorization: Bearer {{admin}}
Content-Type: application/json
{"name":"Workbook contract programme"}
HTTP 200
[Captures]
programme: jsonpath "$.id"

POST {{base_url}}/admin/programmes/1/{{programme}}/rosters
Authorization: Bearer {{admin}}
Content-Type: application/json
{"name":"Workbook contract roster"}
HTTP 200
[Captures]
roster: jsonpath "$.id"

PUT {{base_url}}/admin/programmes/1/rosters/{{roster}}/members
Authorization: Bearer {{admin}}
Content-Type: application/json
{"previous":[],"tokens":[900001]}
HTTP 204

POST {{base_url}}/admin/programmes/1/rosters/{{roster}}/sessions
Authorization: Bearer {{admin}}
Content-Type: application/json
{"date":"2026-12-07"}
HTTP 204

GET {{base_url}}/admin/programmes/1/rosters/{{roster}}/workbook
Authorization: Bearer {{admin}}
HTTP 200
[Asserts]
header "Content-Type" contains "spreadsheetml"
bytes count > 100

GET {{base_url}}/admin/programmes/2/rosters/{{roster}}/workbook
Authorization: Bearer {{admin}}
HTTP 404
