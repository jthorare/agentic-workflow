# Empirical Friction Collector

`scripts/collect-empirical-friction.mjs` aggregates local friction signals into sanitized JSON clusters with zero LLM tokens.

## Usage

```sh
node scripts/collect-empirical-friction.mjs \
  --repo . \
  --reviews-dir "$AW_DIR/reviews" \
  --state-dir "$AW_STATE_DIR" \
  --sindri-home "$AW_SINDRI_HOME" \
  --days 14 \
  --min-score 3 \
  --json
```

All flags are optional. Defaults: `--repo` uses the working directory, `--state-dir` uses `$AW_STATE_DIR` or `~/.agentic-workflow`, `--sindri-home` uses `$AW_SINDRI_HOME` or `<state-dir>/sindri-app`, `--days` is `14`, and `--min-score` is `3`.

### Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Collection succeeded, including empty or missing inputs (`clusters: []`). |
| `2` | Invalid CLI flag or non-positive `--days` or `--min-score` value. |

## Sources and cross-signal gating

The collector reads four local sources and enforces anchor gating so Wednesday research never duplicates Monday papercut or daily performance cards.

| Source | Input | Role |
| --- | --- | --- |
| Git churn | `git log --format=%H%x00%s --name-only` (no author emails) | Anchor: revert (`+2`) and explicit hotfix (`+1`, matching `hotfix`, `bugfix`, `rollback`, `backout`, or `workaround`) commits grouped by area. |
| Workflow runs | `$AW_SINDRI_HOME/views.db` (`view_workflow_runs`) | Anchor: failed or timed-out runs (`+2`) of the revision that ran last, grouped by workflow slug. |
| Review archive | `$AW_DIR/reviews/*.json` | Corroboration only (`+1` per finding in a git-anchored area). |
| Heavy waits | `$AW_STATE_DIR/locks/heavy-waited.log` (48h window) | Corroboration only (`+1` per matched wait, capped at `+3`, on anchored clusters). |

Review findings and `heavy.sh` waits never open standalone clusters. The collector skips auxiliary review files (`*-deps.json`, `*-duplicates.json`, `*-dispositions.json`, `*-lens-*.json`, `*-result-*.json`, `*-worklist.json`, `*-triage.json`, `*-verifier.json`, `*-meta.json`, `*.pr.json`, `*.plan.json`, `*.post*.json`, `*.response.json`, `*.address-*.json`, `*.threads-all.json`, `*.architecture.json`), malformed JSON files, and symlinks. Unreadable sources degrade to `"skipped"` so other sources still report.

Only the revision of a workflow's last started run counts, because a newer revision may already hold the fix. Test runs and reruns decide this only when the workflow has no other run. Failures of other revisions appear in `evidenceCounts.replacedRevisionFailures` and add nothing to the score. A workflow with no failure on that revision gets no cluster. Each workflow cluster has `lastFailedAt`, so a reader can see when a burst ended.

The heavy-wait count covers the whole repo. It is the same number on every cluster and says nothing about one workflow or area.

## Delivery metrics

`scripts/lib/pr-metrics.mjs` measures three things for the friction collector and for `scripts/perf-sweep-probe.mjs`. Both print them under `delivery`.

| Key | What it counts | Window |
| --- | --- | --- |
| `cycle` | Minutes from opening to merging, per merged pull request | `--days` (friction), 48 hours (perf sweep) |
| `ci` | Runs that failed and then passed on a rerun of the same run, divided by all runs that passed or failed | 48 hours |
| `tokens` | Fresh tokens per merged pull request: input without cache reads, plus output. `cacheReadTokens` is separate | Same as `cycle` |

- A flaky workflow opens a `ci-flake` cluster (`+2` per flaky run). Cycle time and tokens never open a cluster or count as a regression: they have no limit yet.
- Two separate runs on one commit with different results aren't a flake, because the pull request's text or base may have changed between them.
- A launch belongs to the pull request opened from its `LCH-` branch, else to the primary pull request of its card. Work outside Sindri isn't counted: compare `prsWithUsage` with `mergedPrs`.
- Merged pull requests are read in seven searches over equal parts of the window, and the pages of CI runs are read together. `truncated: true` means GitHub's limit of 1,000 rows cut one of these lists, or more than 20 reruns needed a lookup.
- `status` is `skipped` when there is nothing to read (no `github.com` origin, no `gh`, no `ledger.db`) and `failed` when a read broke. The numbers are then `null` and the collector still exits 0.

