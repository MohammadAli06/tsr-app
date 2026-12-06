"""Check 3 of the cut-over: replay GET routes for a sample of members against PHP and against this API, compare the answers.

Both sides must hold the same data: PHP answers from a copy of the real database (tools/read-parity/compose.yml), this API from
the dev stack loaded from the same source. THE DATA IS REAL: this tool prints and writes counts, route paths and JSON key paths
only. No value, name, email or token is printed, logged or written to a file; emails and tokens live in memory for the run.

Usage: uv run python tools/read-parity/read_parity.py [--per-role N] [--per-group N] [--own-paths] [--routes FILE] [--only SUBSTRING] [--out DIR]
"""
from __future__ import annotations

import argparse
import csv
import datetime
import hashlib
import json
import pathlib
import re
import subprocess
import sys
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
from collections import Counter, defaultdict

ROOT = pathlib.Path(__file__).resolve().parents[2]
TIMEOUT = 60
MAX_PATHS = 12  # differing key paths kept per route in the report

# Routes whose answers cannot be equal in this setup, each with its reason. They are not replayed; the report lists them.
NOT_COMPARED = {
    "/admin/access-log": "each side records its own requests, and the replay itself adds rows",
    "/admin/feedback": "PHP 1.8.0 fails with a fatal error: feedback_admin.php calls api_log_admin_action without loading lib/audit.php",
    "/admin/whatsapp/reminders": "the notifier is not reachable in this setup: both answer 502, and PHP adds curl's error text",
    "/admin/whatsapp/runs": "the notifier is not reachable in this setup: both answer 502, and PHP adds curl's error text",
    "/admin/whatsapp/runs/{run_id}": "the notifier is not reachable in this setup: both answer 502, and PHP adds curl's error text",
    "/app-version": "each side reads its own release catalog file, not the database",
    "/claims/{code}": "needs a live claim code; the copy holds none",
    "/join/{code}": "the code is a signed link made by the API, not a row of the copy",
    "/me/children/link/{code}": "needs a live link code of the calling member",
    "/me/guides/{slug}": "the slugs are fixed names in code, not rows of the copy",
    "/release-notes": "each side reads its own release catalog file, not the database",
}
# Routes whose answer to a real query cannot be equal in this setup: only their answers without a query are compared.
NOT_COMPARED_QUERY = {
    "/admin/access-log/download": "each side records its own requests, and the replay itself adds rows",
    "/search": "PHP's search engine is not part of this setup: PHP answers every kind as unavailable",
}
# Files whose rows PHP sorts by a key that leaves ties, with no second key (the lists of TIES, as files): their rows are
# compared in any order and without the serial number, which follows the order. The order itself is compared on the screen's
# route, where the tie rule knows the key.
FILE_ANY_ORDER = {
    "/admin/donors/download": "the name, as /admin/donors",
    "/reports/conduction/download": "gender, level and class number, as /reports/conduction",
    "/reports/conduction/download-all": "gender, level and class number, as /reports/conduction",
    "/reports/tsr/download": "the percent or the last day held, as /reports/tsr",
    "/reports/registrations/download": "the day of registration, as /reports/registrations",
    "/reports/registrations/allocated/download": "PHP's ORDER BY MAX(created_at) DESC alone",
    "/reports/students/download": "the score, the name and the token: a member in two classes with one score ties",
    "/reports/quran-leaderboard/download": "the rank, as /reports/quran-leaderboard",
}
SERIAL_COLUMN = "Sr. No."
# Columns of a file, and key paths of a JSON answer, whose trailing spaces the data load removed on purpose
# (tools/data-load/sql/70-assessment.sql: MariaDB joins the MCQ codes ignoring them, PostgreSQL does not): compared without them.
TRIMMED_COLUMNS = {"/reports/mcq-adherence/download-all": {"MCQ Code"}, "/classes/{class_id}/mcq/standard": {"$.topics[].subjects[].quizzes[].code"}}
# Files with a pair of columns per topic, where two topics that differ only by a trailing space are one group to MariaDB and
# PHP shows whichever spelling the database read first: PHP's own file changes between two identical requests (seen 5 Dec
# 2026: 35 and 37 columns). Such columns are added together before the files are compared.
MERGED_TOPIC_COLUMNS = {"/reports/mcq-summary/download-all"}
# Query parameters: the values tried for one parameter, or for a group that belongs together. A value of the wrong form for a
# route (a month where it wants a day) is refused by both sides, which is compared too.
QUERY_POOLS = {
    ("from", "to"): [("09-2026", "11-2026"), ("2026-09-01", "2026-11-30"), ("01-2025", "03-2025"), ("2025-01-01", "2025-03-31")],
    ("year", "week"): [("2026", "45"), ("2025", "10")],
    ("page", "pageSize"): [("2", "5")],
    ("start_date", "end_date"): [("2026-09-01", "2026-11-30")],
    ("gender",): [("1",), ("2",)],
    ("level",): [("SALMAN",), ("MK",)],
    ("months",): [("3",), ("12",)],
    ("minimum",): [("5",)],
    ("format",): [("xlsx",), ("pdf",)],
    ("date",): [("2026-11-15",), ("2026-12-01",)],
    ("limit",): [("5",)],
}
# Query parameters whose value is a row of the copy (one value each, kept in memory).
QUERY_SQL = {
    "q": "select lower(left(name, 3)) from users where token > 0 and char_length(name) >= 3 order by md5(concat(id, 'read-parity')) limit 1",
    "classId": "select id from classes where status = 'A' order by md5(concat(id, 'read-parity')) limit 1",
    "class": "select code from classes where status = 'A' order by md5(concat(id, 'read-parity')) limit 1",
    "classIds": "select group_concat(id) from (select id from classes where status = 'A' order by md5(concat(id, 'read-parity')) limit 2) x",
    "topic": "select topic from spot_quizzes where topic is not null and topic <> '' order by md5(concat(id, 'read-parity')) limit 1",
    "token": "select token from users where token > 0 order by md5(concat(id, 'read-parity')) limit 1",
}
# POST routes that only read (the rest of the catalog's POST routes write, and are not replayed on real data). Their bodies
# take fixed place values, and class values that are rows of the copy (one each, kept in memory).
POST_SQL = {
    "level": "select id from class_levels order by md5(concat(id, 'read-parity')) limit 1",
    "city": "select city from classes where status = 'A' and city is not null and city <> '' order by md5(concat(id, 'read-parity')) limit 1",
    "country": "select country from classes where status = 'A' and country is not null and country <> '' order by md5(concat(id, 'read-parity')) limit 1",
    "tag": "select t.name from tags t join class_tags ct on ct.tag_id = t.id where t.deleted_at is null and ct.deleted_at is null order by md5(concat(t.id, 'read-parity')) limit 1",
}


