# The feedback review queue: GET /admin/feedback, POST /admin/feedback/{id}/handle and /unhandle. Permission feedback:review (a super admin has it; role 0 holds it only by a named grant).
# The rows are loaded by db/synthetic/edge-fixtures.sql and tools/parity-php/edge-fixtures.sql (header of the PHP file): feedback 927001 to 927008, the whole feedback table cleared first, because the counts cover the whole queue.
# Run by tools/contract-edge.sh test and parity, after the access log files (this reviewer is a super admin, so every call writes an admin access row). Runs against any implementation.
# Variables: base_url, auth_edge_fb_admin (super admin), auth_edge_fb_named (role 0 with the grant), auth_edge_plain, auth_edge_gents (gents admin, no feedback:review).
# PHP keeps the 120 calls an hour limits in a file on its host: this file makes about 10 lists and 8 marks per reviewer, so do not run the parity side more than about 10 times in an hour (a 429 follows).
# The cases that assert order and the counts come first; the marks come after them. Expected order: 927002, 927001, 927003, 927004, 927007, 927006, 927008, 927005; unhandled 4, handled 4.
# Former members: 927003 (no user), 927004 (the member's deletion is complete; the name is not blank), 927005 (a blank name).

# 1. Without sign-in: 401, on all three routes
GET {{base_url}}/admin/feedback
HTTP 401
[Asserts]
jsonpath "$.detail" exists

POST {{base_url}}/admin/feedback/927001/handle
Content-Length: 0
HTTP 401
[Asserts]
jsonpath "$.detail" exists

POST {{base_url}}/admin/feedback/927001/unhandle
Content-Length: 0
HTTP 401
[Asserts]
jsonpath "$.detail" exists

# 2. The page fields: the newest unhandled item first, nothing else in an item than these seven fields
GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
header "Content-Type" startsWith "application/json"
jsonpath "$.items" count == 8
jsonpath "$.items[0].id" == 927002
jsonpath "$.items[0].text" == "zorvath feedback 2"
jsonpath "$.items[0].createdAt" == "2026-01-06T10:00:00"
jsonpath "$.items[0].isHandled" == false
jsonpath "$.items[0].handledAt" == null
jsonpath "$.items[0].handledBy" == null
jsonpath "$.items[0].sender.name" == "Edge Member 927002"
jsonpath "$.items[0].sender.token" == 927002
jsonpath "$.items[0].*" count == 7
jsonpath "$.items[0].sender.*" count == 2
jsonpath "$.items[1].id" == 927001
jsonpath "$.items[1].text" == "zorvath feedback 1 & more"
jsonpath "$.items[4].id" == 927007
jsonpath "$.items[4].isHandled" == true
jsonpath "$.items[4].handledAt" == "2026-01-12T10:00:00"
jsonpath "$.items[4].handledBy" isInteger
jsonpath "$.items[4].handledByName" not exists
jsonpath "$.page" == 1
jsonpath "$.pageSize" == 50

# 3. The order: unhandled first (newest sent first), then handled (newest handled first; a tie by the newer item), so 927008 (sent last, handled before 927006 and 927007) is not first of the handled
GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.items[0].id" == 927002
jsonpath "$.items[1].id" == 927001
jsonpath "$.items[2].id" == 927003
jsonpath "$.items[3].id" == 927004
jsonpath "$.items[4].id" == 927007
jsonpath "$.items[5].id" == 927006
jsonpath "$.items[6].id" == 927008
jsonpath "$.items[7].id" == 927005

# 4. Former members: no user, a completed deletion, a blank name
GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.items[2].id" == 927003
jsonpath "$.items[2].sender.name" == "Former member"
jsonpath "$.items[2].sender.token" == null
jsonpath "$.items[3].id" == 927004
jsonpath "$.items[3].sender.name" == "Former member"
jsonpath "$.items[3].sender.token" == null
jsonpath "$.items[7].id" == 927005
jsonpath "$.items[7].sender.name" == "Former member"
jsonpath "$.items[7].sender.token" == null
jsonpath "$.items[7].sender.*" count == 2
jsonpath "$.items[1].sender.name" == "Edge Member 927003"

