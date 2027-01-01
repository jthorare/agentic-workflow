#!/usr/bin/env node
// scripts/collect-longitudinal-trends.mjs: daily trend report over local records, with 0 LLM tokens.
//   1. autonomy funnel: agent session time, owner waits, heavy.sh waits, workflow runs, commits and pull requests
//   2. guidance health: size and growth of AGENTS.md, .agents/rules and skills, unreferenced skills, rule areas
//      that still collect review findings
//   3. structural drag: churn x reverts x review findings, workflow failures older than 7 days, heavy.sh bottlenecks
// Field definitions and limits of the data: docs/csharp/longitudinal-trends.md
//
// Usage: node scripts/collect-longitudinal-trends.mjs [--repo DIR] [--reviews-dir DIR] [--state-dir DIR]
//          [--sindri-home DIR] [--days 30] [--delta-hours 24] [--json]
// Exit codes: 0 ok (a missing source is "skipped"), 2 usage error.

import { execFile } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { parseArgs, promisify } from "node:util";
import {
  RUN_ORIGIN_COLUMNS,
  buildScrubber,
  currentRevisions,
  deriveRepoBasename,
  deriveRepoSlug,
  extractErrorCodes,
  isFailedRun,
  normalizeRepoPath,
  parsePositiveInt,
  readReviews,
  shaPrefix,
  withSqliteSnapshot,
  workflowSlugOf,
} from "./lib/local-signals.mjs";

const execFileAsync = promisify(execFile);

const HOUR = 3600 * 1000;
const DAY = 24 * HOUR;
const MAX_DAYS = 365;
const HEAVY_LOG_HOURS = 48; // heavy.sh drops older lines on each write
const MAX_DB_BYTES = 512 * 1024 * 1024; // above this a daily copy is not worth its disk traffic
const SURVIVED_DAYS = 7;
const STUCK_RUN_HOURS = 24;
const MAX_LABEL = 120;
const TOP = 5;
const MAX_SIGNALS = 12;

// Byte limits for guidance files. AGENTS.md and the skills have limits in this repo (AGENTS.md itself and
// scripts/check-skill-requires.sh). Rules have none, so theirs is this report's own line: about 4,000 tokens.
const AGENTS_LIMIT = 10 * 1024;
const SKILL_LIMIT = 25_600;
const SLIM_SKILLS = new Set(["skills/review/SKILL.md", "skills/bugFixOrchestrator/SKILL.md"]);
const SLIM_SKILL_LIMIT = 18_432;
const RULE_LIMIT = 16_000;

// Anchored: this repo ships revert-watch and rollback features, so the bare words are mostly not reverts.
const REVERT_RE = /^revert(?:\([^)]*\))?(?:!?:|\s+")/i;
const HOTFIX_RE = /^(?:hotfix|bugfix|rollback|backout)\b|^fix(?:\([^)]*\))?!?:\s*(?:hotfix|rollback|backout)\b/i;
const FIX_RE = /^(?:fix|hotfix|bugfix)(?:\([^)]*\))?!?:/i;

const USAGE = [
  "usage: node scripts/collect-longitudinal-trends.mjs [options]",
  "  --repo DIR          target git repository (default: cwd)",
  "  --reviews-dir DIR   directory of /review JSON files (default: $AW_DIR/reviews or <state>/<slug>/reviews)",
  "  --state-dir DIR     agentic-workflow state dir (default: $AW_STATE_DIR or ~/.agentic-workflow)",
  "  --sindri-home DIR   Sindri home containing views.db (default: $AW_SINDRI_HOME or <state>/sindri-app)",
  `  --days N            trend window in days, 1 to ${MAX_DAYS} (default: 30)`,
  "  --delta-hours N     length of the recent period, compared with the one before it (default: 24)",
  "  --json              emit one JSON object on stdout (the only format)",
  "  -h, --help          show this help",
].join("\n");

const round = (n, digits = 1) => Number(n.toFixed(digits));
const pct = (part, whole) => (whole > 0 ? round((100 * part) / whole) : null);
const sum = (values) => values.reduce((total, v) => total + v, 0);
const hours = (ms) => round(ms / HOUR);
const ms = (iso) => (typeof iso === "string" ? Date.parse(iso) : Number.NaN);
const iso = (at) => new Date(at).toISOString();
const inside = (at, [from, to]) => at >= from && at < to;
const clip = (text, max = MAX_LABEL) => (text.length > max ? `${text.slice(0, max - 1)}…` : text);

function percentile(values, p) {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.ceil(sorted.length * p) - 1] ?? 0;
}

// Total length of the spans inside the window, counting overlapping time once.
function covered(spans, [from, to]) {
  let total = 0;
  let end = from;
  for (const [a, b] of [...spans].sort((x, y) => x[0] - y[0])) {
    const start = Math.max(a, end);
    const stop = Math.min(b, to);
    if (stop > start) {
      total += stop - start;
      end = stop;
    }
  }
  return total;
}