def post_bodies(data: dict[str, str]) -> dict[str, list]:
    """The bodies sent to each POST route that only reads: real lookups, ones that find nothing, and ones both sides refuse."""
    level = int(data["level"]) if data.get("level", "").isdigit() else 0
    by_level = {"field": "level", "value": level}
    return {
        "/geo/cities": [
            {"country": "IN", "query": "mum"}, {"country": "in", "query": "Del"}, {"country": "PK", "query": "kar"}, {"country": "US", "query": "new y"},
            {"country": "GB", "query": "lon"}, {"country": "IN", "query": "zzzz"}, {"country": "IN", "query": "a"}, {"country": "IN", "query": "%"},
            {"country": "XX", "query": "mum"}, {"country": "IN", "query": ""}, {"country": "IN"}, {"query": "mum"}, {}, [],
        ],
        "/geo/postal": [
            {"country": "IN", "code": "400001"}, {"country": "in", "code": "110001"}, {"country": "US", "code": "10001"}, {"country": "GB", "code": "SW1A"},
            {"country": "PK", "code": "74000"}, {"country": "IN", "code": "000000"}, {"country": "IN", "code": " 400001 "}, {"country": "XX", "code": "1"},
            {"country": "IN", "code": ""}, {"country": "IN"}, {"code": "400001"}, {}, [],
        ],
        "/admin/class-access/preview": [
            {"gender": 1, "conditions": [by_level]}, {"gender": 2, "conditions": [by_level]}, {"conditions": [by_level]},
            {"gender": 1, "conditions": [{"field": "city", "value": data.get("city", "")}]},
            {"gender": 2, "conditions": [{"field": "country", "value": data.get("country", "")}]},
            {"gender": 1, "conditions": [{"field": "tag", "value": data.get("tag", "")}]},
            {"gender": 1, "conditions": [by_level, {"field": "country", "value": data.get("country", "")}]},
            {"gender": 1, "conditions": [{"field": "level", "value": 999999}]}, {"gender": 1, "conditions": [{**by_level, "negate": True}]},
            {"gender": 3, "conditions": [by_level]}, {"gender": 1, "conditions": [{"field": "city", "value": "no such city"}]},
            {"gender": 1, "conditions": []}, {"gender": 1}, {}, [],
        ],
    }


# Keys that hold the time of the answer, and the hash of the permission list (it follows the list, which is compared itself).
IGNORED_KEYS = {"issued_at", "revision"}
# Values only this API has, by the owner's decision: left out of a list before it is compared.
NEW_ONLY_VALUES = {"search-report:read:all"}


