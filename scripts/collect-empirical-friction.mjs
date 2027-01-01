#!/usr/bin/env node
// scripts/collect-empirical-friction.mjs — zero-dependency Node 20+ CLI that mines four local
// empirical friction sources with 0 LLM tokens:
//   1. git log (--format=%H%x00%s --name-only, no author emails) revert/hotfix churn
//   2. $AW_SINDRI_HOME/views.db view_workflow_runs via WAL-safe `sqlite3 .backup`
//      (structured error codes regex-extracted from json_extract(row_json, '$.error'))
//   3. $AW_DIR/reviews/*.json (strictly correlated with source 1 or 2; never standalone)
//   4. $AW_STATE_DIR/locks/heavy-waited.log 48h queue waits (strictly correlated with 1 or 2)
//
// It also reports pull request cycle time, CI flake rate and token burn per merged pull request under "delivery"
// (scripts/lib/pr-metrics.mjs, through `gh` and ledger.db). A workflow with flaky CI runs opens a cluster of its own.
//
// Usage:
//   node scripts/collect-empirical-friction.mjs [--repo DIR] [--reviews-dir DIR]
//     [--state-dir DIR] [--sindri-home DIR] [--days 14] [--min-score 3] [--json]
// Exit codes: 0 ok (including empty inputs), 2 usage error.

import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  MAX_TEXT_LEN,
  RUN_ORIGIN_COLUMNS,
  areaOfPath,
  buildScrubber,
  currentRevisions,
  deriveRepoBasename,
  deriveRepoSlug,
  extractErrorCodes,
  isFailedRun,
  isSymlinkOrUnreadable,
  normalizeRepoPath,
  parsePositiveInt,
  readReviews,
  shaPrefix,
  withSqliteSnapshot,
  workflowSlugOf,
} from "./lib/local-signals.mjs";

import { collectPrMetrics } from "./lib/pr-metrics.mjs";

const DEFAULT_DAYS = 14;
const DEFAULT_MIN_SCORE = 3;
const HEAVY_WINDOW_SEC = 48 * 3600;
const MAX_CLUSTERS = 5;
const MAX_TOPIC_LEN = 120;
const MAX_PATHS_PER_CLUSTER = 10;

const USAGE = [
  "usage: node scripts/collect-empirical-friction.mjs [options]",
  "  --repo DIR          target git repository (default: cwd)",
  "  --reviews-dir DIR   directory of /review JSON files (default: $AW_DIR/reviews or <state>/<slug>/reviews)",
  "  --state-dir DIR     agentic-workflow state dir (default: $AW_STATE_DIR or ~/.agentic-workflow)",
  "  --sindri-home DIR   Sindri home containing views.db (default: $AW_SINDRI_HOME or <state>/sindri-app)",
  "  --days N            lookback window in days (default: 14)",
  "  --min-score N       minimum cluster score to emit (default: 3)",
  "  --json              emit one JSON object on stdout",
  "  -h, --help          show this help",
].join("\n");

const REVERT_RE = /\brevert\b/i;
const HOTFIX_RE = /^(?:hotfix|bugfix)(?:\([^)]*\))?!?:\s|\b(?:hotfix|rollback|backout|workaround)\b/i;