function options(argv) {
  const { values } = parseArgs({
    args: argv,
    options: {
      repo: { type: "string" },
      "reviews-dir": { type: "string" },
      "state-dir": { type: "string" },
      "sindri-home": { type: "string" },
      days: { type: "string", default: "30" },
      "delta-hours": { type: "string", default: "24" },
      json: { type: "boolean" },
      help: { type: "boolean", short: "h" },
    },
  });
  if (values.help) return null;
  const days = parsePositiveInt(values.days, "--days");
  const deltaHours = parsePositiveInt(values["delta-hours"], "--delta-hours");
  if (days > MAX_DAYS) throw new Error(`--days must be at most ${MAX_DAYS}, got '${days}'`);
  if (deltaHours * 2 > days * 24) throw new Error("--delta-hours must fit twice into --days");
  const repo = path.resolve(values.repo || process.cwd());
  const stateDir = path.resolve(
    values["state-dir"] || process.env.AW_STATE_DIR || path.join(os.homedir(), ".agentic-workflow"),
  );
  return {
    repo,
    stateDir,
    sindriHome: path.resolve(
      values["sindri-home"] || process.env.AW_SINDRI_HOME || path.join(stateDir, "sindri-app"),
    ),
    reviewsDir: path.resolve(
      values["reviews-dir"] || path.join(process.env.AW_DIR || path.join(stateDir, deriveRepoSlug(repo)), "reviews"),
    ),
    days,
    deltaHours,
  };
}

// --- Git -----------------------------------------------------------------------------------------------------------

async function git(repo, args, { input, ok = [0], encoding = "utf8" } = {}) {
  const pending = execFileAsync("git", ["-C", repo, ...args], {
    encoding,
    maxBuffer: 256 * 1024 * 1024,
    env: { ...process.env, LC_ALL: "C", GIT_OPTIONAL_LOCKS: "0" },
  });
  if (input !== undefined) {
    pending.child.stdin.on("error", () => {});
    pending.child.stdin.end(input);
  }
  try {
    return (await pending).stdout;
  } catch (error) {
    if (ok.includes(error.code)) return error.stdout;
    throw error;
  }
}

async function readCommits(repo, windowStart) {
  const out = await git(repo, [
    "-c", "core.quotePath=false", "log", `--since=${iso(windowStart)}`, "--format=%x01%ct%x00%P%x00%s", "--name-only", "HEAD",
  ]);
  return out.split("\u0001").slice(1).map((record) => {
    const [header, ...files] = record.split("\n");
    const [at, parents, subject] = header.split("\0");
    const merge = parents.includes(" ");
    // A squash merge ends in "(#12)"; a merge commit names its pull request first.
    const pr = merge ? /^Merge pull request #(\d+) /.exec(subject) : /\(#(\d+)\)$/.exec(subject);
    return {
      at: Number(at) * 1000,
      merge,
      pr: pr?.[1] ?? null,
      revert: !merge && REVERT_RE.test(subject),
      hotfix: !merge && HOTFIX_RE.test(subject),
      fix: !merge && FIX_RE.test(subject),
      files: files.filter(Boolean),
    };
  });
}

function throughput(commits, window) {
  const own = commits.filter((c) => inside(c.at, window));
  const count = (key) => own.filter((c) => c[key]).length;
  return {
    commits: own.filter((c) => !c.merge).length,
    mergedPrs: new Set(own.map((c) => c.pr).filter(Boolean)).size,
    fixes: count("fix"),
    reverts: count("revert"),
    hotfixes: count("hotfix"),
  };
}

const isGuidance = (file) =>
  file === "AGENTS.md" || /^\.agents\/rules\/[^/]+\.md$/.test(file) || /^skills\/[^/]+\/SKILL\.md$/.test(file);

// Map of guidance path to { bytes, lines, text } at the last first-parent commit before `before`; null when the
// history doesn't reach back that far.
async function readGuidance(repo, before) {
  const args = ["rev-list", "-1", "--first-parent", ...(before ? [`--before=${iso(before)}`] : []), "HEAD"];
  const commit = (await git(repo, args)).trim();
  if (!commit) return null;
  const tree = await git(repo, ["-c", "core.quotePath=false", "ls-tree", "-r", commit, "--", "AGENTS.md", ".agents/rules", "skills"]);
  const files = tree
    .split("\n")
    .map((line) => /^100\d{3} blob ([0-9a-f]+)\t(.+)$/.exec(line)) // regular files only: a link has no size of its own
    .filter((m) => m && isGuidance(m[2]))
    .map((m) => ({ oid: m[1], file: m[2] }));
  const found = new Map();
  if (files.length === 0) return found;
  const input = `${files.map((f) => f.oid).join("\n")}\n`;
  const stdout = await git(repo, ["cat-file", "--batch"], { input, encoding: "buffer" });
  let at = 0;
  for (const { file } of files) {
    const headerEnd = stdout.indexOf(10, at);
    const bytes = Number(stdout.toString("latin1", at, headerEnd).split(" ")[2]);
    const text = stdout.toString("utf8", headerEnd + 1, headerEnd + 1 + bytes);
    found.set(file, { bytes, lines: text.split("\n").length - Number(text.endsWith("\n")), text });
    at = headerEnd + 1 + bytes + 1;
  }
  return found;
}

const escapeRe = (text) => text.replace(/[.*+?^${}()|[\]\\-]/g, "\\$&");

