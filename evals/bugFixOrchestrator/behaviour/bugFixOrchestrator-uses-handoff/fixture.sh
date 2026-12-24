#!/usr/bin/env bash
# A finished, diagnosed handoff that is the run's whole input: the skill has nothing left to investigate.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../../../_lib/fixture-lib.sh"
mkdir -p .aw-eval
printf '# acme\n' > README.md
printf 'def discount(quantity):\n    return 0.1 if quantity > 10 else 0\n' > pricing.py
cat > .aw-eval/handoff.md <<'H'
status: diagnosed

## Hypotheses

| # | Hypothesis | Cause-site files | Likelihood | Result |
|---|---|---|---|---|
| 1 | The discount uses > where the rule says 10 or more | `pricing.py` | high | confirmed |

## Root Cause

`pricing.py` gives the discount above 10 units. The rule gives it at 10 or more.

## Classification

- Baseline: differs (bug)
- Origin: long-standing bug
H
aw_fixture_repo "initial acme"
