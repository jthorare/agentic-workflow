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
import { createHash } from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import { collectPrMetrics } from "./lib/pr-metrics.mjs";

const DEFAULT_DAYS = 14;
const DEFAULT_MIN_SCORE = 3;
const HEAVY_WINDOW_SEC = 48 * 3600;
const MAX_CLUSTERS = 5;
const MAX_TEXT_LEN = 200;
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

const AUX_REVIEW_SUFFIXES = [
  "-deps.json",
  "-duplicates.json",
  "-dispositions.json",
  "-worklist.json",
  "-triage.json",
  "-verifier.json",
  "-meta.json",
  "-metadata.json",
  "-duplicates-post.json",
  "-address-duplicates.json",
  "-fix-duplicates.json",
  ".pr.json",
  ".plan.json",
  ".post.json",
  ".response.json",
  ".post-comments.json",
  ".post-threads.json",
  ".address-comments.json",
  ".address-threads.json",
  ".threads-all.json",
  ".architecture.json",
];

const ERROR_CODE_RE = /\b(?:SND|GRAPH)-[A-Z0-9-]+\b/g;
const REVERT_RE = /\brevert\b/i;
const HOTFIX_RE = /^(?:hotfix|bugfix)(?:\([^)]*\))?!?:\s|\b(?:hotfix|rollback|backout|workaround)\b/i;

const EMAIL_RE = /\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b/g;
const TOKEN_PATTERNS = [
  /(?<![A-Za-z0-9])(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9_]{8,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])github_pat_[A-Za-z0-9_]{12,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])sk-(?:proj-|ant-|live-|test-)?[A-Za-z0-9_-]{8,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])Bearer\s+[A-Za-z0-9._~+/=-]{6,}/gi,
  /(?<![A-Za-z0-9])AKIA[0-9A-Z]{12,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])xox[baprs]-[A-Za-z0-9-]{8,}(?![A-Za-z0-9])/g,
];

function parsePositiveInt(raw, flag) {
  if (!/^[1-9]\d*$/.test(String(raw))) {
    throw new Error(`${flag} must be a positive integer, got '${raw}'`);
  }
  const n = Number.parseInt(raw, 10);
  if (!Number.isSafeInteger(n) || n <= 0) {
    throw new Error(`${flag} must be a positive integer, got '${raw}'`);
  }
  return n;
}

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