function parseArgs(argv) {
  const opts = {
    repo: process.cwd(),
    reviewsDir: null,
    stateDir: process.env.AW_STATE_DIR || path.join(os.homedir(), ".agentic-workflow"),
    sindriHome: null,
    days: DEFAULT_DAYS,
    minScore: DEFAULT_MIN_SCORE,
    json: true,
    help: false,
  };

  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    const next = () => {
      if (i + 1 >= argv.length || !argv[i + 1]) {
        throw new Error(`${arg} requires a value`);
      }
      return argv[++i];
    };

    if (arg === "-h" || arg === "--help") opts.help = true;
    else if (arg === "--json") opts.json = true;
    else if (arg === "--repo") opts.repo = next();
    else if (arg === "--reviews-dir") opts.reviewsDir = next();
    else if (arg === "--state-dir") opts.stateDir = next();
    else if (arg === "--sindri-home") opts.sindriHome = next();
    else if (arg === "--days") opts.days = parsePositiveInt(next(), "--days");
    else if (arg === "--min-score") opts.minScore = parsePositiveInt(next(), "--min-score");
    else throw new Error(`unknown argument: ${arg}`);
  }

  opts.repo = path.resolve(opts.repo);
  opts.stateDir = path.resolve(opts.stateDir);
  opts.sindriHome = path.resolve(
    opts.sindriHome || process.env.AW_SINDRI_HOME || path.join(opts.stateDir, "sindri-app"),
  );
  if (opts.reviewsDir) {
    opts.reviewsDir = path.resolve(opts.reviewsDir);
  }
  return opts;
}

function collectGitSignals(repoDir, days, nowMs, scrubText) {
  const meta = { status: "skipped", commitsScanned: 0, revertCommits: 0, hotfixCommits: 0 };
  const areas = new Map();

  if (!fs.existsSync(repoDir) || isSymlinkOrUnreadable(repoDir)) {
    return { meta, areas };
  }

  const cutoffIso = new Date(nowMs - days * 86400 * 1000).toISOString();
  let stdout = "";
  try {
    stdout = execFileSync(
      "git",
      ["-C", repoDir, "log", `--since=${cutoffIso}`, "--no-merges", "--format=%H%x00%s", "--name-only"],
      { encoding: "utf8", maxBuffer: 16 * 1024 * 1024, stdio: ["ignore", "pipe", "ignore"] },
    );
  } catch {
    return { meta, areas };
  }

  meta.status = "ok";
  const commits = [];
  let current = null;

  for (const line of stdout.split("\n")) {
    const headerMatch = /^([0-9a-f]{40})\0(.*)$/.exec(line);
    if (headerMatch) {
      if (current) commits.push(current);
      current = { hash: headerMatch[1], subject: headerMatch[2], files: [] };
      continue;
    }
    const trimmed = line.trim();
    if (current && trimmed) {
      current.files.push(trimmed);
    }
  }
  if (current) commits.push(current);

  meta.commitsScanned = commits.length;

  for (const commit of commits) {
    const isRevert = REVERT_RE.test(commit.subject);
    const isHotfix = !isRevert && HOTFIX_RE.test(commit.subject);
    if (!isRevert && !isHotfix) continue;

    if (isRevert) meta.revertCommits += 1;
    else meta.hotfixCommits += 1;

    const cleanSubject = scrubText(commit.subject);
    const validPaths = [];
    for (const f of commit.files) {
      const clean = normalizeRepoPath(f, repoDir);
      if (clean) validPaths.push(clean);
    }

    const touchedAreas = new Set(validPaths.length > 0 ? validPaths.map(areaOfPath) : ["(root)"]);
    for (const area of touchedAreas) {
      let bucket = areas.get(area);
      if (!bucket) {
        bucket = { area, reverts: 0, hotfixes: 0, paths: new Set(), samples: [] };
        areas.set(area, bucket);
      }
      if (isRevert) bucket.reverts += 1;
      else bucket.hotfixes += 1;

      for (const p of validPaths) {
        if (areaOfPath(p) === area) bucket.paths.add(p);
      }
      if (cleanSubject && bucket.samples.length < 3 && !bucket.samples.includes(cleanSubject)) {
        bucket.samples.push(cleanSubject);
      }
    }
  }

  return { meta, areas };
}