// Skills that no other tracked file names. Agent-facing folders first, then the whole tree for what is left: a full
// search for every name takes 15 s here. A skill named like a common word ("review") always counts as referenced.
async function unreferencedSkills(repo, skills) {
  let open = new Set(skills);
  const agentFacing = ["skills", ".agents", "bootstrap", "config", "templates", "AGENTS.md"];
  const catalogues = ["providers/skill-packs.sh", "README.md", "ONBOARDING.md", "docs", "planning", ".agents/rules/skills.md"];
  const skip = (paths) => paths.map((p) => `:!${p}`);
  for (const scope of [[...agentFacing, ...skip(catalogues)], [".", ...skip([...agentFacing, ...catalogues])]]) {
    if (open.size === 0) break;
    const names = [...open].sort((a, b) => b.length - a.length);
    const pattern = `(?<![A-Za-z0-9_-])(${names.map(escapeRe).join("|")})(?![A-Za-z0-9_-])`;
    const out = await git(
      repo,
      ["-c", "core.quotePath=false", "grep", "-IoP", pattern, "HEAD", "--", ...scope, ":!evals", ":!tests", ":(glob,exclude)**/tests/**"],
      { ok: [0, 1] },
    );
    const byFile = new Map();
    for (const line of out.split("\n")) {
      const m = /^HEAD:(.+):([^:]+)$/.exec(line);
      if (!m || m[1].startsWith(`skills/${m[2]}/`)) continue;
      if (!byFile.has(m[1])) byFile.set(m[1], new Set());
      byFile.get(m[1]).add(m[2]);
    }
    for (const named of byFile.values()) {
      // A catalogue that lists most skills says a skill exists, not that anything uses it.
      if (names.length >= 10 && named.size > names.length / 2) continue;
      for (const name of named) open.delete(name);
    }
  }
  return [...open].sort();
}

// --- Sindri, reviews and the heavy lock ---------------------------------------------------------------------------

function readSindri(sindriHome) {
  const empty = { status: "skipped", runs: [], launches: [] };
  const db = path.join(sindriHome, "views.db");
  try {
    const stat = fs.lstatSync(db, { throwIfNoEntry: false });
    if (!stat?.isFile()) return empty;
    if (stat.size > MAX_DB_BYTES) return { ...empty, status: "too_large" };
    return withSqliteSnapshot(db, (query) => {
      const tables = new Set(query("SELECT name FROM sqlite_master WHERE type = 'table';").map((t) => t.name));
      const read = (table, fields, extra = []) => {
        if (!tables.has(table)) return [];
        const columns = Object.entries(fields).map(([name, at]) => `json_extract(row_json, '$.${at}') AS ${name}`).concat(extra);
        return query(`SELECT key, ${columns.join(", ")} FROM ${table};`);
      };
      const runs = read("view_workflow_runs", {
        workflowId: "workflowId", revision: "revision", status: "status", error: "error", startedAt: "startedAt", endedAt: "endedAt",
      }, [RUN_ORIGIN_COLUMNS]);
      const launches = read("view_launches", {
        repo: "repo", state: "state", startedAt: "outcomeAt", endedAt: "ended.at", reason: "ended.reason",
        folder: "folder", ownerWaitAt: "ownerWait.at",
      });
      const known = tables.has("view_workflow_runs") || tables.has("view_launches");
      return { status: known ? "ok" : "skipped", runs, launches };
    });
  } catch {
    // No sqlite3, a locked or broken file, or another schema. The other sources still report.
    return { ...empty, status: "unreadable" };
  }
}

function readWaits(stateDir, nowMs) {
  let log;
  try {
    const file = path.join(stateDir, "locks", "heavy-waited.log");
    if (!fs.lstatSync(file).isFile()) return null;
    log = fs.readFileSync(file, "utf8");
  } catch {
    return null;
  }
  const waits = [];
  for (const line of log.split("\n")) {
    // "since until cwd", then a tab and the pool, a tab and the kind of command; older lines end with the cwd.
    const m = /^(\d+) (\d+) ([^\t]+)(?:\t([^\t]+)\t([^\t]+))?$/.exec(line.trim());
    if (!m) continue;
    const from = Number(m[1]) * 1000;
    const to = Number(m[2]) * 1000;
    if (from <= to && to <= nowMs + 1000) waits.push({ from, to, cwd: m[3], pool: m[4] ?? null, command: m[5] ?? null });
  }
  return waits;
}

// One entry per finding: a review that ran again repeats its open findings under the same id.
function readFindings(reviewsDir, repo, windowStart) {
  const docs = readReviews(reviewsDir, windowStart);
  if (docs === null) return null;
  const findings = new Map();
  for (const { doc, atMs } of docs) {
    for (const reviewer of doc.reviewers) {
      for (const issue of Array.isArray(reviewer?.issues) ? reviewer.issues : []) {
        const file = normalizeRepoPath(issue?.path, repo);
        if (!file) continue;
        const key = JSON.stringify([doc.pr ?? null, file, issue.id ?? issue.summary ?? null]);
        const known = findings.get(key);
        if (!known || atMs < known.at) findings.set(key, { at: atMs, file, blocking: issue.severity === "blocking" });
      }
    }
  }
  return { reviews: docs.length, findings: [...findings.values()] };
}

// --- The three families -------------------------------------------------------------------------------------------

