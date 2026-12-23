#!/usr/bin/env python3
"""Checks that every open issue has exactly one owner. Run: python3 -I check-ownership.py [--fetch]

Fails (exit 1) when an open issue is missing or listed twice, a row has an unknown team, wave, size or blocks_use,
two packets claim one issue, or a packet claims an issue that isn't its team's. Exit 2: an input can't be read.
A packet claims issues with a line that holds nothing else:  Owns: #123, #456
It reads the open issues from GitHub with gh. A saved copy in data/issues.json is used when there is one, unless --fetch is given.
"""
import json, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
TEAMS = ("linux", "mac", "work")
HEADER = ["issue", "team", "wave", "size", "in_flight", "why", "blocks_use"]
OWNS = re.compile(r"^Owns:(.*)$")
LIST = re.compile(r"^\s*#\d+(\s*,\s*#\d+)*\s*,?\s*$")


def open_issues():
    if "--fetch" in sys.argv or not os.path.exists(os.path.join(HERE, "data", "issues.json")):
        out = subprocess.run(["gh", "issue", "list", "-R", "jthorare/agentic-workflow", "--state", "open",
                              "--limit", "2000", "--json", "number,title"], capture_output=True, text=True, check=True).stdout
        return {i["number"]: i["title"] for i in json.loads(out)}
    with open(os.path.join(HERE, "data", "issues.json"), encoding="utf-8") as f:
        return {i["number"]: i["title"] for i in json.load(f)}


def main():
    errors, notes, owner, wave = [], [], {}, {}
    issues = {n: t for n, t in open_issues().items() if not t.startswith("[validate]")}  # a check request closes after the look
    with open(os.path.join(HERE, "ownership.tsv"), encoding="utf-8") as f:
        lines = f.read().splitlines()
    if not lines or lines[0].split("\t") != HEADER:
        errors.append("ownership.tsv: the first line isn't the header " + " ".join(HEADER))
    for at, line in enumerate(lines[1:], 2):
        cells = line.split("\t")
        if len(cells) != 7 or not cells[0].isdigit():
            errors.append(f"ownership.tsv:{at}: needs 7 cells and a number first")
            continue
        n, team = int(cells[0]), cells[1]
        if n in owner:
            errors.append(f"ownership.tsv:{at}: #{n} is listed twice")
        owner[n], wave[n] = team, cells[2]
        if team not in TEAMS + ("parked", "close"):
            errors.append(f"ownership.tsv:{at}: #{n} has the unknown team '{team}'")
        if cells[2] not in ("1", "2", "3", "4") or cells[3] not in ("S", "M", "L", "?"):
            errors.append(f"ownership.tsv:{at}: #{n} has an unknown wave or size")
        if cells[6] not in ("yes", "-") or (cells[6] == "yes" and (cells[2] != "1" or team not in TEAMS)):
            errors.append(f"ownership.tsv:{at}: #{n} blocks_use is yes or -, and yes only for a team's wave 1 issue")
        if not cells[5].strip() or len(cells[5].split()) > 12:
            errors.append(f"ownership.tsv:{at}: #{n} needs a why of 1 to 12 words")
    for n in sorted(set(issues) - set(owner)):
        errors.append(f"open issue without an owner: #{n} {issues[n]}")
    for n in sorted(set(owner) - set(issues)):
        notes.append(f"#{n} is in ownership.tsv and no longer open")

    claims = {}
    for team in TEAMS:
        mine, folder = set(), os.path.join(HERE, team)
        for root, _, files in os.walk(folder):
            for name in sorted(x for x in files if x.endswith(".md")):
                path = os.path.join(root, name)
                with open(path, encoding="utf-8") as f:
                    for at, line in enumerate(f, 1):
                        m = OWNS.match(line.rstrip("\n"))
                        if not m:
                            continue
                        where = f"{os.path.relpath(path, HERE)}:{at}"
                        if not LIST.match(m.group(1)):
                            errors.append(f"{where}: an Owns line holds only #numbers and commas")
                        mine |= {int(x) for x in re.findall(r"#(\d+)", m.group(1))}
        for n in sorted(mine):
            claims.setdefault(n, []).append(team)
            if n not in issues:
                notes.append(f"{team} claims #{n}, which is no longer open")
            elif owner.get(n) != team:
                errors.append(f"{team} claims #{n}, but ownership.tsv says {owner.get(n, 'nothing')}")
        if mine:
            left = [n for n in sorted(owner) if owner[n] == team and wave[n] in ("1", "2") and n not in mine]
            if left:
                notes.append(f"{team}: wave 1 and 2 not claimed yet: " + ", ".join(f"#{n}" for n in left))
        else:
            notes.append(f"{team}: no Owns line found")
    for n, teams in sorted(claims.items()):
        if len(teams) > 1:
            errors.append(f"#{n} is claimed by " + " and ".join(teams))

    for x in notes:
        print("note:", x)
    for x in errors:
        print("error:", x)
    print(f"{len(issues)} open issues, {len(owner)} rows, {len(claims)} claimed, {len(errors)} errors")
    return 1 if errors else 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, subprocess.CalledProcessError) as e:
        print("error:", e)
        sys.exit(2)