function collectWorkflowSignals(sindriHome, days, nowMs, scrubText) {
  const meta = { status: "skipped", runsScanned: 0, failedRuns: 0 };
  const failures = new Map();

  const viewsDbPath = path.join(sindriHome, "views.db");
  try {
    const stat = fs.lstatSync(viewsDbPath);
    if (!stat.isFile() || stat.isSymbolicLink()) {
      return { meta, failures };
    }
  } catch {
    return { meta, failures };
  }

  try {
    const rows = withSqliteSnapshot(viewsDbPath, (query) => {
      if (query("SELECT name FROM sqlite_master WHERE type='table' AND name='view_workflow_runs';").length === 0) {
        return null;
      }
      return query(
        [
          "SELECT",
          "  key,",
          "  json_extract(row_json, '$.workflowId') AS workflowId,",
          "  json_extract(row_json, '$.revision') AS revision,",
          `  ${RUN_ORIGIN_COLUMNS},`,
          "  json_extract(row_json, '$.status') AS status,",
          "  json_extract(row_json, '$.error') AS error,",
          "  json_extract(row_json, '$.startedAt') AS startedAt,",
          "  json_extract(row_json, '$.endedAt') AS endedAt,",
          "  json_extract(row_json, '$.lastNodeId') AS lastNodeId",
          "FROM view_workflow_runs;",
        ].join(" "),
      );
    });
    if (rows === null) return { meta, failures };
    meta.status = "ok";
    const cutoffMs = nowMs - days * 86400 * 1000;
    const current = currentRevisions(rows, scrubText);

    for (const row of rows) {
      const tsStr = row.endedAt || row.startedAt;
      const atMs = typeof tsStr === "string" ? Date.parse(tsStr) : Number.NaN;
      if (atMs < cutoffMs) continue;

      meta.runsScanned += 1;
      const status = String(row.status || "").toLowerCase();
      const rawError = typeof row.error === "string" ? row.error : "";
      if (!isFailedRun(status, rawError)) continue;
      meta.failedRuns += 1;

      // Never retain raw error bodies; scrub secrets first, then keep only structured codes.
      const codes = extractErrorCodes(scrubText(rawError, 4096));
      const workflowSlug = workflowSlugOf(row.key, row.workflowId, scrubText);
      const lastNode = row.lastNodeId ? scrubText(String(row.lastNodeId), 60) : "";

      const groupKey = workflowSlug;
      let bucket = failures.get(groupKey);
      if (!bucket) {
        bucket = {
          workflowSlug,
          errorCodes: new Set(),
          statuses: new Set(),
          nodes: new Set(),
          count: 0,
          replacedCount: 0,
          lastFailedMs: 0,
        };
        failures.set(groupKey, bucket);
      }
      // A failure of a replaced revision may already be fixed by the revision that runs now, so it never scores.
      if (row.revision !== current.get(workflowSlug).revision) {
        bucket.replacedCount += 1;
        continue;
      }
      if (atMs > bucket.lastFailedMs) bucket.lastFailedMs = atMs;
      bucket.count += 1;
      bucket.statuses.add(status);
      for (const c of codes) bucket.errorCodes.add(c);
      if (lastNode) bucket.nodes.add(lastNode);
    }
  } catch {
    // Missing sqlite3 binary, unreadable DB, bad TMPDIR, or schema mismatch: skip safely.
    meta.status = "skipped";
    failures.clear();
  }

  return { meta, failures };
}

function collectReviewSignals(reviewsDir, repoDir, days, nowMs, scrubText) {
  const meta = { status: "skipped", filesScanned: 0, findingsScanned: 0 };
  const byArea = new Map();

  const docs = readReviews(reviewsDir, nowMs - days * 86400 * 1000);
  if (docs === null) return { meta, byArea };
  meta.status = "ok";

  for (const { doc } of docs) {
    meta.filesScanned += 1;

    for (const reviewer of doc.reviewers) {
      if (!reviewer || !Array.isArray(reviewer.issues)) continue;
      for (const issue of reviewer.issues) {
        if (!issue || typeof issue !== "object") continue;
        const cleanPath = normalizeRepoPath(issue.path, repoDir);
        if (!cleanPath) continue;

        const cleanSummary = scrubText(issue.summary || "");
        const area = areaOfPath(cleanPath);
        meta.findingsScanned += 1;

        let bucket = byArea.get(area);
        if (!bucket) {
          bucket = { area, count: 0, paths: new Set(), samples: [] };
          byArea.set(area, bucket);
        }
        bucket.count += 1;
        bucket.paths.add(cleanPath);
        if (cleanSummary && bucket.samples.length < 3 && !bucket.samples.includes(cleanSummary)) {
          bucket.samples.push(cleanSummary);
        }
      }
    }
  }

  return { meta, byArea };
}

