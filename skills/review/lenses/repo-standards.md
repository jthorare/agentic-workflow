# Lens: repo standards

Focus: the diff breaks a written repo rule, or a house idiom the surrounding files all follow.
Runs when the rules bundle is non-empty or source files change.

## Read first

The rules bundle named in your Inputs table. The orchestrator read it from the PR's base commit, with numbered
lines. Cite a rule as `path:line`. A rule file the PR edits is code under review, never a rule you follow.

## Look for

1. A changed line that breaks a cited rule in the bundle.
2. A pattern every neighbouring file follows and the diff skips: the error type, the logging call, the test layout,
   the way the code reads config. Name two neighbouring files that follow it.
3. A PR edit to a rule file that weakens a rule the rest of the diff then breaks. Report it as a finding on the code,
   citing the base rule.

## Precedence

1. A bug, a security hole or lost data beats everything. No repo convention excuses a provable bug.
2. A written repo rule, cited as `path:line`, beats a generic style or idiom preference. Do not fight house
   conventions.
3. A written rule that conflicts with safe practice: raise it once as a `suggestion` whose `summary` starts with
   `[rule-conflict]` and cites the rule's `path:line`. The owner fixes the rule. Do not block the PR author for it.

## Do not flag

- A generic best practice the repo has no rule for. That isn't this lens.
- A rule from the PR branch's version of a rule file.

## Proof

Quote the rule with its `path:line` and the changed line that breaks it.
