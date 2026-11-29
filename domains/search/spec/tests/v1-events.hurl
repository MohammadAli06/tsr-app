# POST /api/v1/events, the search-result click beacon (SRCH-R20): 204 for a valid event, 400 for anything else, both with no body.
# The write to Elasticsearch is in the background and never changes the answer. Synthetic words only.
# Variable: base_url. Cases: TC-SRCH-R20-03 (valid), TC-SRCH-R22-02 (invalid). The 429 (120 a minute) is not run here.

# A valid click as JSON
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"articles","query":"zorvath","slug":"zorvath-test-article","rank":0}
HTTP 204
[Asserts]
header "Access-Control-Allow-Origin" == "*"
header "Cache-Control" not exists
body == ""

# The beacon posts text/plain: the body is read as text
POST {{base_url}}/api/v1/events
Content-Type: text/plain;charset=UTF-8
{"type":"search_click","surface":"lectures","query":"Patience in hardship","slug":"synthetic-lecture","rank":1000}
HTTP 204

# A wrong type
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search","surface":"articles","query":"zorvath","slug":"s","rank":0}
HTTP 400
[Asserts]
body == ""

# An unknown surface
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"videos","query":"zorvath","slug":"s","rank":0}
HTTP 400

# A blank query
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"articles","query":"   ","slug":"s","rank":0}
HTTP 400

# A rank past 1000
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"articles","query":"zorvath","slug":"s","rank":1001}
HTTP 400

# A rank with a fraction
POST {{base_url}}/api/v1/events
Content-Type: application/json
{"type":"search_click","surface":"articles","query":"zorvath","slug":"s","rank":1.5}
HTTP 400

# Not JSON
POST {{base_url}}/api/v1/events
Content-Type: text/plain
```
not json
```
HTTP 400

# An empty body
POST {{base_url}}/api/v1/events
Content-Type: text/plain
```
```
HTTP 400