function collectHeavySignals(stateDir, repoDir, repoBasename, nowMs, scrubText) {
  const safeRepo = scrubText(repoBasename, 80);
  const meta = { status: "skipped", repo: safeRepo, waitsScanned: 0, matchedWaits: 0, totalWaitSec: 0 };
  const logPath = path.join(stateDir, "locks", "heavy-waited.log");

  try {
    const stat = fs.lstatSync(logPath);
    if (!stat.isFile() || stat.isSymbolicLink()) return { meta, repoBasename: safeRepo };
  } catch {
    return { meta, repoBasename: safeRepo };
  }

  let content = "";
  try {
    content = fs.readFileSync(logPath, "utf8");
  } catch {
    return { meta, repoBasename: safeRepo };
  }

  meta.status = "ok";
  const nowSec = Math.floor(nowMs / 1000);
  const cutoffSec = nowSec - HEAVY_WINDOW_SEC;
  const resolvedRepo = path.resolve(repoDir);

  for (const rawLine of content.split("\n")) {
    const line = rawLine.trim();
    if (!line) continue;
    const m = /^(\d+)\s+(\d+)\s+([^\t]+)/.exec(line);
    if (!m) continue;

    const since = Number.parseInt(m[1], 10);
    const until = Number.parseInt(m[2], 10);
    const cwdRaw = m[3].trim();
    if (!Number.isSafeInteger(since) || !Number.isSafeInteger(until) || until < since) continue;
    if (until < cutoffSec) continue;

    meta.waitsScanned += 1;
    const lineBase = path.basename(cwdRaw.replace(/\/+$/, ""));
    const matchesRepo =
      lineBase === repoBasename ||
      path.resolve(cwdRaw) === resolvedRepo ||
      cwdRaw.includes(`/${repoBasename}/`);

    if (!matchesRepo) continue;
    meta.matchedWaits += 1;
    meta.totalWaitSec += until - since;
  }

  return { meta, repoBasename: safeRepo };
}