## WAL-safe SQLite snapshots

Sindri writes `views.db` in SQLite WAL mode. The collector never copies database files directly. Instead, it creates a private temp directory, runs `sqlite3 -init /dev/null -cmd ".timeout 2000" <views.db> ".backup snap.db"`, queries `snap.db` with `PRAGMA query_only = ON`, and removes the temp directory in a `finally` block.

The query reads `json_extract(row_json, '$.status')` and `json_extract(row_json, '$.error')` from `view_workflow_runs`. It discards raw error text and keeps only regex-extracted `SND-[A-Z0-9-]+` and `GRAPH-[A-Z0-9-]+` codes. When `views.db` or `view_workflow_runs` is absent, `workflowSource` is `"skipped"`.

## Sanitization

One shared scrubber runs over text from all four sources before output:

1. Replaces host paths (`$HOME`, `$PWD`, configured directories, and `/Users/<name>` or `/home/<name>` prefixes) with `[path]`.
2. Replaces email patterns with `[email]` and omits git author fields from `git log`.
3. Redacts token patterns (`ghp_`, `github_pat_`, `sk-`, `Bearer `, `AKIA`, `xox*-`) with `[redacted]`.
4. Strips XML tags, angle brackets, and ASCII control characters, then caps summaries at `200` characters.
5. Rejects absolute paths, `..` traversal segments, and symlinked targets from emitted `paths`.
6. Anonymizes `heavy-waited.log` entries to the repository basename only.

## JSON output schema

Stdout contains one JSON object:

```json
{
  "scannedSources": {
    "git": { "status": "ok", "commitsScanned": 12, "revertCommits": 1, "hotfixCommits": 1 },
    "workflow": { "status": "ok", "runsScanned": 8, "failedRuns": 2 },
    "reviews": { "status": "ok", "filesScanned": 3, "findingsScanned": 4 },
    "heavy": { "status": "ok", "repo": "agentic-workflow", "waitsScanned": 4, "matchedWaits": 2, "totalWaitSec": 90 }
  },
  "workflowSource": "ok",
  "windowDays": 14,
  "minScore": 3,
  "clusterCount": 1,
  "topClusterId": "a1b2c3d4e5f6",
  "topTopic": "src/auth reverts and review repeats",
  "topCluster": { "...": "same shape as clusters[0]" },
  "clusters": [
    {
      "clusterId": "a1b2c3d4e5f6",
      "kind": "code-area",
      "area": "src/auth",
      "topic": "src/auth reverts and review repeats",
      "summary": "src/auth: 1 revert, 1 hotfix, 1 review finding, 2 heavy waits repo-wide (90s)",
      "score": 6,
      "signals": ["git", "reviews", "heavy"],
      "paths": ["src/auth/login.ts"],
      "errorCodes": [],
      "evidenceCounts": {
        "gitReverts": 1,
        "gitHotfixes": 1,
        "workflowFailures": 0,
        "reviewFindings": 1,
        "heavyWaits": 2,
        "heavyWaitSec": 90
      }
    }
  ],
  "delivery": {
    "windowHours": 336,
    "cycle": { "status": "ok", "mergedPrs": 40, "truncated": false, "p50Minutes": 83, "p95Minutes": 840, "slowest": [{ "pr": 101, "minutes": 2545 }] },
    "ci": { "status": "ok", "windowHours": 48, "truncated": false, "runs": 200, "failedRuns": 30, "flakyRuns": 2, "flakeRatePercent": 1, "flakyWorkflows": [{ "workflow": "CI", "runs": 100, "flakyRuns": 2, "flakeRatePercent": 2 }] },
    "tokens": { "status": "ok", "mergedPrs": 40, "prsWithUsage": 26, "p50FreshTokens": 1243242, "p95FreshTokens": 10185549, "totalFreshTokens": 90352766, "costliest": [{ "pr": 101, "freshTokens": 13137291, "cacheReadTokens": 70421121, "launches": 1 }] }
  }
}
```

Clusters sort by `score` descending, distinct signal count descending, then `clusterId` ascending, capped at `5`. `clusterId` is a 12-character SHA-256 prefix of the canonical cluster key so repeated runs keep stable IDs for cooldown matching.
