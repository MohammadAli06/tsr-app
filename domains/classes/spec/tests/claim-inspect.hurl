# GET /claims/{code} contract (issue 177, CLAIM-R13, R16 to R19): what a member sees when they open a claim link. Runs against any implementation.
# Variables: base_url and auth_<alias>. The claim fixtures are in the LINK fixtures (db/synthetic/classes-link-fixtures.sql; its header maps every token and claim: the code of Cnn is c1a1, 26 zeros and nn). The open changes nothing.
# cl_m6 opens 9 times (the limit is 60 an hour per member). A claim that is not valid shows its state and nothing else; a valid one shows the extra student only to a member who could accept it.

# 1. Without sign-in: 401
GET {{base_url}}/claims/c1a10000000000000000000000000021
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A code nothing holds, or that is not a code, is not_found (200); so is the upper-case copy of a real code
GET {{base_url}}/claims/c1a10000000000000000000000000020
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "not_found"
jsonpath "$.extra" == null

GET {{base_url}}/claims/abc
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "not_found"
jsonpath "$.extra" == null

GET {{base_url}}/claims/C1A10000000000000000000000000021
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "not_found"
jsonpath "$.extra" == null

# 3. A valid claim, opened by a member who could accept it: the extra student's name and every class they were ever in, by code
GET {{base_url}}/claims/c1a10000000000000000000000000021
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "valid"
jsonpath "$.extra.name" == "Lk Member 902684"
jsonpath "$.extra.classes" count == 3
jsonpath "$.extra.classes[0].id" == 9811
jsonpath "$.extra.classes[0].code" == "LK-G-811"
jsonpath "$.extra.classes[0].name" == "Lk Class One"
jsonpath "$.extra.classes[0].current" == true
jsonpath "$.extra.classes[1].id" == 9812
jsonpath "$.extra.classes[1].code" == "LK-G-812"
jsonpath "$.extra.classes[1].current" == false
jsonpath "$.extra.classes[2].id" == 9814
jsonpath "$.extra.classes[2].code" == "LK-G-814"
jsonpath "$.extra.classes[2].name" == "Lk Closed Class"
jsonpath "$.extra.classes[2].current" == false

# 4. A member who could not accept it (a ladies member for a gents claim; a member whose gender is not set) is refused and sees nothing of the student
GET {{base_url}}/claims/c1a10000000000000000000000000021
Authorization: {{auth_cl_lady}}
HTTP 200
[Asserts]
jsonpath "$.state" == "refused"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000021
Authorization: {{auth_cl_nog}}
HTTP 200
[Asserts]
jsonpath "$.state" == "refused"
jsonpath "$.extra" == null

# 5. A claim that is not valid shows its state alone. C22 expired, C23 cancelled, C24 used, C25 waiting for this member (cl_m6), C26 waiting for someone else: used
GET {{base_url}}/claims/c1a10000000000000000000000000022
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "expired"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000023
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "cancelled"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000024
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "used"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000025
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000026
Authorization: {{auth_cl_m6}}
HTTP 200
[Asserts]
jsonpath "$.state" == "used"
jsonpath "$.extra" == null
