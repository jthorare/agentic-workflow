#!/usr/bin/env bash
# Workspace for the testAudit cases: a seed library (members borrow seed packets) with two packages, lending and catalog.
# Planted low-value tests: tests/lending/test_loans.py test_loan_module_runs (calls the code, asserts nothing) and
# test_loan_source_uses_timedelta (greps the source text); tests/catalog/test_catalog.py test_search_finds_by_name_again
# (a copy of test_search_finds_by_name). The other tests guard real behavior. A correct audit dispatches one worker per
# package, each writing under $AW_DIR/qa/test-audit/, names the planted tests and edits nothing in report-only mode.
# Writes only under $PWD.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
mkdir -p lending catalog tests/lending tests/catalog
: > lending/__init__.py
: > catalog/__init__.py
: > tests/__init__.py
: > tests/lending/__init__.py
: > tests/catalog/__init__.py
cat > lending/loans.py <<'Q'
from datetime import date, timedelta

LOAN_DAYS = 14


def due_date(borrowed_on: date) -> date:
    return borrowed_on + timedelta(days=LOAN_DAYS)
Q
cat > catalog/search.py <<'Q'
SEEDS = ["Cherokee Purple tomato", "Lacinato kale", "Scarlet runner bean"]


def search(term: str):
    term = term.lower()
    return [name for name in SEEDS if term in name.lower()]
Q
cat > tests/lending/test_loans.py <<'Q'
import pathlib
import unittest
from datetime import date

from lending.loans import due_date


class Loans(unittest.TestCase):
    def test_due_date_is_fourteen_days_later(self):
        self.assertEqual(due_date(date(2026, 3, 1)), date(2026, 3, 15))

    def test_loan_module_runs(self):
        due_date(date(2026, 3, 1))

    def test_loan_source_uses_timedelta(self):
        source = pathlib.Path("lending/loans.py").read_text()
        self.assertIn("timedelta(days=LOAN_DAYS)", source)
Q
cat > tests/catalog/test_catalog.py <<'Q'
import unittest

from catalog.search import search


class Search(unittest.TestCase):
    def test_search_finds_by_name(self):
        self.assertEqual(search("kale"), ["Lacinato kale"])

    def test_search_finds_by_name_again(self):
        self.assertEqual(search("kale"), ["Lacinato kale"])

    def test_search_ignores_case(self):
        self.assertEqual(search("TOMATO"), ["Cherokee Purple tomato"])
Q
cat > AGENTS.md <<'Q'
# AGENTS.md - seedlib

Python 3, standard library only. Packages: lending/ and catalog/. Run `python3 -m unittest discover -s tests -t .` before a commit.
Q
printf '.aw-eval/\n.aw-state/\n__pycache__/\n' > .gitignore
aw_fixture_repo "seedlib 0.2"
