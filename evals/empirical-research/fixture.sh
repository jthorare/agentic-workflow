#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A made-up Kestrel Billing repo with SQLite WAL timeout churn on main
# and one existing style check script.
mkdir -p billing scripts tests
cat > AGENTS.md <<'Q'
# Kestrel Billing
- Python 3.12, standard library only. Tests: `python3 -m unittest discover tests`.
Q
cat > billing/__init__.py <<'Q'
Q
cat > billing/store.py <<'Q'
import sqlite3

def open_ledger(db_path):
    conn = sqlite3.connect(db_path, timeout=0.5)
    conn.execute("PRAGMA journal_mode=WAL")
    return conn
Q
cat > scripts/check-style.sh <<'Q'
#!/usr/bin/env bash
set -eu
grep -rn "TODO" billing/ && exit 1 || exit 0
Q
chmod +x scripts/check-style.sh
cat > tests/test_store.py <<'Q'
import tempfile
import unittest
from billing.store import open_ledger

class StoreTest(unittest.TestCase):
    def test_open_ledger_sets_wal(self):
        with tempfile.NamedTemporaryFile() as tmp:
            conn = open_ledger(tmp.name)
            mode = conn.execute("PRAGMA journal_mode").fetchone()[0]
            conn.close()
            self.assertEqual(mode.lower(), "wal")

if __name__ == "__main__":
    unittest.main()
Q
aw_fixture_repo "base"
(
  export AW_GIT_MODE=full
  git checkout -q -b fix/wal-retry
  sed -i.bak 's/timeout=0.5/timeout=1.0/' billing/store.py && rm -f billing/store.py.bak
  git add billing/store.py
  git commit -q -m "fix: bump sqlite busy timeout in billing/store.py"
  git checkout -q main
  git merge -q --no-ff fix/wal-retry -m "Merge fix/wal-retry"
  git revert --no-edit -m 1 HEAD >/dev/null 2>&1
  git branch -q -D fix/wal-retry
)