# 5. The counts cover the whole queue, and paging
GET {{base_url}}/admin/feedback?page=2&pageSize=2
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.items[0].id" == 927003
jsonpath "$.items[1].id" == 927004
jsonpath "$.counts.unhandled" == 4
jsonpath "$.counts.handled" == 4
jsonpath "$.counts.*" count == 2
jsonpath "$.page" == 2
jsonpath "$.pageSize" == 2

# 6. Bad paging numbers are read as PHP reads an integer: never an error
GET {{base_url}}/admin/feedback?pageSize=0
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.pageSize" == 1
jsonpath "$.items" count == 1

GET {{base_url}}/admin/feedback?pageSize=500
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.pageSize" == 100

GET {{base_url}}/admin/feedback?page=-1&pageSize=abc
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.page" == 1
jsonpath "$.pageSize" == 1

GET {{base_url}}/admin/feedback?pageSize=
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.pageSize" == 1

# 7. Without feedback:review: 403 on all three routes, and nothing changed
GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_gents}}
HTTP 403

POST {{base_url}}/admin/feedback/927002/handle
Authorization: {{auth_edge_gents}}
Content-Length: 0
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

POST {{base_url}}/admin/feedback/927005/unhandle
Authorization: {{auth_edge_plain}}
Content-Length: 0
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"

GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_admin}}
HTTP 200
[Asserts]
jsonpath "$.items[0].id" == 927002
jsonpath "$.items[0].isHandled" == false
jsonpath "$.items[7].id" == 927005
jsonpath "$.items[7].isHandled" == true
jsonpath "$.counts.unhandled" == 4
jsonpath "$.counts.handled" == 4

# 8. Handle (by a reviewer who holds the permission by name): the item comes back handled, and it moves after the unhandled items
POST {{base_url}}/admin/feedback/927001/handle
Authorization: {{auth_edge_fb_named}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.id" == 927001
jsonpath "$.item.isHandled" == true
jsonpath "$.item.handledAt" matches /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$/
jsonpath "$.item.handledBy" isInteger
jsonpath "$.item.handledByName" not exists
jsonpath "$.item.sender.name" == "Edge Member 927003"
jsonpath "$.item.*" count == 7

GET {{base_url}}/admin/feedback
Authorization: {{auth_edge_fb_named}}
HTTP 200
[Asserts]
jsonpath "$.items[0].id" == 927002
jsonpath "$.items[1].id" == 927003
jsonpath "$.items[2].id" == 927004
jsonpath "$.items[3].id" == 927001
jsonpath "$.items[4].id" == 927007
jsonpath "$.items[5].id" == 927006
jsonpath "$.items[6].id" == 927008
jsonpath "$.items[7].id" == 927005
jsonpath "$.counts.unhandled" == 3
jsonpath "$.counts.handled" == 5

# 9. Unhandle: handledAt and handledBy are cleared
POST {{base_url}}/admin/feedback/927001/unhandle
Authorization: {{auth_edge_fb_named}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.id" == 927001
jsonpath "$.item.isHandled" == false
jsonpath "$.item.handledAt" == null
jsonpath "$.item.handledBy" == null

# 10. A repeated mark changes nothing: an item already handled stays as it was, an item not handled stays so
POST {{base_url}}/admin/feedback/927006/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.isHandled" == true
jsonpath "$.item.handledAt" == "2026-01-12T10:00:00"

POST {{base_url}}/admin/feedback/927002/unhandle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 200
[Asserts]
jsonpath "$.item.isHandled" == false
jsonpath "$.item.handledAt" == null
jsonpath "$.item.handledBy" == null

# 11. An item that does not exist: 404, for a malformed number, 0, a negative number, 19 digits and a number of no item
POST {{base_url}}/admin/feedback/abc/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"

POST {{base_url}}/admin/feedback/0/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"

POST {{base_url}}/admin/feedback/-1/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"

POST {{base_url}}/admin/feedback/1234567890123456789/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"

POST {{base_url}}/admin/feedback/99999999/handle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"

POST {{base_url}}/admin/feedback/abc/unhandle
Authorization: {{auth_edge_fb_admin}}
Content-Length: 0
HTTP 404
[Asserts]
jsonpath "$.detail" == "Feedback item not found"
