# A grant to oneself, PHP only: PHP has no self guard here (finding 10), so a super admin's grant to themself reaches the "already held" check. Since tsr-account PR 1254 the super admin role holds every grantable permission, so that check answers 409 and nothing is written. The new API refuses with 422 before it: see admin-permission-self-new-api.hurl.
# Variables: base_url and auth_grants_<token> (tools/contract-grants.sh). Changes no member: the request is refused.

POST {{base_url}}/admin/permissions/members/925002/grants
Authorization: {{auth_grants_925002}}
{"permission": "quiz:admin:all", "reason": "Self grant"}
HTTP 409
[Asserts]
jsonpath "$.detail" == "The member already holds that permission"

GET {{base_url}}/admin/permissions/members/925002
Authorization: {{auth_grants_925001}}
HTTP 200
[Asserts]
jsonpath "$.granted" count == 0
