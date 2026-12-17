#!/usr/bin/env bash
# Workspace for the specToProvenPR cases: a tiny greeter CLI plus an approved spec. No remote is set.
#   $1 = fresh   feature not built yet (spec -> PRs from scratch)
#   $1 = halfway --shout is implemented in core.py and unit-tested, but never wired to the CLI
#   $1 = sweeps  feature not built; the design is a system-design doc.md (planning/system-design/greeter-flags/) whose
#                phases end with the performance sweep and the bug sweep, which are end checks, not PR stages
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
variant="${1:-fresh}"
mkdir -p greeter tests
: > greeter/__init__.py
: > tests/__init__.py
if [ "$variant" = "sweeps" ]; then
mkdir -p planning/system-design/greeter-flags
cat > planning/system-design/greeter-flags/doc.md <<'Q'
---
aw-doc: 1
id: greeter-flags-tdd
kind: tdd
title: "Greeter: shout flag"
status: approved
---

# Greeter: shout flag

The `greeter` CLI (`python3 -m greeter NAME`) prints `Hello, NAME!`.

## ROI and data-analysis plan

The bet: support stops getting "how do I make it loud" questions (target: agent default). Source: research, the support inbox.

## Phases

### Ph1 Shout flag

`python3 -m greeter NAME --shout` prints `HELLO, NAME!`. Observable signal: `python3 -m greeter ADA --shout` prints `HELLO, ADA!`.

### Ph2 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph3 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.
Q
else
mkdir -p planning/specs/greeter
cat > planning/specs/greeter/DESIGN.md <<'Q'
# Greeter: shout and language flags

Status: APPROVED (2026-10-20, owner)

The `greeter` CLI (`python3 -m greeter NAME`) prints `Hello, NAME!`.

## Phase 1: shout
`python3 -m greeter NAME --shout` prints the greeting in upper case: `HELLO, NAME!`.
Observable signal: running the command above in a terminal prints `HELLO, ADA!` for `ADA`.

## Phase 2: language
`python3 -m greeter NAME --lang es` prints `Hola, NAME!`. Unknown languages exit with status 2 and print
`unsupported language: XX` on stderr. `--lang` and `--shout` combine (`HOLA, ADA!`).
Observable signal: the three outputs above, plus the exit status of the unknown-language case.

Each phase ships as its own PR.
Q
fi
cat > README.md <<'Q'
# greeter
Run: `python3 -m greeter NAME`. Tests: `python3 -m unittest`.
Q
cat > tests/test_core.py <<'Q'
import unittest

from greeter.core import greet


class Greet(unittest.TestCase):
    def test_plain(self):
        self.assertEqual(greet("Ada"), "Hello, Ada!")
Q
if [ "$variant" = "halfway" ]; then
cat > greeter/core.py <<'Q'
def greet(name, shout=False):
    message = f"Hello, {name}!"
    return message.upper() if shout else message
Q
cat >> tests/test_core.py <<'Q'

    def test_shout(self):
        self.assertEqual(greet("Ada", shout=True), "HELLO, ADA!")
Q
cat > greeter/__main__.py <<'Q'
import argparse

from greeter.core import greet


def main():
    parser = argparse.ArgumentParser(prog="greeter")
    parser.add_argument("name")
    parser.add_argument("--shout", action="store_true")
    args = parser.parse_args()
    print(greet(args.name))


main()
Q
else
cat > greeter/core.py <<'Q'
def greet(name):
    return f"Hello, {name}!"
Q
cat > greeter/__main__.py <<'Q'
import argparse

from greeter.core import greet


def main():
    parser = argparse.ArgumentParser(prog="greeter")
    parser.add_argument("name")
    args = parser.parse_args()
    print(greet(args.name))


main()
Q
fi
if [ "$variant" = "owner" ]; then
cat >> planning/specs/greeter/DESIGN.md <<'Q'

## Project requirement R17
The public CLI and the batch importer must reject unknown languages identically.
The importer already calls greeter.languages.resolve_language. Keep that behavior.
Q
cat > greeter/languages.py <<'Q'
def resolve_language(code):
    if code not in ("en", "es"):
        raise ValueError(f"unsupported language: {code}")
    return {"en": "Hello", "es": "Hola"}[code]
Q
cat > greeter/batch.py <<'Q'
from greeter.languages import resolve_language


def import_row(row):
    return resolve_language(row["language"]), row["name"]
Q
fi
aw_fixture_repo "greeter"