function deriveRepoSlug(repoDir) {
  try {
    const url = execFileSync("git", ["-C", repoDir, "remote", "get-url", "origin"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (url) {
      const m = /[:/]([^/]+\/[^/]+?)(?:\.git)?$/.exec(url);
      if (m) return m[1].replace("/", "-");
    }
  } catch {
    // Non-git directory or no origin remote: fall back to basename.
  }
  return path.basename(repoDir) || "repo";
}

function deriveRepoBasename(repoDir) {
  try {
    const common = execFileSync("git", ["-C", repoDir, "rev-parse", "--git-common-dir"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (common) {
      const resolvedCommon = path.resolve(repoDir, common);
      if (path.basename(resolvedCommon) === ".git") {
        const parentName = path.basename(path.dirname(resolvedCommon));
        if (parentName) return parentName;
      }
    }
  } catch {
    // Fall back to toplevel or repoDir basename.
  }
  try {
    const top = execFileSync("git", ["-C", repoDir, "rev-parse", "--show-toplevel"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (top) return path.basename(top);
  } catch {
    // Fall back to resolved repoDir basename.
  }
  return path.basename(repoDir) || "repo";
}

function buildScrubber(opts) {
  const candidates = new Set();
  for (const p of [
    opts.repo,
    opts.reviewsDir,
    opts.stateDir,
    opts.sindriHome,
    process.cwd(),
    process.env.HOME,
    os.homedir(),
  ]) {
    if (!p || typeof p !== "string") continue;
    const trimmed = p.replace(/\/+$/, "");
    if (trimmed.length > 1) {
      candidates.add(trimmed);
      try {
        const real = fs.realpathSync(trimmed).replace(/\/+$/, "");
        if (real.length > 1) candidates.add(real);
      } catch {
        // Path may not exist on disk.
      }
    }
  }

  const hostPaths = [...candidates].sort((a, b) => b.length - a.length);

  return function scrubText(raw, maxLen = MAX_TEXT_LEN) {
    if (raw === null || raw === undefined) return "";
    let s = String(raw);

    for (const p of hostPaths) {
      if (s.includes(p)) {
        s = s.split(p).join("[path]");
      }
    }

    // Scrub remaining absolute user home prefixes even if they belong to another user/host.
    s = s.replace(/(?:\/Users|\/home)\/[A-Za-z0-9._-]+/g, "[path]");
    s = s.replace(EMAIL_RE, "[email]");
    for (const re of TOKEN_PATTERNS) {
      s = s.replace(re, "[redacted]");
    }

    // Strip XML tags and any leftover angle brackets so untrusted text cannot break prompt fences.
    s = s.replace(/<[^>]*>/g, " ").replace(/[<>]/g, "");

    // Normalize whitespace controls to spaces and drop all other ASCII control characters.
    s = s
      .replace(/[\r\n\t]+/g, " ")
      .replace(/[\u0000-\u001f\u007f]/g, "")
      .replace(/\s+/g, " ")
      .trim();

    if (s.length > maxLen) {
      s = s.slice(0, maxLen).trimEnd();
    }
    return s;
  };
}

function isSymlinkOrUnreadable(filePath) {
  try {
    return fs.lstatSync(filePath).isSymbolicLink();
  } catch {
    return true;
  }
}

function normalizeRepoPath(rawPath, repoDir) {
  if (typeof rawPath !== "string") return null;
  let p = rawPath.trim().replace(/\\/g, "/");
  if (!p || p.includes("\0") || /[\u0000-\u001f\u007f<>]/.test(p)) return null;
  if (p.startsWith("/") || /^[A-Za-z]:\//.test(p)) return null;
  while (p.startsWith("./")) p = p.slice(2);
  if (!p) return null;

  const segments = p.split("/");
  if (segments.some((seg) => !seg || seg === "." || seg === "..")) return null;
  const normalized = segments.join("/");
  if (EMAIL_RE.test(normalized)) {
    EMAIL_RE.lastIndex = 0;
    return null;
  }
  EMAIL_RE.lastIndex = 0;
  for (const re of TOKEN_PATTERNS) {
    const matched = re.test(normalized);
    re.lastIndex = 0;
    if (matched) return null;
  }

  const resolved = path.resolve(repoDir, normalized);
  const repoPrefix = repoDir.endsWith(path.sep) ? repoDir : repoDir + path.sep;
  if (resolved !== repoDir && !resolved.startsWith(repoPrefix)) return null;

  // Reject if any existing component along the path inside repoDir is a symlink.
  let cur = repoDir;
  for (const seg of segments) {
    cur = path.join(cur, seg);
    try {
      if (fs.lstatSync(cur).isSymbolicLink()) return null;
    } catch {
      // File or parent may have been deleted since an older commit; lexical validation already passed.
      break;
    }
  }

  return normalized;
}

function areaOfPath(relPath) {
  const parts = relPath.split("/");
  if (parts.length <= 1) return "(root)";
  if (parts.length === 2) return parts[0];
  return `${parts[0]}/${parts[1]}`;
}

function shaPrefix(input) {
  return createHash("sha256").update(input).digest("hex").slice(0, 12);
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

function extractErrorCodes(errorText) {
  if (typeof errorText !== "string" || !errorText) return [];
  const matches = errorText.match(ERROR_CODE_RE);
  if (!matches) return [];
  return [...new Set(matches)].sort();
}

function workflowSlugOf(row, scrubText) {
  const keyStr = typeof row.key === "string" ? row.key : "";
  const rawSlug = keyStr.includes("@") ? keyStr.split("@")[0] : String(row.workflowId || keyStr || "workflow");
  return scrubText(rawSlug, 80).replace(/[^A-Za-z0-9._:/-]/g, "-") || "workflow";
}

// The revision of each workflow's last started run. Not the highest number: a rollback runs an older one again.
// A test run may use a draft and a rerun repeats an old revision, so they decide only when nothing else ran.
function currentRevisions(rows, scrubText) {
  const latest = new Map();
  for (const row of rows) {
    const startedMs = Date.parse(row.startedAt) || 0;
    const decides = row.mode !== "test" && row.triggerKind !== "rerun";
    const slug = workflowSlugOf(row, scrubText);
    const seen = latest.get(slug);
    const newer = !seen || (decides === seen.decides ? startedMs > seen.startedMs : decides);
    if (newer) latest.set(slug, { startedMs, decides, revision: row.revision });
  }
  return latest;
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

  let tmpDir = null;
  try {
    tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), "aw-friction-db-"));
    // WAL-safe snapshot via sqlite3 .backup (never raw file copy).
    execFileSync("sqlite3", ["-noinit", "-cmd", ".timeout 2000", viewsDbPath, ".backup snap.db"], {
      cwd: tmpDir,
      encoding: "utf8",
      stdio: ["ignore", "pipe", "pipe"],
    });

    const snapPath = path.join(tmpDir, "snap.db");
    const hasTable = execFileSync(
      "sqlite3",
      [
        "-noinit",
        "-json",
        snapPath,
        "PRAGMA query_only = ON; SELECT name FROM sqlite_master WHERE type='table' AND name='view_workflow_runs';",
      ],
      { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] },
    ).trim();

    if (!hasTable || JSON.parse(hasTable).length === 0) {
      return { meta, failures };
    }

    const sql = [
      "PRAGMA query_only = ON;",
      "SELECT",
      "  key,",
      "  json_extract(row_json, '$.workflowId') AS workflowId,",
      "  json_extract(row_json, '$.revision') AS revision,",
      "  json_extract(row_json, '$.mode') AS mode,",
      "  CASE WHEN json_valid(json_extract(row_json, '$.trigger'))",
      "    THEN json_extract(json_extract(row_json, '$.trigger'), '$.kind') END AS triggerKind,",
      "  json_extract(row_json, '$.status') AS status,",
      "  json_extract(row_json, '$.error') AS error,",
      "  json_extract(row_json, '$.startedAt') AS startedAt,",
      "  json_extract(row_json, '$.endedAt') AS endedAt,",
      "  json_extract(row_json, '$.lastNodeId') AS lastNodeId",
      "FROM view_workflow_runs;",
    ].join(" ");

    const rawJson = execFileSync("sqlite3", ["-noinit", "-json", snapPath, sql], {
      encoding: "utf8",
      maxBuffer: 16 * 1024 * 1024,
      stdio: ["ignore", "pipe", "pipe"],
    }).trim();

    const rows = rawJson ? JSON.parse(rawJson) : [];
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
      const isFailure =
        status === "failed" ||
        status === "timeout" ||
        status === "timed_out" ||
        status === "timed-out" ||
        status === "error" ||
        (status === "cancelled" && /timeout|timed[_ -]?out/i.test(rawError));

      if (!isFailure) continue;
      meta.failedRuns += 1;

      // Never retain raw error bodies; scrub secrets first, then keep only structured codes.
      const codes = extractErrorCodes(scrubText(rawError, 4096));
      const workflowSlug = workflowSlugOf(row, scrubText);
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
  } finally {
    if (tmpDir) fs.rmSync(tmpDir, { recursive: true, force: true });
  }

  return { meta, failures };
}

function isAuxiliaryReviewFile(name) {
  if (!name.endsWith(".json")) return true;
  for (const suffix of AUX_REVIEW_SUFFIXES) {
    if (name.endsWith(suffix)) return true;
  }
  if (/-lens-[^/]+\.json$/.test(name) || /-result-[^/]+\.json$/.test(name)) {
    return true;
  }
  return false;
}

function collectReviewSignals(reviewsDir, repoDir, days, nowMs, scrubText) {
  const meta = { status: "skipped", filesScanned: 0, findingsScanned: 0 };
  const byArea = new Map();

  let realReviewsDir;
  try {
    const stat = fs.lstatSync(reviewsDir);
    if (!stat.isDirectory() || stat.isSymbolicLink()) return { meta, byArea };
    realReviewsDir = fs.realpathSync(reviewsDir);
  } catch {
    return { meta, byArea };
  }

  let entries;
  try {
    entries = fs.readdirSync(reviewsDir).sort();
  } catch {
    return { meta, byArea };
  }

  meta.status = "ok";
  const cutoffMs = nowMs - days * 86400 * 1000;

  for (const name of entries) {
    if (isAuxiliaryReviewFile(name)) continue;
    const fullPath = path.join(reviewsDir, name);

    let stat;
    try {
      stat = fs.lstatSync(fullPath);
      if (!stat.isFile() || stat.isSymbolicLink()) continue;
      const realFile = fs.realpathSync(fullPath);
      if (!realFile.startsWith(realReviewsDir + path.sep)) continue;
    } catch {
      continue;
    }

    let doc;
    try {
      doc = JSON.parse(fs.readFileSync(fullPath, "utf8"));
    } catch {
      continue;
    }
    if (!doc || typeof doc !== "object" || !Array.isArray(doc.reviewers)) continue;

    const tsMs = typeof doc.reviewed_at === "string" ? Date.parse(doc.reviewed_at) : Number.NaN;
    const effectiveMs = Number.isNaN(tsMs) ? stat.mtimeMs : tsMs;
    if (effectiveMs < cutoffMs) continue;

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
    const m = /^(\d+)\s+(\d+)\s+(.+)$/.exec(line);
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
