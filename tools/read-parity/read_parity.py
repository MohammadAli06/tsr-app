"""Check 3 of the cut-over: replay GET routes for a sample of members against PHP and against this API, compare the answers.

Both sides must hold the same data: PHP answers from a copy of the real database (tools/read-parity/compose.yml), this API from
the dev stack loaded from the same source. THE DATA IS REAL: this tool prints and writes counts, route paths and JSON key paths
only. No value, name, email or token is printed, logged or written to a file; emails and tokens live in memory for the run.

Usage: uv run python tools/read-parity/read_parity.py [--per-role N] [--routes FILE] [--only SUBSTRING] [--out DIR]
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
# Routes that answer with a file: the status and the kind of content are compared, the bytes are not.
FILES = {
    "/mcq/manage/{quiz_id}/sheet": "a PDF, drawn by another engine on each side",
    "/reports/conduction/download-all": "a workbook; the export parity tool compares these cell by cell on synthetic data",
    "/reports/mcq-adherence/download-all": "a workbook; the export parity tool compares these cell by cell on synthetic data",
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
}


def _class_number(row: dict) -> tuple:
    """PHP's key: gender, level, cast(substr(class, 3) as unsigned), which reads the leading digits only."""
    match = re.match(r"\s*(\d+)", str(row.get("class", ""))[2:])
    return (row.get("gender"), row.get("level"), int(match.group(1)) if match else 0)


def _name_key(row: dict) -> str:
    """A name as MariaDB's collation compares it, nearly: without case, accents or trailing spaces."""
    name = unicodedata.normalize("NFD", str(row.get("name") or ""))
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

    def get(self, path: str, token: str) -> tuple[int, bytes, str]:
        req = urllib.request.Request(self.base + path, headers={"Authorization": f"Bearer {token}", "Accept": "application/json"})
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


def sample_members(per_role: int) -> list[tuple[int, str]]:
    """(role id, email) for up to per_role members of each role, read from the copy. Kept in memory only."""
    sql = (
        "select roleid, email from (select roleid, email, row_number() over (partition by roleid order by md5(concat(id, 'read-parity'))) rn "
        "from users u where email is not null and email <> '' and token > 0 "
        "and (select count(*) from users d where d.email = u.email) = 1) s "
        f"where rn <= {int(per_role)} order by roleid, rn"
    )
    return [(int(row[0]), row[1]) for row in _copy_rows(sql) if len(row) == 2]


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


def concrete_paths(template: str, per_route: int, rows=_copy_rows) -> list[str]:
    """Up to per_route real paths of a template: the i-th path takes the i-th value of each parameter group."""
    if "{" not in template:
        return [template]
    if template in PARAM_SQL_FOR:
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


def _new_only(x) -> bool:
    """A list item that names a value only this API has: the value itself, or a row whose name or permission it is."""
    if isinstance(x, dict):
        return any(isinstance(x.get(k), str) and x[k] in NEW_ONLY_VALUES for k in ("name", "permission"))
    return isinstance(x, str) and x in NEW_ONLY_VALUES


def _canon(x) -> str:
    return json.dumps(x, sort_keys=True)


def _ties_aligned(a: list, b: list, key, cut: bool) -> tuple[list, list]:
    """Both lists with each run of rows that tie on PHP's sort key put in one order. A last run cut by a row limit is left out."""
    if not all(isinstance(x, dict) for x in a + b):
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


def diff_paths(a, b, at: str = "$", ties: dict | None = None) -> list[str]:
    """The JSON key paths where two documents differ. Array indexes are written [] and values are never included."""
    if type(a) is not type(b):
        return [f"{at} (type)"]
    if isinstance(a, dict):
        found = [f"{at}.{k} (only {'PHP' if k in a else 'new'})" for k in sorted(a.keys() ^ b.keys())]
        for k in sorted((a.keys() & b.keys()) - IGNORED_KEYS):
            found += diff_paths(a[k], b[k], f"{at}.{k}", ties)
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
            found += diff_paths(x, y, f"{at}[]", ties)
        return found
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


