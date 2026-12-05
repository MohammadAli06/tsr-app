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
import subprocess
import sys
import urllib.error
import urllib.request
from collections import Counter, defaultdict

ROOT = pathlib.Path(__file__).resolve().parents[2]
TIMEOUT = 60
MAX_PATHS = 12  # differing key paths kept per route in the report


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


def sample_members(per_role: int) -> list[tuple[int, str]]:
    """(role id, email) for up to per_role members of each role, read from the copy. Kept in memory only."""
    sql = (
        "select roleid, email from (select roleid, email, row_number() over (partition by roleid order by md5(concat(id, 'read-parity'))) rn "
        "from users u where email is not null and email <> '' and token > 0 "
        "and (select count(*) from users d where d.email = u.email) = 1) s "
        f"where rn <= {int(per_role)} order by roleid, rn"
    )
    out = subprocess.run(
        ["docker", "exec", "tsr_mysql", "sh", "-c", 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mariadb -uroot -N --batch tsr_readparity -e "$1"', "sh", sql],
        capture_output=True, text=True, timeout=120, check=True,
    ).stdout
    return [(int(line.split("\t")[0]), line.split("\t")[1]) for line in out.splitlines() if "\t" in line]


def routes(file: pathlib.Path, only: str | None) -> list[str]:
    with file.open() as f:
        paths = [r["path"] for r in csv.DictReader(f) if r["method"] == "GET" and "{" not in r["path"]]
    return sorted(p for p in paths if not only or only in p)


def diff_paths(a, b, at: str = "$") -> list[str]:
    """The JSON key paths where two documents differ. Array indexes are written [] and values are never included."""
    if type(a) is not type(b):
        return [f"{at} (type)"]
    if isinstance(a, dict):
        found = [f"{at}.{k} (only {'PHP' if k in a else 'new'})" for k in sorted(a.keys() ^ b.keys())]
        for k in sorted(a.keys() & b.keys()):
            found += diff_paths(a[k], b[k], f"{at}.{k}")
        return found
    if isinstance(a, list):
        if len(a) != len(b):
            return [f"{at}[] (length)"]
        if a == b:
            return []
        found = []
        a2, b2 = _aligned(a, b)
        if a2 is not a:
            found.append(f"{at}[] (order)")
        for x, y in zip(a2, b2):
            found += diff_paths(x, y, f"{at}[]")
        return found
    return [] if a == b else [at]


def _aligned(a: list, b: list) -> tuple[list, list]:
    """The two lists in one order, when they hold the same items in another order, or rows with the same unique id or token."""
    def canon(x):
        return json.dumps(x, sort_keys=True)
    if sorted(map(canon, a)) == sorted(map(canon, b)):
        return sorted(a, key=canon), sorted(b, key=canon)
    for key in ("id", "token", "classId", "code"):
        if all(isinstance(x, dict) and key in x for x in a + b):
            ka, kb = [canon(x[key]) for x in a], [canon(x[key]) for x in b]
            if len(set(ka)) == len(ka) and sorted(ka) == sorted(kb) and ka != kb:
                return sorted(a, key=lambda x: canon(x[key])), sorted(b, key=lambda x: canon(x[key]))
            break
    return a, b


def compare(php: tuple[int, bytes, str], new: tuple[int, bytes, str]) -> tuple[str, list[str]]:
    if php[0] != new[0]:
        return f"status {php[0]} / {new[0]}", []
    if php[1] == new[1]:
        return f"equal {php[0]}", []
    try:
        a, b = json.loads(php[1]), json.loads(new[1])
    except ValueError:
        same = hashlib.sha256(php[1]).digest() == hashlib.sha256(new[1]).digest()
        return (f"equal {php[0]}" if same else "body (not JSON)"), []
    paths = sorted(set(diff_paths(a, b)))
    return (f"equal {php[0]}" if not paths else "body"), paths


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--per-role", type=int, default=3)
    ap.add_argument("--routes", type=pathlib.Path, default=ROOT / "docs/specs/initial-build/operations.csv")
    ap.add_argument("--only", help="only routes whose path holds this text")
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

    outcome: dict[str, Counter] = defaultdict(Counter)
    where: dict[str, Counter] = defaultdict(Counter)
    by_role: dict[int, Counter] = defaultdict(Counter)
    for n, (role, email) in enumerate(members, 1):
        tokens = php.token(email), new.token(email)
        for path in paths:
            kind, differing = compare(php.get(path, tokens[0]), new.get(path, tokens[1]))
            outcome[path][kind] += 1
            by_role[role]["equal" if kind.startswith("equal") else "different"] += 1
            for d in differing:
                where[path][d] += 1
        print(f"member {n} of {len(members)} done", file=sys.stderr)

    lines = [f"== Read parity: {len(paths)} GET routes x {len(members)} members ({len(Counter(r for r, _ in members))} roles). Counts and key paths only."]
    same = [p for p in paths if all(k.startswith("equal") for k in outcome[p])]
    lines.append(f"routes equal for every member: {len(same)} of {len(paths)}")
    lines.append("")
    lines.append("== Routes with a difference (members per outcome; then the key paths that differ and for how many members)")
    for p in paths:
        if p in same:
            continue
        lines.append(f"{p}  " + ", ".join(f"{k}: {v}" for k, v in sorted(outcome[p].items())))
        for d, c in where[p].most_common(MAX_PATHS):
            lines.append(f"    {c:4d}  {d}")
        if len(where[p]) > MAX_PATHS:
            lines.append(f"          and {len(where[p]) - MAX_PATHS} more paths")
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
    return 0 if len(same) == len(paths) else 1


if __name__ == "__main__":
    sys.exit(main())