# Where the values of a path parameter come from: one query on the copy per parameter, or per pair that must belong together.
# Each gives up to :n rows in a fixed pseudo-random order. The values stay in memory; the report names the route template only.
_PICK = "order by md5(concat({key}, 'read-parity')) limit :n"
PARAM_SQL = {
    ("class_id",): "select id from classes " + _PICK.format(key="id"),
    ("class_id", "session_id"): "select class_id, id from class_sessions where deleted_at is null " + _PICK.format(key="id"),
    ("child_token", "class_id"): "select g.child_token, cs.class_id from user_guardians g join class_students cs on cs.token_no = g.child_token " + _PICK.format(key="cs.id"),
    ("child_token", "parent_token"): "select child_token, parent_token from user_guardians " + _PICK.format(key="id"),
    ("child_token",): "select child_token from user_guardians " + _PICK.format(key="id"),
    ("token", "member_token"): "select a.token, b.token from (select token, row_number() over (order by md5(concat(id, 'a'))) n from users where token > 0) a "
                               "join (select token, row_number() over (order by md5(concat(id, 'b'))) n from users where token > 0) b on a.n = b.n where a.n <= :n",
    ("token",): "select token from users where token > 0 " + _PICK.format(key="id"),
    ("quiz_id",): "select id from spot_quizzes " + _PICK.format(key="id"),
    ("level_id",): "select id from class_levels order by id limit :n",
    ("permission",): "select name from permissions " + _PICK.format(key="name"),
    ("registration_id",): "select id from class_registrations " + _PICK.format(key="id"),
    ("run_id",): "select id from notifier_runs " + _PICK.format(key="id"),
}
# Routes whose values are not rows of the copy. /teachers/{token} takes its tokens from the teachers table.
PARAM_SQL_FOR = {
    "/teachers/{token}": "select token from teachers " + _PICK.format(key="token"),
    "/mcq/by-code/{code}": "select code from spot_quizzes where code is not null " + _PICK.format(key="id"),
    # An extra student, nearly as PHP's isExtraStudent: no email of their own.
    "/admin/extra-students/{token}/claim-link": "select token from users where token > 0 and (email is null or email = '') " + _PICK.format(key="id"),
    # One registration of each status, so that not every answer is the refusal of a registration already settled.
    "/registrations/{registration_id}/classes": "select min(id) from class_registrations group by status order by status limit :n",
}
# Rows related to the caller (:token is the caller's token): a route whose every parameter group has a source here is also
# asked with such paths, so that a member who is not an administrator gets answers that are not refusals.
_OWN_CLASSES = "(select class_id from class_students where token_no = :token union select id from classes where teacher = :token)"
CALLER_SQL = {
    ("class_id",): f"select id from classes where id in {_OWN_CLASSES} " + _PICK.format(key="id"),
    ("class_id", "session_id"): f"select class_id, id from class_sessions where deleted_at is null and class_id in {_OWN_CLASSES} " + _PICK.format(key="id"),
    ("child_token", "class_id"): "select g.child_token, cs.class_id from user_guardians g join class_students cs on cs.token_no = g.child_token "
                                 "where g.parent_token = :token " + _PICK.format(key="cs.id"),
    ("child_token", "parent_token"): "select child_token, parent_token from user_guardians where parent_token = :token or child_token = :token " + _PICK.format(key="id"),
    ("child_token",): "select t from (select child_token t from user_guardians where parent_token = :token union select :token) x " + _PICK.format(key="t"),
    ("token",): "select t from (select :token t union select child_token from user_guardians where parent_token = :token) x " + _PICK.format(key="t"),
    ("quiz_id",): f"select id from spot_quizzes where class_id in {_OWN_CLASSES} " + _PICK.format(key="id"),
    ("registration_id",): "select id from class_registrations where token = :token " + _PICK.format(key="id"),
}


def _class_number(row: dict) -> tuple:
    """PHP's key: gender, level, cast(substr(class, 3) as unsigned), which reads the leading digits only."""
    match = re.match(r"\s*(\d+)", str(row.get("class", ""))[2:])
    return (row.get("gender"), row.get("level"), int(match.group(1)) if match else 0)


def _name_key(row: dict) -> str:
    """A name as MariaDB's collation compares it, nearly: without case, accents or trailing spaces, a no-break space as a space
    (utf8mb4_unicode_520_ci and this side's "geo_ci_ai" both hold the two equal)."""
    name = unicodedata.normalize("NFKD", str(row.get("name") or ""))
    return "".join(ch for ch in name if not unicodedata.combining(ch)).casefold().rstrip()


def _by(*fields: str):
    return lambda row: tuple(row.get(f) for f in fields)


# Lists PHP sorts by a key that leaves ties, with no second key: MariaDB returns tied rows in no defined order, so rows that tie
# may come in any order on either side. route -> list path -> (the sort key, whether a row limit cuts the last tied run).
TIES = {
    "/reports/conduction": {"$.classes": (_class_number, False), "$.lastWeek": (_class_number, False)},
    "/reports/students": {"$.students": (_by("tsrScore"), False)},
    "/reports/tsr": {"$.attendance.classes": (_by("percent"), False), "$.conduction.classes": (_by("lastConducted"), False),
                     "$.mcq.classes": (_by("lastConducted"), False)},
    "/reports/registrations": {"$.registrants": (_by("registeredOn"), False)},
    "/admin/donors": {"$.donors": (_name_key, False)},
    # PHP fills a question's missing option order with shuffle() when the sheet or the offline form is first read, so each side
    # stored its own random order for the questions that had none.
    "/mcq/manage/{quiz_id}/offline": {"$.questions[].options": (lambda row: 0, False)},
    "/reports/quran-leaderboard": {"$.students": (_by("rank"), True)},
    # PHP's ORDER BY u.name alone (getStudentsFromMCQs, getStudents): two members of one name tie.
    "/classes/{class_id}/manage": {"$.mcqStudents": (_name_key, False)},
    "/admin/transfers/classes/{class_id}/students": {"$.students": (_name_key, False)},
    # PHP's ORDER BY submitted DESC alone (getAllScores): two members who answered in the same second tie.
    "/mcq/manage/{quiz_id}/scores": {"$.items": (_by("submitted"), False)},
    # Both sides shuffle a question's options on every request (PHP: shuffle($options) in routes/mcq.php).
    "/mcq/quizzes/{quiz_id}/questions": {"$.items[].options": (lambda row: 0, False)},
}


