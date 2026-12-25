---
name: canary
description: "Use when a deploy just went out and someone wants to know whether prod is okay: error rate climbing, latency creeping up, odd log lines, or a smoke probe failing after release. Watches those for a window against the pre-deploy numbers and returns HEALTHY, DEGRADED or UNHEALTHY. Not for shipping or deploying itself (shipRelease, landAndDeploy)."
argument-hint: "[release-id] [--duration <sec>] [--schedule +3h] [--setup]"
allowed-tools: Bash, Read, Write, Skill, Agent, AskUserQuestion
---

# Canary — Post-Deploy Monitoring

Watches prod error rate, latency, logs, and custom probes for a configurable window after deploy. Returns a verdict that drives the next-step chain. It never rolls a deploy back on its own: a rollback is the person's call.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). Unless `${AW_PREAMBLE:-on}` is `off`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Under Sindri (`AW_RESULT_SKILL=canary`)

Only when the Result block's gate printed `AW_RESULT_SKILL=canary`. A person's run stays the same. The Step watches one release and reports a verdict. The workflow picks what runs next. These rules win over the steps below:

- **Config (Steps 4 and 4a).** Read `.agentic-workflow/canary.json` in the worktree. When it is missing, read `$AW_DIR/canary.json`. Refuse a tracked file in both places, before you run anything from it. A tracked worktree file is a refusal, not a reason to try the second place:
  ```bash
  . "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
  if [ -e .agentic-workflow/canary.json ]; then d=.agentic-workflow; else d="$AW_DIR"; fi
  if [ ! -e "$d/canary.json" ]; then echo "config: missing"
  elif git -C "$d" ls-files --error-unmatch canary.json >/dev/null 2>&1; then echo "config: refused, $d/canary.json is tracked by git"
  else echo "config: $d/canary.json"; fi
  ```
- **Release (Step 3).** The id must be one folder name, with no `/` and no `..`. An argument that reads `(the text in <file>)` means the value is in that file.
- **Duration (Step 5).** Whole seconds, from 1 to 900. A larger value, from the argument or the config, becomes 900. Say so in `summary`.
- **Loop (Step 7).** Run every iteration in this session, whatever the window. Start no background watcher: a turn that ends before the verdict looks like a stop without a result. Use one bounded shell call per iteration.
- **Blocked probes (Step 8).** The sandbox reaches only the hosts that the repo's profile allows. A URL, log command or MCP probe that gave no value for the whole window is `unavailable`. It makes the run DEGRADED, unless another rule makes it UNHEALTHY. Name it in Triggers and in `summary`.
- **No soak check (Step 10).** Ignore `--schedule`, `soak.after` and any `soak-pending.json`.
- **No other skill (Step 10).** Never invoke `/syncDocs` or `/rootCause`, on any verdict. In `canary.md`, write `not run: the workflow picks the next step` under Recommended next. `--setup` is not available.
- **Questions become `waiting`**, never AskUserQuestion. Ask when the config is missing or refused, when no release folder exists, or when the release or duration is not valid. Leave out `verdict` until there is one. After the answer, check again: an answer never allows a tracked config.

## Overview

Reads `.agentic-workflow/canary.json` for monitoring URLs, MCP queries and probes. A background subagent runs the minute-by-minute checks for `duration` seconds (default 900 = 15 min). Computes a verdict: HEALTHY, DEGRADED, or UNHEALTHY. Writes a timeline to `releases/<release-id>/canary.md`. On HEALTHY, auto-chains `/syncDocs`. On DEGRADED, warns and stops. On UNHEALTHY, alerts and suggests `/rootCause` — does NOT auto-chain (human decides next step).

## Inputs

- Release ID (positional arg). If omitted, auto-discover latest:
  ```bash
  . "${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"
  ls -1d "$AW_DIR"/releases/*/ | sort -r | head -1
  ```
