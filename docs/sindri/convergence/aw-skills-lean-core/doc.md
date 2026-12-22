---
aw-doc: 1
id: aw-skills-lean-core-tdd
kind: tdd
title: "Agentic Workflow Lean Core, Skill Refinements & Prompting Convergence"
status: draft
generated: write_packet.py
source-sha256: 6945c68662083308df8251df8cbbf1e81fddd0f54c99d4aa49b9259dc3be8782
repos: [jthorare/agentic-workflow]
---

# Agentic Workflow Lean Core, Skill Refinements & Prompting Convergence

Generated from packet.json by write_packet.py; edit the packet, not this file.

## ROI & Data-Analysis Plan

See [tdd.html#roi](tdd.html#roi).

## Lean Core Cuts Default Skills From 37 to 18 Without Breaking Power Users

See [tdd.html#architecture](tdd.html#architecture).

## Unified Ticket-to-Canary Loop Fixes Five High-Frequency Friction Points

See [tdd.html#design](tdd.html#design).

## Requirements

See [tdd.html#requirements](tdd.html#requirements).

## Five Ordered PRs and Two Closing Sweeps

See [tdd.html#prs](tdd.html#prs).

## Questions

See [tdd.html#questions](tdd.html#questions).

## Decisions

See [tdd.html#decisions](tdd.html#decisions).

## Phases

### Ph1 Fix locks.sh zsh/AW_TOOLKIT resolution and harden ui-before-after

### Ph2 Add native simplify (--prose), split-to-prs, and attach-diagram-to-pr skills

### Ph3 Upgrade rootCause --linear and clickable 1-Q grill in officeHours/withInterview

### Ph4 Refine prChampion, specToProvenPR, shipRelease, canary/landAndDeploy, and aw-meta

### Ph5 Slim CORE_SKILLS 37 -> 18, add opt-in packs, and ship 6-Line Turn-0 Contract

### Ph6 Performance sweep

Exit check: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number).

### Ph7 Bug sweep

Exit check: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new.

## Requirements

- **REQ-1** When sourced from either bash or zsh with a custom AW_TOOLKIT path, locks.sh shall resolve config/lib/locks.sh and heavy-config.sh without failing.
- **REQ-2** When attach.sh uploads proof screenshots or videos to an existing pull request, attach.sh shall preserve all PR body content outside the fenced ui-before-after markers.
- **REQ-3** When the local or AWS SSO session is expired, ui-before-after stack.sh shall exit with code 2 before refreshing proof-main or starting browsers.
- **REQ-4** When invoked with --prose, simplify shall run scripts/check-prose.sh against changed markdown lines and iterate until exit code 0.
- **REQ-5** When invoked with --linear, rootCause shall collect Jam video transcripts, Grafana or SigNoz logs, and read-only PlanetScale rows without executing any write query.
- **REQ-6** While running interactively outside a headless Sindri step, officeHours and withInterview shall present one clickable AskUserQuestion prompt per turn and publish an ASD-STE100 Linear Spec.
- **REQ-7** When a PR has both open review threads and failing CI checks, prChampion shall resolve merge conflicts first, review threads second, and CI failures third.
- **REQ-8** When shipRelease constructs a PR body, shipRelease shall run sindri library validate --pr-body before calling gh pr create.
- **REQ-9** When canary evaluates a deployed build, canary shall check Buildkite MCP status, flag Kubernetes pod restart deltas above baseline, and support scheduling a +3h soak pass.
- **REQ-10** When AnswerOwnerService receives the exact same trimmed answer for an already-answered question, AnswerOwnerService shall return the stored answer without appending a duplicate log line.
- **REQ-11** When two open lane PRs modify overlapping file paths, aw-meta watch shall emit one OVERLAP event per newly overlapping lane pair.
- **REQ-12** When setup.sh runs with default flags, setup.sh shall link exactly 18 skills from CORE_SKILLS plus bootstrap and unlink only toolkit-managed symlinks for disabled packs.
- **REQ-13** When enhancePrompt rewrites a request, enhancePrompt shall output all six lines of the Turn-0 Contract with at least one cited codebase precedent and one runnable verification command.

## Test plan

| Row | Check | Verifies |
|---|---|---|
| TP-1 | Run `bash skills/ui-evidence/scripts/lib/tests/locks.test.sh` and `zsh -c 'source skills/ui-evidence/scripts/lib/locks.sh && type with_stack_lock_and_heavy_job_lock'` under a relocated `AW_TOOLKIT` symlink. | Ph1 |
| TP-2 | Run `node --test skills/ui-before-after/scripts/lib/attach-body.test.mjs` covering first-time append, idempotent re-run replacement inside fenced markers, and preservation of surrounding PR description text. | Ph1 |
| TP-3 | Run `bash skills/ui-before-after/scripts/attach.test.sh`, `stack.test.sh`, `proof.test.sh`, `lease.test.sh`, and `release.test.sh` with `UI_BEFORE_AFTER_REPO` and `WEB_APP_ROOT` unset to prove zero hardcoded path dependencies. | Ph1 |
| TP-4 | Verify `stack.sh sso` exits `2` with actionable login instructions before touching `proof-main` when the SSO probe fails. | Ph1 |
| TP-5 | Run `bash providers/tests/skill-packs.test.sh` to confirm every new skill directory belongs to exactly one pack with zero orphans or duplicates. | Ph2 |
| TP-6 | Run `scripts/check-prose.sh --base main skills/simplify/SKILL.md skills/split-to-prs/SKILL.md skills/attach-diagram-to-pr/SKILL.md` and confirm exit `0`. | Ph2 |
| TP-7 | Execute `simplify --prose` on a fixture markdown file containing a deliberate passive-voice/wordiness Vale hit and confirm it fixes the hit and re-runs `scripts/check-prose.sh` to exit `0`. | Ph2 |
| TP-8 | Execute routing and behaviour evals for `simplify`, `split-to-prs`, and `attach-diagram-to-pr` under `AW_GIT_MODE=readonly`. | Ph2 |
| TP-9 | Run `rootCause --linear ENG-123 --investigate-only` against a mocked Linear issue containing a Jam URL and verify the Phase 5 report includes `## Telemetry & Video Evidence` with transcript excerpt and unavailable-MCP disclosure when Grafana is disconnected. | Ph3 |
| TP-10 | Verify `officeHours` under `AW_RESULT_SKILL=officeHours` still emits `"waiting"` and makes zero `AskUserQuestion` calls. | Ph3 |
| TP-11 | Verify interactive `officeHours --linear ENG-456` asks one clickable `AskUserQuestion` per turn, validates the drafted Linear `Spec` against `scripts/check-prose.sh`, and uses `prepare_file_upload` for attached assets. | Ph3 |
| TP-12 | Verify `withInterview` gracefully falls back to numbered Markdown tables when the host lacks `AskUserQuestion`. | Ph3 |
| TP-13 | Run `dotnet test --project tests/Aw.Meta.Tests --filter-trait "Lane=unit"` verifying `AnswerOwnerService` idempotency (same answer logs once, changed answer updates and logs) and `WatchDiff` `OVERLAP` line emission (emitted once per pair, suppressed on unchanged polls). | Ph4 |
| TP-14 | Run `dotnet build -warnaserror` and `dotnet format --verify-no-changes` across `AgenticWorkflow.slnx`. | Ph4 |
| TP-15 | Run `prChampion` behaviour eval confirming Step 4 resolves conflicts and open threads before launching CI fixers and classifies an unrelated infra failure via the flake subagent. | Ph4 |
| TP-16 | Run `shipRelease` dry-run (`AW_GIT_MODE=readonly`) verifying `sindri library validate --pr-body` runs before printing `Would run: gh pr create`. | Ph4 |
| TP-17 | Run `canary` and `landAndDeploy` evals confirming Buildkite MCP precedence, pod-restart delta flagging `DEGRADED`/`UNHEALTHY`, and `--schedule +3h` timer handoff. | Ph4 |
| TP-18 | Run `bash providers/tests/skill-packs.test.sh` and confirm `CORE_SKILLS` equals 18, every skill under `skills/` belongs to exactly one pack, and unlinking an off-pack preserves user-created skills. | Ph5 |
| TP-19 | Run `scripts/check-prose.sh --base main docs/conventions/prompting-playbook.md skills/enhancePrompt/SKILL.md skills/enhancePrompt/discovery-brief.md` and confirm exit `0`. | Ph5 |
| TP-20 | Measure Turn-0 skill-list token count across Claude Code, Codex, Cursor, and Antigravity before vs after PR 5 (`<= 55%` of baseline tokens). | Ph5 |
| TP-21 | Run `enhancePrompt` on a terse 150-character feature request and confirm the saved `$AW_DIR/prompts/<ts>.md` includes all 6 contract lines (`Goal`, `Scope`, `Precedent`, `Constraints`, `Verify`, `Done when`) with a real `file:line` precedent. | Ph5 |
| TP-22 | Performance sweep: every data or interactive surface has a measured time in the real app at or under its budget. A miss passes only when the owner accepts it in writing (a D-number). | Ph6 |
| TP-23 | Bug sweep: every finding is an issue in the repo's tracker, and a merged fix or a written reason closes each one. A second walk of every surface finds nothing new. | Ph7 |