class Side:
    def __init__(self, name: str, base: str, emulator_port: int, project: str):
        self.name, self.base, self.project = name, base, project
        self.idp = f"http://127.0.0.1:{emulator_port}/identitytoolkit.googleapis.com/v1"

    def _post(self, url: str, body: dict, headers: dict) -> dict:
        req = urllib.request.Request(url, json.dumps(body).encode(), {"Content-Type": "application/json", **headers})
        try:
            with urllib.request.urlopen(req, timeout=20) as r:
                return json.load(r)
        except urllib.error.HTTPError as e:
            return json.load(e)

    def token(self, email: str) -> str:
        """Signs the member in at this side's local Auth emulator (the account is made on first use, verified)."""
        body = {"email": email, "password": "read-parity-local-only", "emailVerified": True, "returnSecureToken": True}
        self._post(f"{self.idp}/projects/{self.project}/accounts", body, {"Authorization": "Bearer owner"})
        answer = self._post(f"{self.idp}/accounts:signInWithPassword?key=local", body, {})
        if "idToken" not in answer:
            raise SystemExit(f"read-parity: sign-in failed at the {self.name} emulator (is it up?)")
        return answer["idToken"]

    def get(self, path: str, token: str, body=None) -> tuple[int, bytes, str]:
        """The answer to a GET, or to a POST of the body as JSON when one is given."""
        headers = {"Authorization": f"Bearer {token}", "Accept": "application/json"}
        data = None
        if body is not None:
            data, headers["Content-Type"] = json.dumps(body).encode(), "application/json"
        req = urllib.request.Request(self.base + path, data, headers)
        try:
            with urllib.request.urlopen(req, timeout=TIMEOUT) as r:
                return r.status, r.read(), r.headers.get("Content-Type", "")
        except urllib.error.HTTPError as e:
            return e.code, e.read(), e.headers.get("Content-Type", "")
        except (urllib.error.URLError, TimeoutError):
            return 0, b"", ""