def compare(php: tuple[int, bytes, str], new: tuple[int, bytes, str], ties: dict | None = None, file: bool = False) -> tuple[str, list[str]]:
    if php[0] != new[0]:
        return f"status {php[0]} / {new[0]}", []
    if file and php[0] == 200:
        kinds = [side[2].split(";")[0].strip().lower() for side in (php, new)]
        return (f"equal {php[0]}" if kinds[0] == kinds[1] else "content type"), []
    if php[1] == new[1]:
        return f"equal {php[0]}", []
    try:
        a, b = json.loads(php[1]), json.loads(new[1])
    except ValueError:
        same = hashlib.sha256(php[1]).digest() == hashlib.sha256(new[1]).digest()
        return (f"equal {php[0]}" if same else "body (not JSON)"), []
    paths = sorted(set(diff_paths(a, b, ties=ties)))
    return (f"equal {php[0]}" if not paths else "body"), paths


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--per-role", type=int, default=3)
    ap.add_argument("--routes", type=pathlib.Path, default=ROOT / "docs/specs/initial-build/operations.csv")
    ap.add_argument("--only", help="only routes whose path holds this text")
    ap.add_argument("--per-route", type=int, default=3, help="real paths tried for each route that has a path parameter")
    ap.add_argument("--out", type=pathlib.Path, default=ROOT / "build/read-parity")
    ap.add_argument("--php", default="http://127.0.0.1:18092")
    ap.add_argument("--new", default="http://127.0.0.1:8088")
    args = ap.parse_args()

    php = Side("PHP", args.php, 19198, "demo-readparity")
    new = Side("new API", args.new, 19099, "demo-tsr-app")
    members = sample_members(args.per_role)
    paths = routes(args.routes, args.only)
    if not members or not paths:
        raise SystemExit("read-parity: no members or no routes to replay")

    real_paths = {path: concrete_paths(path, args.per_route) for path in paths}
    outcome: dict[str, Counter] = defaultdict(Counter)
    where: dict[str, Counter] = defaultdict(Counter)
    by_role: dict[int, Counter] = defaultdict(Counter)
    for n, (role, email) in enumerate(members, 1):
        tokens = php.token(email), new.token(email)
        for path in paths:
            for real in real_paths[path]:
                kind, differing = compare(php.get(real, tokens[0]), new.get(real, tokens[1]), TIES.get(path), path in FILES)
                outcome[path][kind] += 1
                by_role[role]["equal" if kind.startswith("equal") else "different"] += 1
                for d in differing:
                    where[path][d] += 1
        print(f"member {n} of {len(members)} done", file=sys.stderr)

    requests = sum(len(v) for v in real_paths.values())
    lines = [f"== Read parity: {len(paths)} GET routes ({requests} paths) x {len(members)} members ({len(Counter(r for r, _ in members))} roles). Counts and key paths only."]
    empty = [p for p in paths if not real_paths[p]]
    same = [p for p in paths if outcome[p] and all(k.startswith("equal") for k in outcome[p])]
    lines.append(f"routes equal for every member: {len(same)} of {len(paths)}")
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
    lines.append("== Files: the status and the kind of content are compared, not the bytes")
    lines += [f"{p}  {why}" for p, why in sorted(FILES.items()) if p in paths]
    lines.append("")
    lines.append("== Routes with no row in the copy to make a path from")
    lines += empty
    lines.append("")
    lines.append("== Not compared (the reason)")
    lines += [f"{p}  {why}" for p, why in sorted(NOT_COMPARED.items())]
    lines.append("")
    lines.append("== By role id: request pairs equal / different")
    for role in sorted(by_role):
        lines.append(f"role {role}: {by_role[role]['equal']} / {by_role[role]['different']}")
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
