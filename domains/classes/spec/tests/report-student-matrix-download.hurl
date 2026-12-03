# GET /reports/student-matrix/download?format=xlsx|pdf&months=3|6|12 contract: the Student Matrix as a file. Runs against any implementation (xlsx cells are compared by tools/export-parity.sh and db/tests).
# Variables: base_url, auth_<alias>, mx_today, mx_from3, mx_from6, mx_from12 (tools/contract-matrix.sh). PHP's order: the format is checked BEFORE the sign-in, so an unsigned bad format is 422 and an unsigned good one 401.

# TC-MATRIX-R25-01: a bad format is 422 first, signed in or not
GET {{base_url}}/reports/student-matrix/download
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/reports/student-matrix/download?format=csv
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/reports/student-matrix/download?format=XLSX
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/reports/student-matrix/download?format=xlsx%20
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

GET {{base_url}}/reports/student-matrix/download?format=csv
Authorization: {{auth_mx_plain}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "format must be xlsx or pdf"

# TC-MATRIX-R1-01: a good format needs the sign-in (401), then reports:read (403)
GET {{base_url}}/reports/student-matrix/download?format=pdf
HTTP 401

GET {{base_url}}/reports/student-matrix/download?format=xlsx
HTTP 401
[Asserts]
jsonpath "$.detail" == "Not authenticated"

GET {{base_url}}/reports/student-matrix/download?format=xlsx
Authorization: {{auth_mx_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/reports/student-matrix/download?format=xlsx
Authorization: {{auth_mx_teacher}}
HTTP 403

# TC-MATRIX-R3-01: the period is checked after the permission
GET {{base_url}}/reports/student-matrix/download?format=xlsx&months=7
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

# TC-MATRIX-R24-01: xlsx, 3 months: a zip package, the spreadsheet type, a name made of the period
GET {{base_url}}/reports/student-matrix/download?format=xlsx&months=3
Authorization: {{auth_mx_coord}}
HTTP 200
Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
Content-Disposition: attachment; filename="Student-matrix-{{mx_from3}}-to-{{mx_today}}.xlsx"
[Asserts]
bytes startsWith hex,504b;

# TC-MATRIX-R24-01, R29-01: pdf without months is the 12 month period
GET {{base_url}}/reports/student-matrix/download?format=pdf
Authorization: {{auth_mx_coord}}
HTTP 200
Content-Type: application/pdf
Content-Disposition: attachment; filename="Student-matrix-{{mx_from12}}-to-{{mx_today}}.pdf"
[Asserts]
bytes startsWith hex,25504446;

# TC-MATRIX-R6-01: a coordinator with no class gets a file with no rows, named with the period
GET {{base_url}}/reports/student-matrix/download?format=xlsx&months=6
Authorization: {{auth_mx_empty}}
HTTP 200
Content-Disposition: attachment; filename="Student-matrix-{{mx_from6}}-to-{{mx_today}}.xlsx"
[Asserts]
bytes startsWith hex,504b;

GET {{base_url}}/reports/student-matrix/download?format=pdf&months=6
Authorization: {{auth_mx_empty}}
HTTP 200
Content-Disposition: attachment; filename="Student-matrix-{{mx_from6}}-to-{{mx_today}}.pdf"
[Asserts]
bytes startsWith hex,25504446;