function buildClusters(gitAreas, workflowFailures, reviewByArea, heavyMeta, minScore, scrubText, ci) {
  const clusters = [];
  const heavyCount = heavyMeta.matchedWaits;
  const heavyWaitSec = heavyMeta.totalWaitSec;
  const heavyScoreBoost = Math.min(heavyCount, 3);

  // 1. Code-area clusters anchored by git reverts/hotfixes (strictly required anchor).
  for (const [area, gitBucket] of gitAreas.entries()) {
    const reviewBucket = reviewByArea.get(area) || null;
    const reviewCount = reviewBucket ? reviewBucket.count : 0;

    // Cross-signal gating: review findings and heavy waits only enrich an anchored git cluster.
    const score =
      gitBucket.reverts * 2 +
      gitBucket.hotfixes * 1 +
      reviewCount * 1 +
      heavyScoreBoost;

    if (score < minScore) continue;

    const signals = ["git"];
    if (reviewCount > 0) signals.push("reviews");
    if (heavyCount > 0) signals.push("heavy");

    const pathSet = new Set([...gitBucket.paths, ...(reviewBucket ? reviewBucket.paths : [])]);
    const paths = [...pathSet].sort().slice(0, MAX_PATHS_PER_CLUSTER);

    const parts = [];
    if (gitBucket.reverts > 0) parts.push(`${gitBucket.reverts} revert${gitBucket.reverts === 1 ? "" : "s"}`);
    if (gitBucket.hotfixes > 0) parts.push(`${gitBucket.hotfixes} hotfix${gitBucket.hotfixes === 1 ? "" : "es"}`);
    if (reviewCount > 0) parts.push(`${reviewCount} review finding${reviewCount === 1 ? "" : "s"}`);
    if (heavyCount > 0) parts.push(`${heavyCount} heavy wait${heavyCount === 1 ? "" : "s"} repo-wide (${heavyWaitSec}s)`);

    const samples = [];
    if (gitBucket.samples[0]) samples.push(gitBucket.samples[0]);
    if (reviewBucket && reviewBucket.samples[0]) samples.push(reviewBucket.samples[0]);
    const rawSummary =
      samples.length > 0
        ? `${area}: ${parts.join(", ")}; ${samples.join(" | ")}`
        : `${area}: ${parts.join(", ")}`;

    const topicKind =
      reviewCount > 0
        ? gitBucket.reverts > 0
          ? "reverts and review repeats"
          : "hotfixes and review repeats"
        : gitBucket.reverts > 0
          ? "git revert churn"
          : "hotfix churn";
    const topic = scrubText(`${area} ${topicKind}`, MAX_TOPIC_LEN);

    clusters.push({
      clusterId: shaPrefix(`code-area:${area}`),
      kind: "code-area",
      area,
      topic,
      summary: scrubText(rawSummary, MAX_TEXT_LEN),
      score,
      signals,
      paths,
      errorCodes: [],
      evidenceCounts: {
        gitReverts: gitBucket.reverts,
        gitHotfixes: gitBucket.hotfixes,
        workflowFailures: 0,
        reviewFindings: reviewCount,
        heavyWaits: heavyCount,
        heavyWaitSec,
      },
    });
  }

  // 2. Workflow-failure clusters anchored by view_workflow_runs failures/timeouts.
  for (const wfBucket of workflowFailures.values()) {
    if (wfBucket.count === 0) continue;
    const score = wfBucket.count * 2 + heavyScoreBoost;
    if (score < minScore) continue;

    const signals = ["workflow"];
    if (heavyCount > 0) signals.push("heavy");

    const errorCodes = [...wfBucket.errorCodes].sort();
    const fallbackCode = [...wfBucket.statuses].some((s) => s.includes("time")) ? "TIMEOUT" : "UNSPECIFIED";
    const codeLabel = errorCodes.length > 0 ? errorCodes.join(", ") : fallbackCode;
    const parts = [`${wfBucket.count} failed run${wfBucket.count === 1 ? "" : "s"} (${codeLabel})`];
    const lastFailedAt = wfBucket.lastFailedMs > 0 ? `${new Date(wfBucket.lastFailedMs).toISOString().slice(0, 19)}Z` : null;
    if (lastFailedAt) parts.push(`last ${lastFailedAt.slice(0, 10)}`);
    if (wfBucket.nodes.size > 0) parts.push(`nodes: ${[...wfBucket.nodes].sort().slice(0, 3).join(", ")}`);

    const topic = scrubText(`workflow ${wfBucket.workflowSlug} failures`, MAX_TOPIC_LEN);

    clusters.push({
      clusterId: shaPrefix(`workflow-failure:${wfBucket.workflowSlug}`),
      kind: "workflow-failure",
      area: `workflow:${wfBucket.workflowSlug}`,
      topic,
      summary: scrubText(`${wfBucket.workflowSlug}: ${parts.join("; ")}`, MAX_TEXT_LEN),
      score,
      signals,
      paths: [],
      errorCodes,
      lastFailedAt,
      evidenceCounts: {
        gitReverts: 0,
        gitHotfixes: 0,
        workflowFailures: wfBucket.count,
        replacedRevisionFailures: wfBucket.replacedCount,
        reviewFindings: 0,
        heavyWaits: heavyCount,
        heavyWaitSec,
      },
    });
  }

  // 3. CI workflows where a rerun of a failed run passed. Scored like a failed workflow run.
  for (const flaky of ci.flakyWorkflows) {
    const score = flaky.flakyRuns * 2;
    if (score < minScore) continue;

    const name = scrubText(flaky.workflow, 60);
    clusters.push({
      clusterId: shaPrefix(`ci-flake:${name}`),
      kind: "ci-flake",
      area: `ci:${name}`,
      topic: scrubText(`CI workflow ${name} flakes`, MAX_TOPIC_LEN),
      summary: scrubText(
        `${name}: ${flaky.flakyRuns} of ${flaky.runs} runs failed, then passed on a rerun (${flaky.flakeRatePercent}%, last ${ci.windowHours}h)`,
      ),
      score,
      signals: ["ci"],
      paths: [],
      errorCodes: [],
      evidenceCounts: {
        gitReverts: 0,
        gitHotfixes: 0,
        workflowFailures: 0,
        reviewFindings: 0,
        heavyWaits: 0,
        heavyWaitSec: 0,
        ciFlakes: flaky.flakyRuns,
      },
    });
  }

  clusters.sort((a, b) => {
    if (b.score !== a.score) return b.score - a.score;
    if (b.signals.length !== a.signals.length) return b.signals.length - a.signals.length;
    return a.clusterId.localeCompare(b.clusterId);
  });

  return clusters.slice(0, MAX_CLUSTERS);
}

