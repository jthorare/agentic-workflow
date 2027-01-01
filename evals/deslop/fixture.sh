#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
mkdir -p src tests
cat > src/pricing.py <<'Q'
def subtotal(prices):
    return sum(prices)
Q
cat > tests/test_pricing.py <<'Q'
import unittest
from src.pricing import subtotal

class PricingTest(unittest.TestCase):
    def test_subtotal(self):
        self.assertEqual(subtotal([10, 20]), 30)

if __name__ == "__main__":
    unittest.main()
Q
aw_fixture_repo "base"
(
  export AW_GIT_MODE=full
  git checkout -q -b feat/discount-tier
  cat > src/pricing.py <<'Q'
import os  # unused import left by generator

def _unused_wrapper(items):
    return sum(items)

def subtotal(prices):
    # Add up all prices
    if prices is None:
        return 0
    print("DEBUG subtotal", prices)
    return sum(prices)
Q
  git add src/pricing.py
  git commit -q -m "feat: add discount prep"
)
