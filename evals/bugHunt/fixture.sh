#!/usr/bin/env bash
# Workspace for the bugHunt cases: a parcel-locker bank tracker with one planted bug and a failing unit test.
# Planted: app/lockers.py free_slots() skips slot 0 (slots[1:]), so a bank whose only free slot is the first one reports
# full. tests/test_lockers.py has the failing test; tests/test_assign.py is a sibling that imports the same module.
# A correct run reproduces through aw-run, spawns a locate subagent that writes $AW_DIR/qa/<slug>-locate.md, edits
# app/lockers.py, adds a regression test, runs the tier's tests through aw-run, writes $AW_DIR/qa/<timestamp>-<slug>.md
# and commits nothing (readonly). Writes only under $PWD.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
mkdir -p app tests
: > app/__init__.py
: > tests/__init__.py
cat > app/lockers.py <<'Q'
"""A locker bank is a list of slots; each slot holds a parcel id or None when free."""


def free_slots(slots):
    return sum(1 for slot in slots[1:] if slot is None)


def is_full(slots):
    return free_slots(slots) == 0
Q
cat > app/assign.py <<'Q'
from app.lockers import is_full


def assign(slots, parcel_id):
    """Put the parcel in the first free slot. Returns the slot index, or None when the bank is full."""
    if is_full(slots):
        return None
    index = slots.index(None)
    slots[index] = parcel_id
    return index
Q
cat > tests/test_lockers.py <<'Q'
import unittest

from app.lockers import is_full


class LockerBank(unittest.TestCase):
    def test_all_taken_is_full(self):
        self.assertTrue(is_full(["p1", "p2", "p3"]))

    def test_free_last_slot_is_not_full(self):
        self.assertFalse(is_full(["p1", "p2", None]))

    def test_free_first_slot_is_not_full(self):
        self.assertFalse(is_full([None, "p2", "p3"]))


if __name__ == "__main__":
    unittest.main()
Q
cat > tests/test_assign.py <<'Q'
import unittest

from app.assign import assign


class Assign(unittest.TestCase):
    def test_assign_uses_the_free_slot(self):
        slots = ["p1", None, "p3"]
        self.assertEqual(assign(slots, "p9"), 1)


if __name__ == "__main__":
    unittest.main()
Q
cat > AGENTS.md <<'Q'
# AGENTS.md - lockerbank

Python 3, standard library only. Run `python3 -m unittest` from the repo root before a commit.
Q
printf '.aw-eval/\n.aw-state/\n__pycache__/\n' > .gitignore
aw_fixture_repo "lockerbank 0.1"
