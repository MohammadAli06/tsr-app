# POST /claims/{code}/accept contract (issue 177, CLAIM-R13, R16, R21 to R26): a member accepts a claim link and takes over the extra student's history. Runs against any implementation.
# Variables: base_url and auth_<alias>. The claim fixtures are in the LINK fixtures (db/synthetic/classes-link-fixtures.sql; its header maps every token and claim: the code of Cnn is c1a1, 26 zeros and nn). Every run starts from a full reset.
# cl_m3 makes 7 accepts and 1 open (the limit is 20 and 60 an hour per member); lk_op1 reads the state 3 times. What the members hold afterwards is compared in the holdings files of both sides (the pair 902681 to 902671, and the claims).

# Every POST sends Content-Length: 0: the gateway answers a POST with no length 400 before the API sees it (as admin-deletion-confirmation-sent.hurl).

# 1. Without sign-in: 401
POST {{base_url}}/claims/c1a10000000000000000000000000011/accept
Content-Length: 0
HTTP 401
[Asserts]
jsonpath "$.detail" matches /\S/

# 2. A code nothing holds: 404 not_found
POST {{base_url}}/claims/c1a10000000000000000000000000020/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 404
[Asserts]
jsonpath "$.detail" == "This link was not found"
jsonpath "$.code" == "not_found"

# 3. The accept that moves everything (C11: no clash): linked; the claim is used; the extra student is gone
POST {{base_url}}/claims/c1a10000000000000000000000000011/accept
Content-Length: 0
Authorization: {{auth_cl_m1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "linked"

GET {{base_url}}/claims/c1a10000000000000000000000000011
Authorization: {{auth_cl_m1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "used"
jsonpath "$.extra" == null

POST {{base_url}}/claims/c1a10000000000000000000000000011/accept
Content-Length: 0
Authorization: {{auth_cl_m1}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "This link has already been used"
jsonpath "$.code" == "used"

GET {{base_url}}/admin/extra-students/902681/claim-link
Authorization: {{auth_lk_op1}}
HTTP 404
[Asserts]
jsonpath "$.code" == "not_extra_student"

# 4. Refused, and the claim is left valid: a member with no gender (C13), an extra student with a guardian link (C14), a sharer who may no longer link (C15), a ladies member for a coordinator's gents class (C19)
POST {{base_url}}/claims/c1a10000000000000000000000000013/accept
Content-Length: 0
Authorization: {{auth_cl_nog}}
HTTP 409
[Asserts]
jsonpath "$.detail" == "This link can no longer be accepted. Ask for a new one."
jsonpath "$.code" == "refused"

POST {{base_url}}/claims/c1a10000000000000000000000000014/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 409
[Asserts]
jsonpath "$.code" == "refused"

POST {{base_url}}/claims/c1a10000000000000000000000000015/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 409
[Asserts]
jsonpath "$.code" == "refused"

POST {{base_url}}/claims/c1a10000000000000000000000000019/accept
Content-Length: 0
Authorization: {{auth_cl_lady}}
HTTP 409
[Asserts]
jsonpath "$.code" == "refused"

GET {{base_url}}/admin/extra-students/902689/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "valid"

# 5. A clash of records: the claim waits for a super admin (C12: 902682 and 902672 are both in class 9811). Again: still waiting for the same member; another member: used
POST {{base_url}}/claims/c1a10000000000000000000000000012/accept
Content-Length: 0
Authorization: {{auth_cl_m2}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"

POST {{base_url}}/claims/c1a10000000000000000000000000012/accept
Content-Length: 0
Authorization: {{auth_cl_m2}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"

POST {{base_url}}/claims/c1a10000000000000000000000000012/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "This link has already been used"
jsonpath "$.code" == "used"

GET {{base_url}}/claims/c1a10000000000000000000000000012
Authorization: {{auth_cl_m3}}
HTTP 200
[Asserts]
jsonpath "$.state" == "used"
jsonpath "$.extra" == null

GET {{base_url}}/claims/c1a10000000000000000000000000012
Authorization: {{auth_cl_m2}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"
jsonpath "$.extra" == null

GET {{base_url}}/admin/extra-students/902682/claim-link
Authorization: {{auth_lk_op1}}
HTTP 200
[Asserts]
jsonpath "$.state" == "waiting"
jsonpath "$.claimedByToken" == 902672

# 6. A claim that is no longer valid: C16 expired, C17 cancelled, C18 used
POST {{base_url}}/claims/c1a10000000000000000000000000016/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "This link has expired. Ask for a new one."
jsonpath "$.code" == "expired"

POST {{base_url}}/claims/c1a10000000000000000000000000017/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "This link was cancelled. Ask for a new one."
jsonpath "$.code" == "cancelled"

POST {{base_url}}/claims/c1a10000000000000000000000000018/accept
Content-Length: 0
Authorization: {{auth_cl_m3}}
HTTP 410
[Asserts]
jsonpath "$.detail" == "This link has already been used"
jsonpath "$.code" == "used"