- `--duration <sec>` (optional). Overrides `canary.duration` from config.
- `--schedule +<n>h` or `+<n>m` (optional, off by default). After the main window ends HEALTHY, run one more soak check after that delay (see the soak bullet in Step 10). A `soak.after` key in `canary.json` does the same. Neither is automatic: with no flag and no key there is no soak check.
- `--setup` flag: run interactive wizard to write `.agentic-workflow/canary.json`, then exit.
- `--skip-docs` flag (optional). When set, the `/syncDocs` auto-chain on HEALTHY verdict is suppressed. The flag also propagates from `/shipRelease` → `/landAndDeploy` → `/canary`, so passing `--skip-docs` to any upstream skill carries through to canary's chain decision.
- Config file: `.agentic-workflow/canary.json` in project root.

## Config schema (`.agentic-workflow/canary.json`)

```json
{
  "duration": 900,
  "errorRateUrl": "https://example.com/metrics/error-rate",
  "latencyUrl": "https://example.com/metrics/latency",
  "logSource": "kubectl logs deploy/api --since=60s",
  "logAnomalyPatterns": ["FATAL", "OOMKilled", "panic:"],
  "customProbes": [
    { "name": "checkout-flow", "command": "npm run smoke:checkout", "critical": true }
  ],
  "mcpProbes": [
    { "name": "api-5xx", "kind": "errorRate", "tool": "grafana/query_prometheus",
      "args": { "datasourceUid": "prom-main", "queryType": "instant",
                "expr": "100 * sum(rate(http_requests_total{job=\"api\",code=~\"5..\"}[1m])) / sum(rate(http_requests_total{job=\"api\"}[1m]))" } },
    { "name": "api-p95", "kind": "p95", "tool": "grafana/query_prometheus",
      "args": { "datasourceUid": "prom-main", "queryType": "instant",
                "expr": "1000 * histogram_quantile(0.95, sum by (le) (rate(http_request_duration_seconds_bucket{job=\"api\"}[1m])))" } },
    { "name": "api-panics", "kind": "logs", "tool": "grafana/query_loki_logs",
      "args": { "datasourceUid": "loki-main", "logql": "{app=\"api\"} |~ \"panic|FATAL\"", "limit": 50 } }
  ],
  "buildkite": { "org": "acme", "pipeline": "api-deploy" },
  "kubernetes": { "namespace": "api", "restartDegradedDelta": 1, "restartUnhealthyDelta": 3 },
  "soak": { "after": "+3h" },
  "thresholds": {
    "errorRateDegradedMultiplier": 2,
    "errorRateUnhealthyMultiplier": 5,
    "latencyDegradedMultiplier": 2
  }
}
```

