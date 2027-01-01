# evals/

Skill evals (#1107; spec `docs/superpowers/specs/2026-10-25-skill-revamp-evals-design.md`), run by `scripts/skill-evals.sh`.
Header of that script has the flags, the staging rules and the exit codes.

```
evals/
  <skill>/{routing,behaviour}/<case>/{prompt.md|case.yaml, graders/*.md, graders/_selftest/}   one skill's cases
  <skill>/fixture.sh                                                                           optional, runs in a scrubbed temp dir
  _families/<family>/<member>/{prompt.md, graders/*.md, graders/_selftest/}                    a family set; <member> is a skill's dir name
  _families/<family>/README.md                                                                 optional, what the family separates
  plugin/ _lib/ mocks/ stubs/                                                                  the eval plugin shell and shared helpers
```

- `bootstrap` lives in `bootstrap/`, not `skills/`; `scripts/skill-evals.sh` treats it as a skill (`evals/bootstrap/...`).
- A family set checks that near-neighbour skills do not steal each other's prompts. Each member's grader is `type: regex`,
  `target: trace`, anchored on the first Skill call. `--selftest` walks every family case; a real run adds a family's whole set
  (ablation none, own cost cap `--family-max-cost-usd`, default 12) when a selected member's description changed vs the merge base,
  or when `--family <name>` is given. When the day's spend can't fit the family's cap, the skill cases still run and the run prints
  `FAMILY SKIPPED` and exits 2, unless a missed gate (4) or a low score (1) comes first. A `--dry-run` prints the same line but exits 0.
- Selftest replies for a grader sit in `graders/_selftest/<grader>.pass.<ext>` and `.fail.<ext>`: `txt` (reply), `files`, `tools`,
  or `trace` (for `target: trace`: `run.trace.map(JSON.stringify).join("\n")`, one compact JSON message per line; a Skill call is an
  assistant message with `{"type":"tool_use","name":"Skill","input":{"skill":"<name>"}}`; read from the claude 2.1.312 bundle, the exact
  message envelope is checked on the first real family run).
- Regex graders are JavaScript (`new RegExp(pattern, flags).test(text)`; flags `dgimsuvy`; `count:N` counts with `g`). `--selftest` runs
  them in node as written, so `(?i)`, `(?s)` and `\A` are reported as `SELFTEST-REGEX`. A first-Skill-call grader reads
  `flags: s`, `pattern: '^(?:(?!"skill"\s*:)[\s\S])*"skill"\s*:\s*"(?:[\w-]+:)?<member>"'`.

## Coverage and weekly sweeps

The merge gate checks the native packs in `providers/skill-packs.sh` and six extra skills.
These commands read local files and spend nothing.

```bash
targets=(--packs core,planning --skills bugReport,bugFixOrchestrator,syncDocs,testAudit,deslop,intent-layer-lint)
bash scripts/skill-evals.sh --selftest --all
bash scripts/skill-evals.sh --check-coverage "${targets[@]}"
bash scripts/skill-evals.sh --check-coverage --strict-freshness "${targets[@]}"
bash scripts/skill-evals.sh --weekly-plan "${targets[@]}"
```

Self-test parses fixtures without running them. It checks JavaScript patterns and tool inputs in a VM
with a 500 ms deadline per sample. A passing self-test never updates a baseline.

`--check-coverage` exits 1 if any selected skill lacks a graded routing or behaviour case.
Missing, incomplete or expired measurements warn on PRs and leave the exit code at 0 when all cases exist.
A current result needs a measured `fire_rate` (hits/attempts), a numeric behaviour `delta` and a valid
`last_run` within 30 calendar days. Day 30 counts. Future dates and placeholders do not.

The weekly [freshness check](../.github/workflows/skill-eval-freshness.yml) adds `--strict-freshness`
so any outstanding measurement exits 1. It only reads recorded results and never starts a paid run.

The plan schedules results that expire this week by their last valid day, then spreads missing and stale
runs across seven days. Use one invocation per skill. Save the plan once
at the start of the week. At $8 per skill, an even split of 35 skills reserves $40 per day. The plan refuses
a daily reservation of $60 or more. The shared ledger still decides whether each run can start.

Only the owner or lane lead runs the paid commands. Review the fixture diff first. Use a clean trusted
branch at the target commit, with no pending skill description changes that would add family runs.
For each skill on today's list run `bash scripts/skill-evals.sh --skills "$skill" --max-cost-usd 8`.
Record the run ID, model, commit, fire rate, mean with-minus-without behaviour score, date and PR
in `evals/<skill>/status.md`. Keep prior results for comparison. Exclude partial or failed provider runs.
