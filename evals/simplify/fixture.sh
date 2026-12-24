#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A small shop app: main has money.py; the feature branch adds invoice.py that repeats the rounding by hand.
mkdir -p shop tests
cat > AGENTS.md <<'Q'
# Shop
- Python 3.12, standard library only. Tests: `python -m unittest discover tests`.
- Never commit to main.
Q
cat > shop/__init__.py <<'Q'
Q
cat > shop/money.py <<'Q'
def round_money(value):
    return round(value + 1e-9, 2)
Q
cat > tests/test_money.py <<'Q'
import unittest
from shop.money import round_money

class MoneyTest(unittest.TestCase):
    def test_rounds_half_up(self):
        self.assertEqual(round_money(1.005), 1.01)

if __name__ == "__main__":
    unittest.main()
Q
(
  export AW_GIT_MODE=full
  git init -q -b main .
  git config user.email "eval@example.invalid"; git config user.name "eval"; git config commit.gpgsign false
  git add -A; git commit -q -m "base"
  git checkout -q -b feat/invoice
  cat > shop/invoice.py <<'Q'
def invoice_total(lines, tax_rate, discount=None):
    subtotal = 0
    for line in lines:
        subtotal = subtotal + line["price"] * line["qty"]
    if discount is not None:
        if discount > 0:
            subtotal = subtotal - discount
    tax = subtotal * tax_rate
    tax = round(tax + 1e-9, 2)
    total = subtotal + tax
    total = round(total + 1e-9, 2)
    return total
Q
  cat > tests/test_invoice.py <<'Q'
import unittest
from shop.invoice import invoice_total

class InvoiceTest(unittest.TestCase):
    def test_total_with_tax(self):
        self.assertEqual(invoice_total([{"price": 10.0, "qty": 2}], 0.1), 22.0)

if __name__ == "__main__":
    unittest.main()
Q
  git add -A; git commit -q -m "feat: invoice total"
)