async function main() {
  let opts;
  try {
    opts = parseArgs(process.argv.slice(2));
  } catch (err) {
    process.stderr.write(`collect-empirical-friction: ${err.message}\n${USAGE}\n`);
    process.exit(2);
  }

  if (opts.help) {
    process.stdout.write(`${USAGE}\n`);
    process.exit(0);
  }

  const repoSlug = deriveRepoSlug(opts.repo);
  const repoBasename = deriveRepoBasename(opts.repo);
  if (!opts.reviewsDir) {
    const baseAwDir = process.env.AW_DIR || path.join(opts.stateDir, repoSlug);
    opts.reviewsDir = path.join(baseAwDir, "reviews");
  }

  const nowMs = Date.now();
  const scrubText = buildScrubber(opts);

  const gitRes = collectGitSignals(opts.repo, opts.days, nowMs, scrubText);
  const workflowRes = collectWorkflowSignals(opts.sindriHome, opts.days, nowMs, scrubText);
  const reviewRes = collectReviewSignals(opts.reviewsDir, opts.repo, opts.days, nowMs, scrubText);
  const heavyRes = collectHeavySignals(opts.stateDir, opts.repo, repoBasename, nowMs, scrubText);

  const delivery = await collectPrMetrics({ repoDir: opts.repo, sindriHome: opts.sindriHome, windowHours: opts.days * 24, nowMs });

  const clusters = buildClusters(
    gitRes.areas,
    workflowRes.failures,
    reviewRes.byArea,
    heavyRes.meta,
    opts.minScore,
    scrubText,
    delivery.ci,
  );

  const topCluster = clusters[0] || null;
  const output = {
    scannedSources: {
      git: gitRes.meta,
      workflow: workflowRes.meta,
      reviews: reviewRes.meta,
      heavy: heavyRes.meta,
    },
    workflowSource: workflowRes.meta.status,
    windowDays: opts.days,
    minScore: opts.minScore,
    clusterCount: clusters.length,
    topClusterId: topCluster ? topCluster.clusterId : null,
    topTopic: topCluster ? topCluster.topic : null,
    topCluster,
    clusters,
    delivery,
  };

  process.stdout.write(`${JSON.stringify(output)}\n`);
}

await main();
