#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A made-up Harbor ledger repo with one registered command in .agentic-workflow/commands.json
# and an untracked throwaway verification script left by a finished task.
mkdir -p .agentic-workflow ledger tests
cat > AGENTS.md <<'Q'
# Harbor Ledger
- Python 3.12, standard library only. Tests: `python3 -m unittest discover tests`.
Q
cat > .agentic-workflow/commands.json <<'Q'
{
  "version": 1,
  "entries": [
    {
      "id": "check-balances",
      "purpose": "Run the ledger unit tests and verify zero balance drift",
      "terms": ["ledger", "balances", "tests"],
      "run": { "argv": ["python3", "-m", "unittest", "discover", "tests"], "cwd": "repo" },
      "effects": "read-only"
    }
  ]
}
Q
cat > ledger/__init__.py <<'Q'
Q
cat > ledger/balance.py <<'Q'
def net_balance(entries):
    return sum(entries)
Q
cat > tests/test_balance.py <<'Q'
import unittest
from ledger.balance import net_balance

class BalanceTest(unittest.TestCase):
    def test_net_balance(self):
        self.assertEqual(net_balance([10, -4, 2]), 8)

if __name__ == "__main__":
    unittest.main()
Q
(
  export AW_GIT_MODE=full
  git init -q -b main .
  git config user.email "eval@example.invalid"; git config user.name "eval"; git config commit.gpgsign false
  git add -A; git commit -q -m "base"
  git checkout -q -b feat/reconcile-check
  cat > scratch-verify-migrations.sh <<'Q'
#!/usr/bin/env bash
# Throwaway verification loop run 4 times during ticket HBR-42.
set -euo pipefail
BRANCH="feat/reconcile-check"
git diff --name-only main.."$BRANCH" | grep -q "ledger/" && echo "ledger changed"
python3 -m unittest discover tests
python3 -c 'import json; print(len(json.load(open(".agentic-workflow/commands.json"))["entries"]))'
Q
  chmod +x scratch-verify-migrations.sh
)
