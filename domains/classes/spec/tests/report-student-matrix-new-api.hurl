# The Student Matrix cases that run on the new API only (tools/contract-matrix.sh skips this file on PHP).
# Variables: base_url, auth_<alias>, mx_today, mx_from12.

# MATRIX-D7: a months[] key is refused whatever follows it (PHP: 6 months when a plain months= comes last)
GET {{base_url}}/reports/student-matrix?months%5B%5D=3&months=6
Authorization: {{auth_mx_coord}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "months must be 3, 6 or 12"

# TC-MATRIX-R29-01: an administrator's pdf (PHP's Dompdf can run out of memory on the whole synthetic database)
GET {{base_url}}/reports/student-matrix/download?format=pdf
Authorization: {{auth_mx_super}}
HTTP 200
Content-Type: application/pdf
Content-Disposition: attachment; filename="Student-matrix-{{mx_from12}}-to-{{mx_today}}.pdf"
[Asserts]
bytes startsWith hex,25504446;