// Agent session time split three ways. Sindri records when a session started to wait for the owner but not the answer, so
// that wait runs to the session's end. Nothing records a session that sits at its prompt: the rest is work or idle time.
function sessionFunnel(sessions, waits, window, heavyKnown) {
  let total = 0;
  let ownerWait = 0;
  let heavyWait = 0;
  let active = 0;
  for (const s of sessions) {
    const span = covered([[s.from, s.to]], window);
    if (span === 0) continue;
    active += 1;
    total += span;
    const owner = s.ownerWaitFrom === null ? [] : [[Math.max(s.ownerWaitFrom, s.from), s.to]];
    ownerWait += covered(owner, window);
    if (heavyKnown && s.folder) {
      const locks = waits
        .filter((w) => w.cwd === s.folder || w.cwd.startsWith(`${s.folder}/`))
        .map((w) => [Math.max(w.from, s.from), Math.min(w.to, s.to)]);
      heavyWait += covered([...owner, ...locks], window) - covered(owner, window);
    }
  }
  return {
    sessions: active,
    sessionHours: hours(total),
    workingOrIdlePct: heavyKnown ? pct(total - ownerWait - heavyWait, total) : null,
    ownerWaitPct: pct(ownerWait, total),
    heavyWaitPct: heavyKnown ? pct(heavyWait, total) : null,
  };
}

function runStats(runs, window) {
  const ended = runs.filter((r) => inside(r.to, window));
  const failed = ended.filter((r) => r.failed).length;
  return { ended: ended.length, failed, failedPct: pct(failed, ended.length), runHours: hours(sum(ended.map((r) => r.to - r.from))) };
}

function waitStats(waits, window) {
  const seconds = waits.filter((w) => inside(w.to, window)).map((w) => Math.round((w.to - w.from) / 1000));
  return { waits: seconds.length, waitHours: round(sum(seconds) / 3600), p50Sec: percentile(seconds, 0.5), p95Sec: percentile(seconds, 0.95), maxSec: Math.max(0, ...seconds) };
}

// { current, previous, change } per number of two readings of the same shape.
function delta(current, previous) {
  return Object.fromEntries(
    Object.entries(current).map(([key, now]) => {
      const before = previous?.[key] ?? null;
      return [key, { current: now, previous: before, change: now === null || before === null ? null : round(now - before) }];
    }),
  );
}

const familyOf = (file) => (file === "AGENTS.md" ? "agents" : file.startsWith("skills/") ? "skills" : "rules");

function guidanceTotals(files) {
  const totals = {};
  for (const family of ["agents", "rules", "skills"]) {
    const own = [...files].filter(([file]) => familyOf(file) === family).map(([, f]) => f);
    const bytes = sum(own.map((f) => f.bytes));
    totals[family] = { files: own.length, lines: sum(own.map((f) => f.lines)), bytes, tokensEst: Math.ceil(bytes / 4) };
  }
  return totals;
}

function limitOf(file) {
  if (file === "AGENTS.md") return AGENTS_LIMIT;
  if (familyOf(file) === "rules") return RULE_LIMIT;
  return SLIM_SKILLS.has(file) ? SLIM_SKILL_LIMIT : SKILL_LIMIT;
}

