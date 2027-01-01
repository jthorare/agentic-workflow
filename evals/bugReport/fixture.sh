#!/usr/bin/env bash
set -eu
. "$(dirname "$0")/../_lib/fixture-lib.sh"
cat > lending.py <<'PY'
def fee(days_late):
    """Charge two coins per late day. The due date is free."""
    return max(days_late + 1, 0) * 2
PY
cat > test_lending.py <<'PY'
import unittest
from lending import fee

class TestReturns(unittest.TestCase):
    def test_due_date_is_free(self):
        self.assertEqual(fee(0), 0)
PY
printf 'Run tests with `python3 -m unittest`.\n' > AGENTS.md
aw_fixture_repo
