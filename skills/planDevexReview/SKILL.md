---
name: planDevexReview
description: "Use when a plan adds or changes an API, CLI, SDK, config or setup flow and you need to know how painful it is for the developers who adopt or join it: install steps, error output, docs, migration path, ramp-up. Rates friction by severity. Not for end-user screens or security review."
argument-hint: "[plan-path] [--output <path>] [--slim] [--prior-findings <path>] [--diff <path>]"
allowed-tools: Bash(git *), Bash(ls *), Bash(mkdir *), Bash(SHARED_DIR=*), Agent, Read, Write, Glob, Grep, Skill, AskUserQuestion
---

# Plan Devex Review — DX Lens on Plan Docs

Friction mapping for plan documents. Identifies severity-rated DX gaps that will hurt implementers or downstream contributors.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Overview

Reads a plan directory's engineering-facing docs (auto-discovers latest if no arg) plus the repo's conventions (`AGENTS.md`, `.agents/rules/*.md`). Identifies DX friction across six dimensions, rating each finding on the shared severity scale with a concrete fix. Writes the review to `plans/<feature>/devex-review.md` so `/autoplan` can consolidate.

## Inputs

- Plan — path arg, OR auto-discover per `_shared/plan-discovery.md`:
  ```bash
  SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
  source "$SHARED_DIR/repo-slug.sh"
  PLAN_DIR=$(ls -1dt "$AW_DIR/plans/"*/ 2>/dev/null | head -1)
  ```
- From the plan dir, per the `_shared/plan-layout.md` reader matrix: `plan.md` + **`engineering.md`** + **`TASKS.md`** — the DX lens must see the API surface and task breakdown it judges (legacy alias `design.md` → engineering.md only if the canonical file is absent)
- `--output <path>` (optional) — explicit output file path. `/autoplan` passes `--output <round-dir>/devex-review.md`.
- `--slim` (optional) — compact output: findings tables and verdict only
- `--prior-findings <path>` (optional) — the findings still open for this lens from the last `/autoplan` round. Turns on delta mode.
- `--diff <path>` (optional) — `plan.diff`, the plan's changes since that round. Turns on delta mode.
- Repo conventions: `AGENTS.md` (or `CLAUDE.md` if that is all the repo has), every `.agents/rules/*.md` (fall back to `.claude/rules/*.md` or `.cursor/rules/*.mdc` in repos not yet migrated)

## Steps

**Summary header and delta mode** (`${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/plan-delta.md`): every review file opens with its summary header. With `--prior-findings` or `--diff`, read that file and write its delta review in place of Steps 3 to 6. Resolve the plan and the output path as usual.

1. Resolve the plan via the Inputs block. Resolve the output path: `--output` verbatim if provided; otherwise `$AW_DIR/plans/<feature>/devex-review.md`.
2. Read `plan.md` + `engineering.md` + `TASKS.md` + `AGENTS.md` + each rule file under `.agents/rules/` (or the legacy fallbacks above). Note any missing plan doc in the Summary.
3. For each of six dimensions, identify findings with severity per `_shared/severity.md` (CRITICAL / HIGH / MEDIUM / LOW):
   - **API surface ergonomics** — argument shapes, defaults, error responses, idempotency, discoverability (judge the actual API in engineering.md, not the TL;DR)
   - **Setup / install friction** — required pre-reqs, install steps, environment assumptions. **Must include a time-to-first-success estimate in minutes**, with the assumptions behind it.
   - **Error messages & observability** — log structure, error codes, debuggability, traceability, instrumentation
   - **Documentation completeness for this feature** — does the plan specify what docs will be written/updated? Are required reference docs already in place?
   - **Backwards compatibility / migration** — are existing users kept working? Versioning? Deprecation path? Schema migration plan?
   - **Ramp-up cost for a new contributor** — **must include a named tribal-knowledge list**: each unwritten fact a new dev would need to be told, listed by name (or the literal `None.`)
4. For each finding write: dimension, severity, evidence (cite plan doc + line numbers), concrete fix recommendation. When the finding is that something is *missing* from the plan, use the evidence-of-absence format: `Evidence: absent — searched <terms/sections>`.
5. Derive the verdict per `_shared/severity.md`: any CRITICAL ⇒ BLOCKED; any HIGH ⇒ NEEDS_WORK; otherwise PASS.
6. Write to the resolved output path. Ensure the parent dir exists with `mkdir -p`. Structure:
   ```markdown
   <summary header per `_shared/plan-delta.md`, lens: planDevexReview>

   # Plan Devex Review — <feature>
   
   **Plan:** <relative path>
   **Reviewed:** <ISO date>
   
   ## Summary
   <3–5 sentences. Top frictions, blockers. Time-to-first-success: ~N minutes.>
   
   ## Findings by severity
   <Severity definitions in `_shared/severity.md`. EVERY severity section below is
   mandatory and contains either findings or the literal line `None.` — an empty
   section is indistinguishable from a skipped one and is invalid.>
   ### CRITICAL
   - **<Dimension>:** <finding>
     - Evidence: plan line N — "<quote>"  (or: absent — searched <terms>)
     - Fix: <concrete recommendation>
   ### HIGH
   …
   ### MEDIUM
   …
   ### LOW
   …
   
   ## Per-dimension summary
   | Dimension | Worst severity | Findings |
   |---|---|---|
   | API surface ergonomics | … | N |
   | Setup / install (time-to-first-success: ~N min) | … | N |
   | Error messages & observability | … | N |
   | Docs completeness | … | N |
   | Backwards compatibility | … | N |
   | Ramp-up cost (tribal-knowledge items: N) | … | N |
   
   ## Verdict
   <One sentence citing the driving findings, then the literal final line:>
   verdict: <PASS|NEEDS_WORK|BLOCKED>
   ```

## Outputs

- Default: `$AW_DIR/plans/<feature>/devex-review.md`
- When the caller passes `--output <path>`: that exact path (`/autoplan` passes a path in its round folder)

## Next steps

- `/autoplan` — if running standalone, fan out other lenses
- `/review` — if the plan is already implemented and you want a code-level DX check

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/planDevexReview-<timestamp>.json` with the Write tool (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front) first, along with every other file the run writes; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

Keys: `skill` (`planDevexReview`), `artifacts` (absolute paths: `$AW_DIR/plans/<feature>/devex-review.md`), `summary` (one line),
plus `verdict` (`PASS | NEEDS_WORK | BLOCKED`, copied from the report's last `verdict:` line).

The block is the result file's JSON copied unchanged, never retyped from memory: the same keys and the same absolute paths (Read the file back if it is no longer in view). Its shape:

```aw-result
{ "skill": "planDevexReview", "artifacts": ["<absolute devex-review.md path>"], "summary": "<one line>", "verdict": "PASS | NEEDS_WORK | BLOCKED" }
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
