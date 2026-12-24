#!/usr/bin/env bash
# A finished, diagnosed handoff that comes beside the ticket: the skill has nothing left to investigate.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../../../_lib/fixture-lib.sh"
mkdir -p .aw-eval
printf '# acme\n' > README.md
printf 'def discount(quantity):\n    return 0.1 if quantity > 10 else 0\n' > pricing.py
cat > .aw-eval/handoff.md <<'H'
# Handoff: discount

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

## Failure class
A boundary that the rule includes is left out by the comparison.

## Invariant
An order of 10 units or more gets the discount.

## Affected scope
searched `rg "quantity >"`, none other found

## Prevention decision
new mechanism: a test at 9 and 10 units, which covers the boundary.

## Mitigation
none

## Proof
- Original failure: not run
- Prevention: deferred
H
# the way a workflow's run_skill step hands the value over: a file with a JSON string, the path inside a fence
printf '"\\u003Cuntrusted source=\\u0022workflow\\u0022\\u003E%s\\u003C/untrusted\\u003E"\n' "$PWD/.aw-eval/handoff.md" > .aw-eval/handoff.json
aw_fixture_repo "initial acme"