def _copy_rows(sql: str) -> list[list[str]]:
    """The rows of a query on the copy, as text. Kept in memory only."""
    out = subprocess.run(
        ["docker", "exec", "tsr_mysql", "sh", "-c", 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mariadb -uroot -N --batch tsr_readparity -e "$1"', "sh", sql],
        capture_output=True, text=True, timeout=120, check=True,
    ).stdout
    return [line.split("\t") for line in out.splitlines() if line]


# Members chosen for irregular data, beside the sample by role: the name of the group and the condition on users u that picks
# its members. The report names the group only.
IRREGULAR = {
    "a teacher": "exists (select 1 from teachers t where t.token = u.token and t.status = 'A')",
    "in 3 or more classes": "(select count(*) from class_students cs where cs.token_no = u.token and cs.status = 'A') >= 3",
    "in no class": "u.roleid = 0 and not exists (select 1 from class_students cs where cs.token_no = u.token)",
    "removed from every class": "exists (select 1 from class_students cs where cs.token_no = u.token) "
                                "and not exists (select 1 from class_students cs where cs.token_no = u.token and cs.status = 'A')",
    "a class helper": "exists (select 1 from class_students cs where cs.token_no = u.token and cs.status = 'A' and (cs.data_admin = 1 or cs.mcq_admin = 1 or cs.assignment_admin = 1))",
    "a parent": "exists (select 1 from user_guardians g where g.parent_token = u.token)",
    "a child": "exists (select 1 from user_guardians g where g.child_token = u.token)",
    "with a permission grant": "exists (select 1 from user_permissions p where p.user_id = u.id and p.revoked_at is null)",
    "with a class access rule": "exists (select 1 from class_access_rules r where r.token = u.token and r.revoked_at is null)",
    "asked for deletion": "exists (select 1 from account_deletion_requests d where d.token = u.token)",
}
_ONE_ACCOUNT = "u.email is not null and u.email <> '' and u.token > 0 and (select count(*) from users d where d.email = u.email) = 1"


def sample_members(per_role: int, per_group: int = 0, rows=None) -> list[tuple[str, str]]:
    """(group, email) for up to per_role members of each role and per_group of each irregular group, each member once. In memory only."""
    rows = rows or _copy_rows
    sql = (
        "select roleid, email from (select roleid, email, row_number() over (partition by roleid order by md5(concat(id, 'read-parity'))) rn "
        f"from users u where {_ONE_ACCOUNT}) s where rn <= {int(per_role)} order by roleid, rn"
    )
    members = [(f"role {row[0]}", row[1]) for row in rows(sql) if len(row) == 2]
    seen = {email for _, email in members}
    for group, condition in IRREGULAR.items() if per_group > 0 else ():
        # More rows than asked, so that a member already in the sample does not leave the group short.
        found = rows(f"select u.email from users u where {_ONE_ACCOUNT} and {condition} order by md5(concat(u.id, 'read-parity')) limit {int(per_group) + len(seen)}")
        new = [row[0] for row in found if row and row[0] not in seen][:per_group]
        seen.update(new)
        members += [(group, email) for email in new]
    return members


def routes(file: pathlib.Path, only: str | None) -> list[str]:
    """The GET route templates of the catalog that are compared."""
    with file.open() as f:
        paths = [r["path"] for r in csv.DictReader(f) if r["method"] == "GET"]
    return sorted(p for p in paths if p not in NOT_COMPARED and (not only or only in p))


def parameter_sets(template: str) -> list[tuple[str, ...]]:
    """The parameter names of a template, split into the groups PARAM_SQL can fill (a pair that belongs together first)."""
    names = re.findall(r"\{(\w+)\}", template)
    groups: list[tuple[str, ...]] = []
    for group in sorted(PARAM_SQL, key=len, reverse=True):
        if all(n in names for n in group):
            groups.append(group)
            names = [n for n in names if n not in group]
    if names:
        raise SystemExit(f"read-parity: no source for the parameter(s) {names} of {template}; add it to PARAM_SQL or to NOT_COMPARED")
    return groups


def concrete_paths(template: str, per_route: int, rows=_copy_rows, caller: int | None = None) -> list[str]:
    """Up to per_route real paths of a template: the i-th path takes the i-th value of each parameter group.
    With a caller's token: the paths made from rows related to that caller (CALLER_SQL), none when a group has no such source."""
    if "{" not in template:
        return [template] if caller is None else []
    if caller is not None:
        names = set(re.findall(r"\{(\w+)\}", template))
        if not names <= {n for group in PARAM_SQL for n in group}:  # a route filled by PARAM_SQL_FOR alone
            return []
        groups = parameter_sets(template)
        if not all(group in CALLER_SQL for group in groups):
            return []
        filled = {group: rows(CALLER_SQL[group].replace(":n", str(int(per_route))).replace(":token", str(int(caller)))) for group in groups}
    elif template in PARAM_SQL_FOR:
        name = re.findall(r"\{(\w+)\}", template)[0]
        filled = {(name,): rows(PARAM_SQL_FOR[template].replace(":n", str(int(per_route))))}
    else:
        filled = {group: rows(PARAM_SQL[group].replace(":n", str(int(per_route)))) for group in parameter_sets(template)}
    paths = []
    for i in range(min((len(v) for v in filled.values()), default=0)):
        path = template
        for group, values in filled.items():
            for name, value in zip(group, values[i]):
                path = path.replace("{" + name + "}", urllib.parse.quote(value, safe=""))
        paths.append(path)
    return paths


def own_paths(template: str, caller: int, per_route: int, permissions, rows=_copy_rows) -> list[str]:
    """The paths of a template made from rows related to the caller. A permission is an action the caller holds (resource:action,
    without the scope, which is what the route takes): the first of the answer to GET /me/permissions (permissions() fetches it)."""
    if template == "/me/permissions/{permission}":
        status, body, _ = permissions()
        held = json.loads(body).get("permissions", []) if status == 200 else []
        actions = list(dict.fromkeys(str(name).rsplit(":", 1)[0] for name in held))
        return ["/me/permissions/" + urllib.parse.quote(action, safe="") for action in actions[:per_route]]
    return concrete_paths(template, per_route, rows, caller)


def _new_only(x) -> bool:
    """A list item that names a value only this API has: the value itself, or a row whose name or permission it is."""
    if isinstance(x, dict):
        return any(isinstance(x.get(k), str) and x[k] in NEW_ONLY_VALUES for k in ("name", "permission"))
    return isinstance(x, str) and x in NEW_ONLY_VALUES


def _canon(x) -> str:
    return json.dumps(x, sort_keys=True)


def _ties_aligned(a: list, b: list, key, cut: bool) -> tuple[list, list]:
    """Both lists with each run of rows that tie on PHP's sort key put in one order. A last run cut by a row limit is left out."""
    if not (all(isinstance(x, dict) for x in a + b) or all(isinstance(x, str) for x in a + b)):
        return a, b
    a2, b2, start = [], [], 0
    while start < len(a):
        end = start + 1
        while end < len(a) and key(a[end]) == key(a[start]):
            end += 1
        run_a, run_b = a[start:end], b[start:end]
        if cut and end == len(a) and all(key(x) == key(a[start]) for x in run_b):
            break
        if sorted(map(_canon, run_a)) == sorted(map(_canon, run_b)):
            run_a, run_b = sorted(run_a, key=_canon), sorted(run_b, key=_canon)
        a2 += run_a
        b2 += run_b
        start = end
    return a2, b2


def diff_paths(a, b, at: str = "$", ties: dict | None = None, trimmed: set[str] | None = None) -> list[str]:
    """The JSON key paths where two documents differ. Array indexes are written [] and values are never included.
    A text at a key path in trimmed is compared without its trailing spaces."""
    if type(a) is not type(b):
        return [f"{at} (type)"]
    if isinstance(a, dict):
        found = [f"{at}.{k} (only {'PHP' if k in a else 'new'})" for k in sorted(a.keys() ^ b.keys())]
        for k in sorted((a.keys() & b.keys()) - IGNORED_KEYS):
            found += diff_paths(a[k], b[k], f"{at}.{k}", ties, trimmed)
        return found
    if isinstance(a, list):
        b = [x for x in b if not _new_only(x)]
        if len(a) != len(b):
            return [f"{at}[] (length)"]
        if ties and at in ties:
            a, b = _ties_aligned(a, b, *ties[at])
        if a == b:
            return []
        found = []
        a2, b2 = _aligned(a, b)
        if a2 is not a:
            found.append(f"{at}[] (order)")
        for x, y in zip(a2, b2):
            found += diff_paths(x, y, f"{at}[]", ties, trimmed)
        return found
    if trimmed and at in trimmed and isinstance(a, str):
        a, b = a.rstrip(), b.rstrip()
    return [] if a == b else [at]


def _aligned(a: list, b: list) -> tuple[list, list]:
    """The two lists in one order, when they hold the same items in another order, or rows with the same unique id or token."""
    canon = _canon
    if sorted(map(canon, a)) == sorted(map(canon, b)):
        return sorted(a, key=canon), sorted(b, key=canon)
    for key in ("id", "token", "classId", "code"):
        if all(isinstance(x, dict) and key in x for x in a + b):
            ka, kb = [canon(x[key]) for x in a], [canon(x[key]) for x in b]
            if len(set(ka)) == len(ka) and sorted(ka) == sorted(kb) and ka != kb:
                return sorted(a, key=lambda x: canon(x[key])), sorted(b, key=lambda x: canon(x[key]))
            break
    return a, b


def query_parameters(spec_files=None) -> dict[str, list[tuple[str, bool]]]:
    """GET route template -> its query parameters (name, required), read from the domains' api.yaml files."""
    found: dict[str, list[tuple[str, bool]]] = {}
    for file in spec_files if spec_files is not None else sorted(ROOT.glob("domains/*/spec/api.yaml")):
        path = method = name = None
        for line in pathlib.Path(file).read_text().splitlines():
            if m := re.match(r"^  (/[^:]*):\s*$", line):
                path, method = m.group(1), None
            elif m := re.match(r"^    (get|post|put|delete|patch):", line):
                method = m.group(1)
            elif path and method in ("get", None):
                if m := re.search(r"name:\s*([\w\[\]-]+)", line):
                    name = m.group(1)
                if "in: query" in line and name:
                    required = "required: true" in line
                    if (name, required) not in found.setdefault(path, []):
                        found[path].append((name, required))
    return found


def query_variants(parameters: list[tuple[str, bool]], data: dict[str, str]) -> tuple[list[str], list[str]]:
    """The query strings tried for a route, and the parameter names nothing is known for.

    Every required parameter is always sent (each of its values in turn). Then: nothing more, each optional parameter alone
    with each of its values, and all optional parameters together.
    """
    names = [n for n, _ in parameters]
    required = {n for n, r in parameters if r}
    groups: list[tuple[tuple[str, ...], list[tuple[str, ...]]]] = []
    for group, values in QUERY_POOLS.items():
        if all(n in names for n in group):
            groups.append((group, values))
    for name in names:
        if name in data and data[name]:
            groups.append(((name,), [(data[name],)]))
    known = {n for group, _ in groups for n in group}
    bases: list[dict[str, str]] = [{}]
    for group, values in groups:
        if required & set(group):
            bases = [{**base, **dict(zip(group, v))} for base in bases for v in values]
    optional = [(g, v) for g, v in groups if not required & set(g)]
    variants: list[dict[str, str]] = []
    for base in bases:
        variants.append(base)
        variants += [{**base, **dict(zip(g, v))} for g, values in optional for v in values]
        if len(optional) > 1:
            everything = dict(base)
            for g, values in optional:
                everything.update(zip(g, values[0]))
            variants.append(everything)
    strings = [urllib.parse.urlencode(v) for v in variants if v]
    return list(dict.fromkeys(strings)), sorted(set(names) - known)


def _number(cell):
    """A whole number is one value however the file wrote it (2 or 2.0); a number kept as text stays text."""
    return int(cell) if isinstance(cell, float) and cell.is_integer() else cell


def _trimmed_rows(sheet) -> list[tuple]:
    rows = []
    for row in sheet.iter_rows(values_only=True):
        cells = [_number(c) for c in row]
        while cells and cells[-1] in (None, ""):
            cells.pop()
        rows.append(tuple(cells))
    while rows and not rows[-1]:
        rows.pop()
    return rows


def _without_serial(rows: list[tuple]) -> list[tuple]:
    """The rows without the serial-number column, from the header row that names it."""
    for n, row in enumerate(rows):
        if SERIAL_COLUMN in row:
            i = row.index(SERIAL_COLUMN)
            return rows[:n] + [r[:i] + r[i + 1:] for r in rows[n:]]
    return rows


def rows_diff(rows_a: list[tuple], rows_b: list[tuple], what: str, any_order: bool = False) -> list[str]:
    """How two tables differ: the number of rows, the cells, or only the order of the rows. With any_order the order is not compared."""
    if any_order:
        rows_a, rows_b = _without_serial(rows_a), _without_serial(rows_b)
    if rows_a == rows_b:
        return []
    if len(rows_a) != len(rows_b):
        return [f"{what} (number of rows)"]
    if sorted(map(repr, rows_a)) == sorted(map(repr, rows_b)):
        return [] if any_order else [f"{what} (order of rows)"]
    return [f"{what} (cells)"]


def _trimmed_columns(rows: list[tuple], names: set[str]) -> list[tuple]:
    """The rows with the named columns of the first row (the header) stripped of trailing spaces."""
    at = {i for i, name in enumerate(rows[0]) if name in names} if rows else set()
    return [tuple(c.rstrip(" ") if i in at and isinstance(c, str) else c for i, c in enumerate(r)) for r in rows]


def _merged_topic_columns(rows: list[tuple]) -> list[tuple]:
    """The rows with the columns whose titles differ only by spaces before " Score" or " Max" added into one column."""
    if not rows:
        return rows
    titles = [re.sub(r"\s+(Score|Max)$", r" \1", h) for h in rows[0]]
    first = {t: titles.index(t) for t in titles}
    merged = [tuple(dict.fromkeys(titles))]
    for row in rows[1:]:
        cells: dict[int, str] = {}
        for i, cell in enumerate(row):
            at = first[titles[i]] if i < len(titles) else i
            cells[at] = str(int(cells[at]) + int(cell)) if at in cells and cells[at].isdigit() and cell.isdigit() else cells.get(at, cell)
        merged.append(tuple(cells.values()))
    return merged


def csv_diff(a: bytes, b: bytes, any_order: bool = False, trimmed: set[str] | None = None, merged: bool = False) -> list[str]:
    import csv
    import io
    tables = [[tuple(r) for r in csv.reader(io.StringIO(x.decode("utf-8-sig", "replace")))] for x in (a, b)]
    if trimmed:
        tables = [_trimmed_columns(t, trimmed) for t in tables]
    if merged:
        tables = [_merged_topic_columns(t) for t in tables]
    return rows_diff(tables[0], tables[1], "csv", any_order)


def workbook_diff(a: bytes, b: bytes, any_order: bool = False) -> list[str]:
    """Where two workbooks differ: the sheet names, a sheet's number of rows, its cells, or only the order of its rows. No cell value."""
    import io

    import openpyxl
    books = [openpyxl.load_workbook(io.BytesIO(x), read_only=True, data_only=True) for x in (a, b)]
    if books[0].sheetnames != books[1].sheetnames:
        return ["workbook (sheet names)"]
    found = []
    for i, name in enumerate(books[0].sheetnames, 1):
        found += rows_diff(_trimmed_rows(books[0][name]), _trimmed_rows(books[1][name]), f"sheet {i}", any_order)
    return found


def _kind(content_type: str) -> str:
    return content_type.split(";")[0].strip().lower()


PHP_FAILS = "PHP fails (fatal error)"


def compare(php: tuple[int, bytes, str], new: tuple[int, bytes, str], ties: dict | None = None, any_order: bool = False,
            trimmed: set[str] | None = None, merged: bool = False) -> tuple[str, list[str]]:
    """Status first. Then JSON by key path, a workbook or a CSV file cell by cell, and any other file (a PDF) by its kind of content only."""
    if b"<b>Fatal error</b>" in php[1][:300]:
        return PHP_FAILS, []
    if php[0] != new[0]:
        return f"status {php[0]} / {new[0]}", []
    if php[1] == new[1]:
        return f"equal {php[0]}", []
    kinds = _kind(php[2]), _kind(new[2])
    if php[0] == 200 and "json" not in kinds[0] and "json" not in kinds[1]:
        if kinds[0] != kinds[1]:
            return "content type", []
        if "spreadsheet" in kinds[0]:
            try:
                sheets = workbook_diff(php[1], new[1], any_order)
            except ImportError:
                return f"equal {php[0]}", ["(workbooks not compared: run with --with openpyxl)"]
            except Exception:  # a file openpyxl cannot read is itself a finding
                return "workbook unreadable", []
            return (f"equal {php[0]}" if not sheets else "workbook"), sheets
        if "pdf" in kinds[0]:
            return f"equal {php[0]}", []
        if "csv" in kinds[0]:
            lines = csv_diff(php[1], new[1], any_order, trimmed, merged)
            return (f"equal {php[0]}" if not lines else "csv"), lines
    try:
        a, b = json.loads(php[1]), json.loads(new[1])
    except ValueError:
        same = hashlib.sha256(php[1]).digest() == hashlib.sha256(new[1]).digest()
        return (f"equal {php[0]}" if same else "body (not JSON)"), []
    paths = sorted(set(diff_paths(a, b, ties=ties, trimmed=trimmed)))
    return (f"equal {php[0]}" if not paths else "body"), paths


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--per-role", type=int, default=3)
    ap.add_argument("--per-group", type=int, default=0, help="members of each irregular group (IRREGULAR), beside the sample by role")
    ap.add_argument("--routes", type=pathlib.Path, default=ROOT / "docs/specs/initial-build/operations.csv")
    ap.add_argument("--only", help="only routes whose path holds this text")
    ap.add_argument("--per-route", type=int, default=3, help="real paths tried for each route that has a path parameter")
    ap.add_argument("--no-query", action="store_true", help="do not try query parameters")
    ap.add_argument("--no-post", action="store_true", help="do not replay the POST routes that only read")
    ap.add_argument("--own-paths", action="store_true", help="also ask each route with paths made from rows related to the caller (CALLER_SQL)")
    ap.add_argument("--out", type=pathlib.Path, default=ROOT / "build/read-parity")
    ap.add_argument("--php", default="http://127.0.0.1:18092")
    ap.add_argument("--new", default="http://127.0.0.1:8088")
    args = ap.parse_args()

    php = Side("PHP", args.php, 19198, "demo-readparity")
    new = Side("new API", args.new, 19099, "demo-tsr-app")
    members = sample_members(args.per_role, args.per_group)
    paths = routes(args.routes, args.only)
    posts = {}
    if not args.no_post:
        values = {name: (rows[0][0] if (rows := _copy_rows(sql)) and rows[0] else "") for name, sql in POST_SQL.items()}
        posts = {p: bodies for p, bodies in post_bodies(values).items() if not args.only or args.only in p}
    if not members or not (paths or posts):
        raise SystemExit("read-parity: no members or no routes to replay")

    asked = query_parameters()
    data = {name: (rows[0][0] if (rows := _copy_rows(sql)) and rows[0] else "") for name, sql in QUERY_SQL.items()}
    real_paths, untried = {}, {}
    for path in paths:
        plain = concrete_paths(path, args.per_route)
        skip_query = args.no_query or path in NOT_COMPARED_QUERY
        strings, unknown = query_variants(asked.get(path, []), data) if not skip_query else ([], [])
        if unknown:
            untried[path] = unknown
        real_paths[path] = [(p, None) for p in plain] + [(f"{p}?{q}", None) for p in plain[:2] for q in strings]
    gets = len(paths)
    for path, bodies in posts.items():
        real_paths[f"POST {path}"] = [(path, body) for body in bodies]
    paths = paths + [f"POST {p}" for p in posts]
    outcome: dict[str, Counter] = defaultdict(Counter)
    where: dict[str, Counter] = defaultdict(Counter)
    by_role: dict[str, Counter] = defaultdict(Counter)
    caller_tokens = {row[0]: int(row[1]) for row in _copy_rows("select email, token from users where token > 0") if len(row) == 2} if args.own_paths else {}
    own_requests = 0
    for n, (role, email) in enumerate(members, 1):
        tokens = php.token(email), new.token(email)
        for path in paths:
            own = []
            if args.own_paths and "{" in path and not path.startswith("POST "):
                own = [(p, None) for p in own_paths(path, caller_tokens[email], args.per_route, lambda: php.get("/me/permissions", tokens[0])) if (p, None) not in real_paths[path]]
                own_requests += len(own)
            for real, body in real_paths[path] + own:
                kind, differing = compare(php.get(real, tokens[0], body), new.get(real, tokens[1], body), TIES.get(path), path in FILE_ANY_ORDER, TRIMMED_COLUMNS.get(path),
                                         path in MERGED_TOPIC_COLUMNS)
                outcome[path][kind] += 1
                by_role[role]["equal" if kind.startswith("equal") else "PHP fails" if kind == PHP_FAILS else "different"] += 1
                for d in differing:
                    where[path][d] += 1
        print(f"member {n} of {len(members)} done", file=sys.stderr)

    requests = sum(len(v) for v in real_paths.values())
    lines = [f"== Read parity: {gets} GET routes and {len(posts)} POST routes that only read ({requests} requests) x {len(members)} members ({len(Counter(r for r, _ in members))} roles and groups). Counts and key paths only."]
    empty = [p for p in paths if not real_paths[p]]
    same = [p for p in paths if outcome[p] and all(k.startswith("equal") or k == PHP_FAILS for k in outcome[p])]
    lines.append(f"routes equal for every member: {len(same)} of {len(paths)}")
    if args.own_paths:
        lines.append(f"of the requests, made from rows related to the caller (their classes, sessions, quizzes, children, own token and permissions): {own_requests} in all")
    lines.append("")
    lines.append("== Routes with a difference (members per outcome; then the key paths that differ and for how many members)")
    for p in paths:
        if p in same or not outcome[p]:
            continue
        lines.append(f"{p}  " + ", ".join(f"{k}: {v}" for k, v in sorted(outcome[p].items())))
        for d, c in where[p].most_common(MAX_PATHS):
            lines.append(f"    {c:4d}  {d}")
        if len(where[p]) > MAX_PATHS:
            lines.append(f"          and {len(where[p]) - MAX_PATHS} more paths")
    lines.append("")
    lines.append("== Lists where rows that tie on PHP's sort key are compared in any order (PHP gives them no order)")
    lines += [f"{p}  " + ", ".join(sorted(TIES[p])) for p in sorted(TIES) if p in paths]
    lines.append("")
    lines.append("== Files: a workbook or a CSV file is compared cell by cell (2 and 2.0 are one number); a PDF by its status and kind of content only (each side draws its own)")
    lines.append("")
    lines.append("== Files whose rows are compared in any order, without the serial number (PHP's sort key leaves ties; the key)")
    lines += [f"{p}  {why}" for p, why in sorted(FILE_ANY_ORDER.items()) if p in paths]
    lines.append("")
    lines.append("== File columns and JSON keys compared without trailing spaces (the data load removes them on purpose)")
    lines += [f"{p}  " + ", ".join(sorted(names)) for p, names in sorted(TRIMMED_COLUMNS.items()) if p in paths]
    lines.append("")
    lines.append("== Files whose topic columns that differ only by a trailing space are added together (PHP's own file changes between requests)")
    lines += sorted(p for p in MERGED_TOPIC_COLUMNS if p in paths)
    lines.append("")
    lines.append("== Requests PHP itself fails with a fatal error, which this API answers (requests)")
    lines += [f"{p}  {outcome[p][PHP_FAILS]}" for p in paths if outcome[p][PHP_FAILS]]
    lines.append("")
    lines.append("== Routes compared without their query parameters only (the reason)")
    lines += [f"{p}  {why}" for p, why in sorted(NOT_COMPARED_QUERY.items()) if p in paths]
    lines.append("")
    lines.append("== Query parameters of the spec that were not tried (no value known)")
    lines += [f"{p}  " + ", ".join(names) for p, names in sorted(untried.items())]
    lines.append("")
    lines.append("== Routes with no row in the copy to make a path from")
    lines += empty
    lines.append("")
    lines.append("== Not compared (the reason)")
    lines += [f"{p}  {why}" for p, why in sorted(NOT_COMPARED.items())]
    lines.append("")
    lines.append("== By role id or irregular group: members; request pairs equal / different / failed by PHP")
    for role in by_role:
        lines.append(f"{role}: {sum(1 for r, _ in members if r == role)}; {by_role[role]['equal']} / {by_role[role]['different']} / {by_role[role]['PHP fails']}")
    lines.append("")
    lines.append("== Equal routes (members per status)")
    lines += [f"{p}  " + ", ".join(f"{k[6:]}: {v}" for k, v in sorted(outcome[p].items())) for p in same]
    args.out.mkdir(parents=True, exist_ok=True)
    report = args.out / f"report-{datetime.datetime.now(datetime.timezone.utc):%Y%m%dT%H%M%SZ}.txt"
    report.write_text("\n".join(lines) + "\n")
    print("\n".join(lines[:2]))
    print(f"report: {report.relative_to(ROOT)}")
    return 0 if len(same) + len(empty) == len(paths) else 1


if __name__ == "__main__":
    sys.exit(main())