- `duration` — monitoring window in seconds.
- `errorRateUrl` — endpoint returning current error rate (numeric JSON or plain number).
- `latencyUrl` — endpoint returning `{p50,p95,p99}` in ms.
- `logSource` — shell command that prints recent log lines (last 60s).
- `logAnomalyPatterns` — substrings/regexes that mark a critical log anomaly.
- `customProbes[]` — extra checks. `critical:true` failures bump verdict to UNHEALTHY.
- `mcpProbes[]` — optional. Each entry calls one MCP tool per probe minute (`mcp: <server>/<tool>`, mapped per `_shared/capabilities.md`) with `args` as written. Without the key, canary behaves as before. Fields:
  - `name` — the label in the timeline.
  - `tool` — `grafana/query_prometheus` or `grafana/query_loki_logs` (the Grafana MCP server), or another MCP tool that returns a number or log lines.
  - `kind` — what the answer feeds: `errorRate` (a percentage, read in place of `errorRateUrl`), `p95` (milliseconds, read in place of `latencyUrl`'s p95) or `logs` (every returned line counts as one log anomaly, read alongside `logSource`).
  - `args` — the tool's arguments, passed unchanged.
  - When both a URL and an `mcpProbes` entry give the same metric, the URL wins and the timeline notes the MCP value beside it.
  - An MCP server that is not connected in this session marks its probes `unavailable` in every row and in Triggers. It never counts as a pass.
- `buildkite` — optional. The deploy pipeline. When a Buildkite MCP server is connected, read the deploy build for the release's merge commit once at the start (`mcp: buildkite/buildkite_list_builds`, then `buildkite_get_build`). A build in state `failed`, `canceled` or `blocked` marks the run DEGRADED and goes in Triggers (`deploy build <state>`). A `scheduled` or `running` build is noted and is not a trigger. A server that is not connected skips the check and says so; it never counts as a pass.
- `kubernetes` — optional. Pod restart delta. Record the restart count of every pod in `namespace` before the window (`mcp: kubernetes/pods_list_in_namespace`, or `kubectl get pods -n <namespace>` when no MCP server is there). Read it again each probe minute. A rise of `restartDegradedDelta` (default 1) or more over the baseline is DEGRADED. A rise of `restartUnhealthyDelta` (default 3) or more, or a pod that was healthy at baseline and now shows `OOMKilled` or `CrashLoopBackOff`, is UNHEALTHY. A pod already failing at baseline counts only by its restart delta. Read-only: never delete, restart or scale a pod.
- `soak` — optional. `after` is the delay for the soak check (`--schedule` overrides it).
- `thresholds` — multipliers vs pre-deploy baseline. Captured from first probe minute.

## --setup Wizard

When invoked with `--setup`, **Ask the user** (one question per call):

1. Monitoring duration in seconds (default 900)
2. Error rate URL
3. Latency URL
4. Log source command (default `kubectl logs deploy/api --since=60s`; can be empty)
5. Log anomaly patterns (comma-separated; common defaults: `FATAL,OOMKilled,panic:`)
6. Custom probe name + command + critical? (loop until user says done)
7. Deploy build and pods (optional): the Buildkite org and pipeline, the Kubernetes namespace, and whether to set `soak.after`
8. MCP probes (optional): for each, the name, the MCP tool, the kind (`errorRate`, `p95`, `logs`) and the query (loop until user says done)

Write `.agentic-workflow/canary.json`. Exit without monitoring.

## Steps (normal mode)

1. If `--setup`: run wizard and exit.

2. Resolve `$REPO_SLUG` via the shared toolkit path (shell state does not persist between shell calls — re-source in every bash block that uses it):
   ```bash
   SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
   source "$SHARED_DIR/repo-slug.sh"
   ```

3. Resolve release-id (arg or latest `releases/<ISO-date>-<short-sha>/` dir from the discovery command above).

4. Load `.agentic-workflow/canary.json`. If missing, suggest `--setup` and exit.

4a. **Refuse if config is checked into git.** Run `git ls-files --error-unmatch .agentic-workflow/canary.json 2>/dev/null` — if this returns 0 (file is tracked), error out with "canary.json is committed to the repo; remove it and run `/canary --setup` to write a local-only copy. The skill executes shell commands from this file and a tracked copy is a foot-gun." Recommend adding `.agentic-workflow/canary.json` to `.gitignore`.

5. Determine duration (`--duration` arg > config `duration` > default 900).

6. Resolve baseline values (**pre-deploy first**):
   - Read `releases/<release-id>/baseline.json` (persisted by `/landAndDeploy` **before** it deployed) → `baseline.error_rate`, `baseline.p95`, `baseline.log_anomaly_count`. When it has `"late": true` (a `ci-deploy` repo where the PR was already merged), print: "baseline was sampled after the merge; the new build may already be in it."
   - **Fallback:** if the file is missing (standalone deploy, older landAndDeploy), use the first probe minute's values and print a warning: "no pre-deploy baseline found — using post-deploy first-minute values; a regression introduced by this deploy may be masked."

7. Probe loop — every 60 s for `ceil(duration / 60)` iterations (so the final tail is probed even when duration isn't a multiple of 60). One iteration:
   - Fetch `errorRateUrl` → current error rate (or the `errorRate` MCP probe when no URL is set)
   - Fetch `latencyUrl` → current p50/p95/p99 (or the `p95` MCP probe when no URL is set)
   - If `logSource` set: run it; check stdout against `logAnomalyPatterns`. Record any matches.
   - For each `mcpProbes[]` entry: call its tool with its `args`; record the value, the line count, or `unavailable`.
   - If `kubernetes` is set: read the pod restart counts and record the delta against the pre-window counts.
   - For each `customProbes[]`: run the command; record exit code + duration.
   - Append the row as one JSON line to `$AW_DIR/releases/<release-id>/canary-timeline.jsonl`.

   **Who runs the loop.** A window over 120 s runs in a background subagent (the watcher), so the main session never fills with probe turns:
   1. **Spawn a subagent** (tier: default) in the background with the config path, the baseline values, the duration, the timeline path, the Step 8 rules and the Step 9 template. What stays in the main session and what goes to the watcher follows `_shared/thin-orchestrator.md`. Per `_shared/parallel-dispatch.md` rule 5, it reports once, in its last message.
   2. The watcher runs the iterations, computes the verdict (Step 8) and writes `canary.md` (Step 9).
   3. It answers in the shape from `_shared/thin-orchestrator.md` "The subagent's answer", and nothing else: `verdict: HEALTHY | DEGRADED | UNHEALTHY`, `artifact:` the absolute `canary.md` path, and up to 5 tripped threshold or anomaly lines (none when HEALTHY).
   4. The watcher only reads and probes. It never rolls back, re-deploys, edits the config or invokes another skill.
   5. The main session reads that return, then goes to Step 10. It opens `canary.md` only to quote a trigger.

   A window of 120 s or less, or a host with no subagent tool, runs the loop in the main session. There, use **Wait, then run again** from `_shared/capabilities.md` between iterations: one bounded shell call per iteration, never a tool call per probe.

8. Compute verdict after the loop:
   - **UNHEALTHY** if ANY of:
     - A `critical:true` custom probe failed at any point
     - Error rate exceeded `baseline.error_rate * errorRateUnhealthyMultiplier` for ≥2 consecutive minutes
     - Pod restarts rose by `restartUnhealthyDelta` or more, or a pod that was healthy at baseline shows `OOMKilled` or `CrashLoopBackOff`
     - Log anomalies exceeded the **rate threshold**: pattern matches in ≥2 distinct minutes, or ≥3 matches within a single minute, above `baseline.log_anomaly_count` (a single isolated match is NOT UNHEALTHY — noisy prod logs must not flip the verdict on one line)
   - **DEGRADED** if ANY of (and not UNHEALTHY):
     - A non-critical custom probe failed
     - Pod restarts rose by `restartDegradedDelta` or more
     - The Buildkite deploy build for the merge commit is `failed`, `canceled` or `blocked`
     - Error rate exceeded `baseline.error_rate * errorRateDegradedMultiplier`
     - p95 latency exceeded `baseline.p95 * latencyDegradedMultiplier`
     - Exactly one isolated log anomaly match occurred
     - An MCP probe stayed `unavailable` for the whole window (the metric was never checked)
   - **HEALTHY** otherwise.

9. Write `$AW_DIR/releases/<release-id>/canary.md`:
   ```markdown
   # Canary — <release-id>

   **Started:** <ISO date>
   **Duration:** <sec>s
   **Verdict:** HEALTHY | DEGRADED | UNHEALTHY

   ## Baseline
   - Error rate: <baseline>
   - Latency p95: <baseline> ms

   ## Timeline
   | Minute | Error rate | p50 | p95 | p99 | Log anomalies | MCP probes | Probes |
   |---|---|---|---|---|---|---|---|
   | 1 | … | … | … | … | none | api-5xx 0.3, api-panics 0 | all pass |
   <…>

   ## Triggers
   - <reason verdict was DEGRADED/UNHEALTHY, or "no triggers" if HEALTHY>

   ## Recommended next
   - HEALTHY → /syncDocs (auto-chained)
   - DEGRADED → review timeline, decide whether to roll back
   - UNHEALTHY → /rootCause
   ```

10. Branch on verdict:
    - **Soak check (only with `--schedule` or `soak.after`, and only when the main window ended HEALTHY).** Do it before the HEALTHY bullet, and chain nothing until it ends. Write `releases/<release-id>/soak-pending.json` (due time, config path), then use **Wait, then run again** for the delay. A delay over the capability's 8-hour cap is not run: say so in `canary.md` and go on to the HEALTHY bullet without a soak. A fresh `/canary <release-id>` run that finds `soak-pending.json` past due runs the soak check first. When it fires, run one probe iteration (Step 7) against the same baseline and write `releases/<release-id>/soak.md`, then append a `## Soak` section with its verdict to `canary.md`. The final verdict is the worse of the two. A soak DEGRADED or UNHEALTHY takes that bullet below, and `syncDocs` does not run. The soak check never rolls back.
    - **HEALTHY:** if `--skip-docs` was passed (directly or propagated from shipRelease/landAndDeploy), print "skipping /syncDocs auto-chain (--skip-docs)" and exit. Otherwise **Invoke skill `syncDocs`**, passing the release-id and `--since <merge-sha>` (from `deploy.md`) so docs-sync scopes to exactly this release.
    - **DEGRADED:** print warning to stdout. Do NOT auto-chain and do NOT roll back; name the rollback path for the person to run.
    - **UNHEALTHY:** print alert and suggest `/rootCause`, passing **structured incident context** (rootCause's production-incident entry point) instead of a bare suggestion:
      ```json
      { "merge_sha": "<full-sha>", "release_id": "<release-id>",
        "symptom": "<which trigger fired: probe name / error-rate multiplier / anomaly pattern>",
        "logs_excerpt": "<the matching log lines and the timeline rows around the trigger>" }
      ```
      Do NOT auto-chain.

## Outputs

- `$AW_DIR/releases/<release-id>/canary.md` — globbed by `/weeklyRetro` for release-health trends
- `$AW_DIR/releases/<release-id>/canary-timeline.jsonl` — one JSON row per probe minute (the watcher's working file)
- `.agentic-workflow/canary.json` (only on `--setup`)

## Git mode

`AW_GIT_MODE` is `${AW_GIT_MODE:-full}`.

- `full`: do everything this skill describes.
- `readonly`: work in the current directory. Make no branch, worktree, commit, push, PR, PR comment or review, and change no remote ref. Do the file edits and local checks the skill describes, and print each git or gh command you would have run under a `Would run:` heading.

## Next steps

- `/syncDocs` — auto-chained on HEALTHY
- `/rootCause` — recommended on UNHEALTHY
- Manual rollback (`gh pr revert` or repo-specific path) — recommended on DEGRADED if rolling forward isn't viable

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write the result file with the Write tool, and every other file the run writes, first; then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`. The file path is `$AW_DIR/results/canary-<timestamp>.json` (timestamp `date +%Y%m%d-%H%M%S`, no `mkdir` chain in front), except when the gate printed `AW_RESULT_SKILL=canary`: then the path is the `AW_RESULT_FILE` it printed, and the file carries the same keys as the block below, nothing dropped. In that mode a question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), with the rest of the result as it stands; print it, end the turn, and never call AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys: `skill` (`canary`), `artifacts` (absolute paths: `$AW_DIR/releases/<release-id>/canary.md`), `summary` (one line),
plus `verdict` (`HEALTHY | DEGRADED | UNHEALTHY`, the canary verdict); `release_id` (the release id).

```aw-result
{
  "skill": "canary",
  "verdict": "DEGRADED",
  "release_id": "2026-10-09-a1b2c3d",
  "artifacts": ["/home/u/.agentic-workflow/acme-api/releases/2026-10-09-a1b2c3d/canary.md"],
  "summary": "DEGRADED after 900 s: p95 latency reached 2.4 times the baseline."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
