# GET /search/report contract: what people searched for in the Library over a period (issue 159, SRCH-R23 to R31). New API only: PHP has no such route.
# Needs a stack that runs Elasticsearch with content-refresh and library-search-feed: the default test stack, or a lane started with TSR_LANE_WORKERS=library-search-feed.
# Variables: base_url, auth_edge_search (super admin), auth_edge_plain (a member with no role): the tokens of tools/contract-edge.sh test --prepare.
# The counts are asserted with >=, because every run of this file adds the same three searches to the day. Synthetic words only.
# Cases: TC-SRCH-R28-01 (401), TC-SRCH-R28-02 (403), TC-SRCH-R29-01 (422, a sample; the full list is SearchReport.Tests.cs), TC-SRCH-R24-02 (the lists).

# TC-SRCH-R28-01: no sign-in, no list
GET {{base_url}}/search/report?from=2026-11-01&to=2026-11-30
HTTP 401
[Asserts]
jsonpath "$.detail" exists
jsonpath "$.top" not exists

# TC-SRCH-R28-02: a member who is not a super admin and holds no named grant
GET {{base_url}}/search/report?from=2026-11-01&to=2026-11-30
Authorization: {{auth_edge_plain}}
HTTP 403
[Asserts]
jsonpath "$.detail" == "You do not have permission to do that"
jsonpath "$.top" not exists

# The permission is checked before the period: a bad period is still 403 for that member
GET {{base_url}}/search/report
Authorization: {{auth_edge_plain}}
HTTP 403

# TC-SRCH-R29-01: the first day is missing
GET {{base_url}}/search/report?to=2026-11-30
Authorization: {{auth_edge_search}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The first day is missing or is not a date"

# The last day is not a date
GET {{base_url}}/search/report?from=2026-11-01&to=30-11-2026
Authorization: {{auth_edge_search}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The last day is missing or is not a date"

# The last day is before the first
GET {{base_url}}/search/report?from=2026-11-30&to=2026-11-01
Authorization: {{auth_edge_search}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The last day is before the first day"

# 91 days
GET {{base_url}}/search/report?from=2026-01-01&to=2026-04-01
Authorization: {{auth_edge_search}}
HTTP 422
[Asserts]
jsonpath "$.detail" == "The period is longer than 90 days"

# 90 days is allowed
GET {{base_url}}/search/report?from=2026-01-01&to=2026-03-31
Authorization: {{auth_edge_search}}
HTTP 200
[Asserts]
jsonpath "$.from" == "2026-01-01"
jsonpath "$.to" == "2026-03-31"
jsonpath "$.no_results" isCollection
jsonpath "$.top" isCollection
jsonpath "$.left_out" isInteger

# TC-SRCH-R24-02: three first-page searches, one finding nothing. The server's own day (UTC) is read from the first answer.
GET {{base_url}}/api/v1/search?q=zorvath
HTTP 200
[Captures]
today: header "Date" toDate "%a, %d %b %Y %H:%M:%S GMT" dateFormat "%Y-%m-%d"
[Asserts]
jsonpath "$.data.results" count >= 1

GET {{base_url}}/api/v1/search?q=Zorvath
HTTP 200

GET {{base_url}}/api/v1/search?q=qzxreportprobe
HTTP 200
[Asserts]
jsonpath "$.data.results" count == 0

# A result click is never counted as a search
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"articles","query":"qzxclickprobe","slug":"the-zorvath-timetable","rank":0}
HTTP 204

# The events are written in the background, so the report is asked again until it holds them (up to 10 times, 1 second apart)
GET {{base_url}}/search/report?from={{today}}&to={{today}}
Authorization: {{auth_edge_search}}
[Options]
retry: 10
retry-interval: 1s
HTTP 200
[Asserts]
jsonpath "$.from" == {{today}}
jsonpath "$.to" == {{today}}
jsonpath "$.top[?(@.query=='zorvath')].surface" == "articles"
jsonpath "$.top[?(@.query=='zorvath')].searches" >= 2
jsonpath "$.top[?(@.query=='zorvath')].no_results" == 0
jsonpath "$.top[?(@.query=='qzxreportprobe')].searches" >= 1
jsonpath "$.no_results[?(@.query=='qzxreportprobe')].surface" == "articles"
jsonpath "$.no_results[?(@.query=='qzxreportprobe')].searches" >= 1
jsonpath "$.no_results[?(@.query=='zorvath')]" not exists
jsonpath "$.top[?(@.query=='qzxclickprobe')]" not exists
jsonpath "$.top[?(@.query=='Zorvath')]" not exists
# Every search this stack records is usable, and a click is not a search: were clicks read, each would be counted here (it has no result count)
jsonpath "$.left_out" == 0

# A day before any search was recorded: two empty lists (SRCH-R27)
GET {{base_url}}/search/report?from=2020-01-01&to=2020-01-01
Authorization: {{auth_edge_search}}
HTTP 200
[Asserts]
jsonpath "$.no_results" count == 0
jsonpath "$.top" count == 0
jsonpath "$.left_out" == 0

# A day after today is allowed and holds no event, up to the last day a date can hold
GET {{base_url}}/search/report?from=9999-12-01&to=9999-12-31
Authorization: {{auth_edge_search}}
HTTP 200
[Asserts]
jsonpath "$.to" == "9999-12-31"
jsonpath "$.no_results" count == 0
jsonpath "$.top" count == 0
jsonpath "$.left_out" == 0