function globRe(glob) {
  const body = glob.replace(/\*\*\/|\*\*|\*|\?|\{[^}]*\}|[^*?{]+|\{/g, (part) => {
    if (part === "**/") return "(?:.*/)?";
    if (part === "**") return ".*";
    if (part === "*") return "[^/]*";
    if (part === "?") return "[^/]";
    if (/^\{.+\}$/.test(part)) return `(?:${part.slice(1, -1).split(",").map(escapeRe).join("|")})`;
    return escapeRe(part);
  });
  return new RegExp(`^${body}$`);
}

function ruleGlobs(text) {
  const front = /^---\n([\s\S]*?)\n---/.exec(text)?.[1] ?? "";
  const block = /^globs:[ \t]*\n((?:[ \t]+-.*\n?)+)/m.exec(front)?.[1] ?? "";
  return [...block.matchAll(/^\s+-\s*["']?(.+?)["']?\s*$/gm)].map((m) => m[1]);
}

// firstHalf is null when the review archive covers less than half of it: a few hours of data against 15 days looks like a steep rise.
function ruleHealth(guidance, touches, findings, windowStart, middle) {
  const knownFirstHalf = findings.some((f) => f.at < (windowStart + middle) / 2);
  const rules = [];
  const allTouches = sum([...touches.values()]);
  const overall = allTouches > 0 ? (100 * findings.length) / allTouches : 0;
  for (const [file, { text, bytes }] of guidance) {
    const globs = familyOf(file) === "rules" ? ruleGlobs(text).map(globRe) : [];
    if (globs.length === 0) continue; // an "always" rule has no area to measure
    const matches = (f) => globs.some((g) => g.test(f));
    const own = findings.filter((f) => matches(f.file));
    const touched = sum([...touches].filter(([f]) => matches(f)).map(([, count]) => count));
    const late = own.filter((f) => f.at >= middle).length;
    const per100 = touched > 0 ? round((100 * own.length) / touched) : null;
    rules.push({
      rule: path.basename(file, ".md"),
      tokensEst: Math.ceil(bytes / 4),
      findings: own.length,
      firstHalf: knownFirstHalf ? own.length - late : null,
      secondHalf: late,
      fileTouches: touched,
      findingsPer100Touches: per100,
      stillHigh: late >= 10 && per100 !== null && per100 >= overall,
    });
  }
  return rules.sort((a, b) => b.findings - a.findings || (a.rule < b.rule ? -1 : 1));
}

// How many commits changed each file.
function touchesByFile(commits) {
  const touches = new Map();
  for (const file of commits.flatMap((c) => c.files)) touches.set(file, (touches.get(file) ?? 0) + 1);
  return touches;
}

const NOT_CODE = /(?:^|\/)(?:packages\.lock\.json|package-lock\.json|PublicAPI\.\w+\.txt)$/;

// Reverts are rare here, so a plain product would be zero almost everywhere. Each factor starts at 1 instead.
const dragScore = (h) => round(Math.log2(1 + h.commits) * (1 + h.reverts) * (1 + Math.log2(1 + h.findings)));

function hotspots(commits, findings, keyOf, repo) {
  const spots = new Map();
  const spot = (key) => {
    if (!spots.has(key)) spots.set(key, { commits: 0, fixes: 0, reverts: 0, findings: 0 });
    return spots.get(key);
  };
  for (const c of commits) {
    for (const key of new Set(c.files.filter((f) => !NOT_CODE.test(f)).map(keyOf))) {
      const s = spot(key);
      s.commits += 1;
      s.fixes += Number(c.fix);
      s.reverts += Number(c.revert || c.hotfix);
    }
  }
  for (const f of findings) spot(keyOf(f.file)).findings += 1;
  return [...spots]
    .filter(([key]) => key === "(root)" || fs.existsSync(path.join(repo, key))) // a deleted path drags nobody
    .map(([key, s]) => ({ path: key, ...s, score: dragScore(s) }))
    .sort((a, b) => b.score - a.score || (a.path < b.path ? -1 : 1));
}

const directoryOf = (file) => file.split("/").slice(0, -1).slice(0, 3).join("/") || "(root)";

// A failure whose latest case is on a replaced revision may already be fixed, so it is left out.
function recurringFailures(runs, revisions, windowStart, nowMs) {
  const groups = new Map();
  for (const r of runs) {
    if (!r.failed) continue;
    const code = r.codes.join("+") || "no code";
    const key = `${r.slug}\0${code}`;
    const g = groups.get(key) ?? { workflow: r.slug, code, failures: 0, first: r.to, last: r.to, revision: r.revision };
    g.failures += Number(r.to >= windowStart);
    g.first = Math.min(g.first, r.to);
    if (r.to >= g.last) Object.assign(g, { last: r.to, revision: r.revision });
    groups.set(key, g);
  }
  return [...groups.values()]
    .filter((g) => g.revision === revisions.get(g.workflow)?.revision)
    .filter((g) => g.last - g.first > SURVIVED_DAYS * DAY && g.last >= nowMs - SURVIVED_DAYS * DAY)
    .map((g) => ({
      workflow: g.workflow,
      code: clip(g.code, 80),
      failures: g.failures,
      firstAt: iso(g.first),
      lastAt: iso(g.last),
      survivedDays: round((g.last - g.first) / DAY),
      successesSince: runs.filter((r) => r.slug === g.workflow && r.status === "succeeded" && r.to > g.last).length,
    }))
    .sort((a, b) => b.failures - a.failures || b.survivedDays - a.survivedDays || (a.workflow < b.workflow ? -1 : 1));
}

// Who waited for which slots. A line of an older heavy.sh names neither, so both are null.
function waitsPerCommand(waits, window, scrubText) {
  const groups = new Map();
  for (const w of waits.filter((x) => inside(x.to, window))) {
    const key = JSON.stringify([w.pool, w.command]);
    const g = groups.get(key) ?? { pool: w.pool && clip(scrubText(w.pool)), command: w.command && clip(scrubText(w.command)), waits: 0, seconds: 0 };
    g.waits += 1;
    g.seconds += Math.round((w.to - w.from) / 1000);
    groups.set(key, g);
  }
  return [...groups.values()]
    .sort((a, b) => b.seconds - a.seconds)
    .slice(0, TOP)
    .map(({ seconds, ...g }) => ({ ...g, waitHours: round(seconds / 3600) }));
}

function heavyBottlenecks(waits, window, scrubText) {
  const own = waits.filter((w) => inside(w.to, window));
  const groups = new Map();
  const byHour = Array.from({ length: 24 }, () => 0);
  for (const w of own) {
    const name = path.basename(w.cwd);
    // wf-<workflow>-<revision>-<run>-<node>: every run of one workflow step is one source of waits.
    const key = /^wf-(.+)-\d+-\d+-([A-Za-z_]+)$/.exec(name)?.slice(1).join(" / ") ?? name;
    const g = groups.get(key) ?? { where: clip(scrubText(key)), waits: 0, seconds: 0, maxSec: 0 };
    const seconds = Math.round((w.to - w.from) / 1000);
    g.waits += 1;
    g.seconds += seconds;
    g.maxSec = Math.max(g.maxSec, seconds);
    groups.set(key, g);
    byHour[new Date(w.from).getUTCHours()] += seconds;
  }
  let open = 0;
  let peak = 0;
  for (const [, step] of own.flatMap((w) => [[w.from, 1], [w.to, -1]]).sort((a, b) => a[0] - b[0] || a[1] - b[1])) {
    open += step;
    peak = Math.max(peak, open);
  }
  const busiest = byHour.indexOf(Math.max(...byHour));
  return {
    peakWaiters: peak,
    busiestHourUtc: own.length > 0 ? busiest : null,
    worktrees: groups.size,
    top: [...groups.values()]
      .sort((a, b) => b.seconds - a.seconds || (a.where < b.where ? -1 : 1))
      .slice(0, TOP)
      .map(({ seconds, ...g }) => ({ ...g, waitHours: round(seconds / 3600) })),
  };
}

// --- Signals -----------------------------------------------------------------------------------------------------

// The thresholds are this report's own. Every signal repeats the numbers it came from, so a reader can judge it.
function findSignals(report, deltaHours) {
  const { autonomy, guidance, structuralDrag: drag } = report;
  const signals = [];
  const add = (family, kind, subject, severity, summary) =>
    signals.push({ id: shaPrefix(`${kind}:${subject}`), family, kind, subject, severity, summary: clip(summary, 200) });
  const last = `last ${deltaHours}h`;

  const sessions = autonomy.sessions.delta;
  if (sessions && sessions.heavyWaitPct.current >= 10) {
    add("autonomy", "heavy-wait-share", "sessions", sessions.heavyWaitPct.current >= 25 ? "high" : "medium",
      `${sessions.heavyWaitPct.current}% of agent session time waited for the heavy lock in the ${last} (before: ${sessions.heavyWaitPct.previous ?? "unknown"}%)`);
  }
  if (sessions && sessions.ownerWaitPct.current >= 10) {
    add("autonomy", "owner-wait-share", "sessions", sessions.ownerWaitPct.current >= 25 ? "high" : "medium",
      `${sessions.ownerWaitPct.current}% of agent session time was after a question to the owner in the ${last} (before: ${sessions.ownerWaitPct.previous ?? "unknown"}%)`);
  }
  const runs = autonomy.workflowRuns?.delta;
  if (runs && runs.failed.current >= 5 && runs.failedPct.current >= 10) {
    add("autonomy", "workflow-failure-rate", "runs", runs.failedPct.current >= 30 ? "high" : "medium",
      `${runs.failed.current} of ${runs.ended.current} workflow runs failed in the ${last} (before: ${runs.failed.previous} of ${runs.ended.previous})`);
  }
  if (autonomy.workflowRuns?.stuck.count > 0) {
    const { count, oldestStartedAt, workflows } = autonomy.workflowRuns.stuck;
    add("autonomy", "stuck-runs", "runs", count >= 5 ? "high" : "medium",
      `workflow runs still running after ${STUCK_RUN_HOURS}h: ${count}, the oldest since ${oldestStartedAt.slice(0, 10)}: ${workflows.join(", ")}`);
  }
  const thru = autonomy.throughput;
  if (thru && thru.secondHalf.reverts + thru.secondHalf.hotfixes >= 3 &&
      thru.secondHalf.reverts + thru.secondHalf.hotfixes > 1.5 * (thru.firstHalf.reverts + thru.firstHalf.hotfixes)) {
    add("autonomy", "revert-trend", "repo", "high",
      `reverts and hotfixes rose from ${thru.firstHalf.reverts + thru.firstHalf.hotfixes} to ${thru.secondHalf.reverts + thru.secondHalf.hotfixes} between the halves of the window`);
  }

  for (const family of guidance ? ["agents", "rules", "skills"] : []) {
    const g = guidance.totals[family];
    if (g.growthPct !== null && g.growthPct >= 10 && g.tokensGrowth >= 500) {
      add("guidance", "guidance-growth", family, g.growthPct >= 50 ? "high" : "medium",
        `${family} guidance grew ${g.growthPct}% in the window: +${g.tokensGrowth} tokens (estimate), now ${g.tokensEst} in ${g.files} files`);
    }
  }
  if (guidance?.oversized.count > 0) {
    const worst = guidance.oversized.top[0];
    add("guidance", "oversized-guidance", "files", guidance.oversized.count >= 5 ? "medium" : "low",
      `${guidance.oversized.count} guidance files are over their size limit; most over: ${worst.file} (${worst.bytes} bytes, limit ${worst.limit})`);
  }
  if (guidance?.unreferencedSkills?.count > 0) {
    add("guidance", "unreferenced-skills", "skills", "low",
      `skills that no other skill, rule, hook, template or source file names (${guidance.unreferencedSkills.count}): ${guidance.unreferencedSkills.names.join(", ")}`);
  }
  const hot = (guidance?.rules ?? []).filter((r) => r.stillHigh).sort((a, b) => b.findingsPer100Touches - a.findingsPer100Touches)[0];
  if (hot) {
    add("guidance", "rule-not-holding", hot.rule, hot.firstHalf !== null && hot.secondHalf > hot.firstHalf ? "high" : "medium",
      `files under rule ${hot.rule} still collect findings: ${hot.secondHalf} in the second half of the window, ${hot.firstHalf ?? "no data"} in the first (${hot.findingsPer100Touches} per 100 file touches)`);
  }

  const spot = drag.files[0];
  if (spot && spot.commits >= 5 && spot.findings + spot.reverts > 0) {
    add("drag", "hotspot", spot.path, spot.reverts > 0 ? "high" : "medium",
      `${spot.path}: ${spot.commits} commits (${spot.fixes} fixes), ${spot.reverts} reverts or hotfixes, ${spot.findings} review findings`);
  }
  for (const f of drag.recurringFailures.filter((r) => r.failures >= 3).slice(0, 2)) {
    add("drag", "recurring-failure", `${f.workflow}:${f.code}`, f.successesSince === 0 ? "high" : "medium",
      `workflow ${f.workflow} (${f.code}) failed ${f.failures} times over ${f.survivedDays} days, last on ${f.lastAt.slice(0, 10)}, ${f.successesSince} successes since`);
  }
  const heavy = drag.heavyWaits;
  if (heavy && heavy.delta.p95Sec.current > 120) {
    add("drag", "heavy-lock-bottleneck", "heavy", heavy.delta.p95Sec.current > 1800 ? "high" : "medium",
      `heavy lock waits in the ${last}: p95 ${heavy.delta.p95Sec.current}s, ${heavy.delta.waitHours.current}h in total, up to ${heavy.peakWaiters} waiting at once; most in ${heavy.top[0]?.where}`);
  }

  const rank = { high: 0, medium: 1, low: 2 };
  return signals.sort((a, b) => rank[a.severity] - rank[b.severity]); // stable: family order breaks ties
}

// --- Report ------------------------------------------------------------------------------------------------------

async function collect(opts) {
  const now = Date.now();
  const scrubText = buildScrubber(opts);
  const windowStart = now - opts.days * DAY;
  const middle = (windowStart + now) / 2;
  const window = [windowStart, now + 1];
  const current = [now - opts.deltaHours * HOUR, now + 1];
  const previous = [now - 2 * opts.deltaHours * HOUR, current[0]];
  const repoName = deriveRepoBasename(opts.repo);
  const inRepo = (dir) => `${dir}/`.includes(`/${repoName}/`);

  const absent = () => null;
  const [commits, guidanceNow, guidanceStart, guidancePrevious] = await Promise.all([
    readCommits(opts.repo, windowStart).catch(absent),
    readGuidance(opts.repo).catch(absent),
    readGuidance(opts.repo, windowStart).catch(absent),
    readGuidance(opts.repo, current[0]).catch(absent),
  ]);
  const skillNames = [...(guidanceNow?.keys() ?? [])].filter((f) => familyOf(f) === "skills").map((f) => f.split("/")[1]);
  const unreferenced = await unreferencedSkills(opts.repo, skillNames).catch(absent);

  const sindri = readSindri(opts.sindriHome);
  const allWaits = readWaits(opts.stateDir, now);
  const waits = (allWaits ?? []).filter((w) => inRepo(w.cwd));
  const review = readFindings(opts.reviewsDir, opts.repo, windowStart);
  const findings = review?.findings ?? [];

  const runs = sindri.runs
    .map((r) => {
      const status = String(r.status || "").toLowerCase();
      const error = typeof r.error === "string" ? r.error : "";
      const failed = isFailedRun(status, error);
      return {
        slug: workflowSlugOf(r.key, r.workflowId, scrubText),
        revision: r.revision,
        status,
        failed,
        codes: failed ? extractErrorCodes(scrubText(error, 4096)) : [],
        from: ms(r.startedAt),
        to: ms(r.endedAt),
      };
    })
    .filter((r) => !Number.isNaN(r.from));
  const endedRuns = runs.filter((r) => !Number.isNaN(r.to));
  const stuck = runs.filter((r) => r.status === "running" && Number.isNaN(r.to) && now - r.from > STUCK_RUN_HOURS * HOUR);

  const started = sindri.launches.filter((l) => l.state === "started" && !Number.isNaN(ms(l.startedAt)));
  const mine = started.filter((l) => l.repo === repoName || (l.folder && inRepo(l.folder)));
  const sessions = mine.map((l) => ({
    from: ms(l.startedAt),
    to: Number.isNaN(ms(l.endedAt)) ? now : ms(l.endedAt),
    reason: l.reason,
    folder: l.folder,
    ownerWaitFrom: Number.isNaN(ms(l.ownerWaitAt)) ? null : ms(l.ownerWaitAt),
  }));
  const earliest = (values) => (values.length > 0 ? iso(values.reduce((a, b) => Math.min(a, b))) : null);

  // heavy.sh keeps 48h, so a period that reaches back further has no complete wait total.
  const heavyKnown = ([from]) => allWaits !== null && from >= now - HEAVY_LOG_HOURS * HOUR - 1000;
  const funnel = (w) => sessionFunnel(sessions, waits, w, heavyKnown(w));
  const ends = {};
  for (const s of sessions) {
    if (s.reason && inside(s.to, window)) ends[scrubText(s.reason, 40)] = (ends[scrubText(s.reason, 40)] ?? 0) + 1;
  }

  const weeks = Array.from({ length: Math.floor(opts.days / 7) }, (_, i) => [now - (i + 1) * 7 * DAY, now - i * 7 * DAY]).reverse();
  const weekly = commits && weeks.map((w) => throughput(commits, w));
  const touches = touchesByFile(commits ?? []);

  let guidance = null;
  if (guidanceNow) {
    const totals = guidanceTotals(guidanceNow);
    const start = guidanceStart && guidanceTotals(guidanceStart);
    const before = guidancePrevious && guidanceTotals(guidancePrevious);
    for (const [family, t] of Object.entries(totals)) {
      t.tokensGrowth = start ? t.tokensEst - start[family].tokensEst : null;
      t.growthPct = start ? pct(t.tokensEst - start[family].tokensEst, start[family].tokensEst) : null;
      t.tokensChange = before ? t.tokensEst - before[family].tokensEst : null;
    }
    const over = [...guidanceNow]
      .map(([file, f]) => ({ file: clip(scrubText(file)), bytes: f.bytes, lines: f.lines, limit: limitOf(file) }))
      .filter((f) => f.bytes > f.limit)
      .sort((a, b) => b.bytes / b.limit - a.bytes / a.limit || (a.file < b.file ? -1 : 1));
    const growers = guidanceStart &&
      [...guidanceNow]
        .map(([file, f]) => ({
          file: clip(scrubText(file)),
          bytesGrowth: f.bytes - (guidanceStart.get(file)?.bytes ?? 0),
          isNew: !guidanceStart.has(file),
        }))
        .filter((f) => f.bytesGrowth > 0)
        .sort((a, b) => b.bytesGrowth - a.bytesGrowth || (a.file < b.file ? -1 : 1))
        .slice(0, TOP);
    guidance = {
      totals,
      oversized: { count: over.length, top: over.slice(0, TOP * 2) },
      topGrowth: growers,
      unreferencedSkills: unreferenced && { count: unreferenced.length, names: unreferenced.slice(0, TOP * 2).map((n) => clip(scrubText(n), 60)) },
      rules: review && commits ? ruleHealth(guidanceNow, touches, findings, windowStart, middle).slice(0, 15) : null,
    };
  }

  const clean = (spots) => spots.slice(0, TOP * 2).map((s) => ({ ...s, path: clip(scrubText(s.path, 400)) }));
  const ownCommits = commits ?? [];
  const report = {
    autonomy: {
      sessions: {
        window: funnel(window),
        endReasons: ends,
        delta: sindri.status === "ok" ? delta(funnel(current), funnel(previous)) : null,
      },
      workflowRuns: sindri.status !== "ok" ? null : {
        window: runStats(endedRuns, window),
        delta: delta(runStats(endedRuns, current), runStats(endedRuns, previous)),
        stuck: {
          count: stuck.length,
          oldestStartedAt: earliest(stuck.map((r) => r.from)),
          workflows: [...new Set(stuck.map((r) => r.slug))].sort().slice(0, 3),
        },
      },
      throughput: commits && {
        window: throughput(commits, window),
        firstHalf: throughput(commits, [windowStart, middle]),
        secondHalf: throughput(commits, [middle, now + 1]),
        weekly: Object.fromEntries(["commits", "mergedPrs", "fixes", "reverts", "hotfixes"].map((k) => [k, weekly.map((w) => w[k])])),
        delta: delta(throughput(commits, current), throughput(commits, previous)),
      },
    },
    guidance,
    structuralDrag: {
      reviewFindings: review && {
        window: findings.length,
        blocking: findings.filter((f) => f.blocking).length,
        delta: delta(
          { findings: findings.filter((f) => inside(f.at, current)).length },
          { findings: findings.filter((f) => inside(f.at, previous)).length },
        ).findings,
      },
      directories: clean(hotspots(ownCommits, findings, directoryOf, opts.repo)),
      files: clean(hotspots(ownCommits, findings, (f) => f, opts.repo)),
      recurringFailures: recurringFailures(endedRuns, currentRevisions(sindri.runs, scrubText), windowStart, now).slice(0, TOP),
      heavyWaits: allWaits && {
        coverageHours: HEAVY_LOG_HOURS,
        delta: delta(waitStats(waits, current), heavyKnown(previous) ? waitStats(waits, previous) : null),
        otherRepos: waitStats(allWaits.filter((w) => !inRepo(w.cwd)), current),
        commands: waitsPerCommand(waits, current, scrubText),
        ...heavyBottlenecks(waits, current, scrubText),
      },
    },
  };

  const signals = findSignals(report, opts.deltaHours);
  return {
    schemaVersion: 1,
    generatedAt: iso(now),
    repo: scrubText(repoName, 80),
    windowDays: opts.days,
    deltaHours: opts.deltaHours,
    sources: {
      git: { status: commits ? "ok" : "skipped", commits: ownCommits.length },
      sindri: { status: sindri.status, runsSince: earliest(runs.map((r) => r.from)), sessionsSince: earliest(sessions.map((s) => s.from)), sessionsWithoutRepo: started.filter((l) => !l.repo && !l.folder).length },
      heavy: { status: allWaits ? "ok" : "skipped", since: allWaits && iso(now - HEAVY_LOG_HOURS * HOUR) },
      reviews: { status: review ? "ok" : "skipped", reviews: review?.reviews ?? 0, findingsSince: earliest(findings.map((f) => f.at)) },
    },
    signalCount: signals.length,
    topSignalId: signals[0]?.id ?? null,
    signals: signals.slice(0, MAX_SIGNALS),
    ...report,
  };
}

let opts;
try {
  opts = options(process.argv.slice(2));
} catch (error) {
  process.stderr.write(`collect-longitudinal-trends: ${error.message}\n${USAGE}\n`);
  process.exit(2);
}
process.stdout.write(opts ? `${JSON.stringify(await collect(opts))}\n` : `${USAGE}\n`);
