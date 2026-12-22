#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A billing feature branch that touches four layers: schema, service, API and docs, about 500 changed lines.
mkdir -p db app tests docs
cat > AGENTS.md <<'Q'
# Billing
- Python 3.12, standard library only. Tests: `python -m unittest discover tests`.
- Never commit to main.
Q
: > app/__init__.py
(
  export AW_GIT_MODE=full
  git init -q -b main .
  git config user.email "eval@example.invalid"; git config user.name "eval"; git config commit.gpgsign false
  git add -A; git commit -q -m "base"
  git checkout -q -b feat/billing
  { echo "-- invoices schema"; for i in $(seq 1 120); do echo "CREATE TABLE IF NOT EXISTS invoice_part_$i (id INTEGER PRIMARY KEY, amount_cents INTEGER NOT NULL);"; done; } > db/schema.sql
  { echo "from . import models"; for i in $(seq 1 120); do printf 'def charge_%s(cents):\n    return cents + %s\n\n' "$i" "$i"; done; } > app/service.py
  : > app/models.py
  { for i in $(seq 1 120); do printf 'def route_%s():\n    from .service import charge_%s\n    return charge_%s(100)\n\n' "$i" "$i" "$i"; done; } > app/api.py
  { echo "# Billing API"; for i in $(seq 1 100); do echo "- route_$i charges part $i."; done; } > docs/api.md
  cat > tests/test_service.py <<'Q'
import unittest
from app.service import charge_1

class ServiceTest(unittest.TestCase):
    def test_charge(self):
        self.assertEqual(charge_1(100), 101)

if __name__ == "__main__":
    unittest.main()
Q
  git add -A; git commit -q -m "feat: billing"
)
