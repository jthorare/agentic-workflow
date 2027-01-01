// Pull request cycle time, CI flake rate and token burn per merged pull request, for the friction collector and the
// perf sweep. Zero LLM tokens. Reads GitHub through `gh` and the Sindri ledger read-only. A source that can't be read
// gets status "skipped" (nothing to read) or "failed" (the read broke) with null numbers; it never throws.
import { execFile, execFileSync } from "node:child_process";
import { statSync } from "node:fs";
import { join } from "node:path";
import { promisify } from "node:util";

const run = promisify(execFile);
const GH_LIMIT = 1000; // GitHub's search and filtered run lists stop at 1,000 rows
const CI_WINDOW_HOURS = 48; // a busy repo makes about 800 runs a day; a longer window would pass GH_LIMIT
const MAX_RERUN_LOOKUPS = 20;
const TOP = 5;
const LAUNCH_RE = /LCH-[0-9a-f]{32}/;

const round = (n, digits = 1) => Number(n.toFixed(digits));
const sortedNumbers = (values) => [...values].sort((a, b) => a - b);
const percentile = (sorted, p) => (sorted.length ? sorted[Math.ceil(sorted.length * p) - 1] : null);
// Anyone who opens a pull request can name a workflow, and the name ends up in an agent's prompt.
const safeName = (name) => String(name ?? "").replace(/[^A-Za-z0-9 ._:/()-]/g, "").trim().slice(0, 60) || "unnamed";
const isoSeconds = (ms) => `${new Date(ms).toISOString().slice(0, 19)}Z`;

function githubRepo(repoDir) {
  try {
    const url = execFileSync("git", ["-C", repoDir, "remote", "get-url", "origin"], {
      encoding: "utf8", stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    return /^(?:https:\/\/(?:[^/@]+@)?|ssh:\/\/git@|git@)github\.com[:/]([A-Za-z0-9-]+\/[A-Za-z0-9._-]+?)(?:\.git)?\/?$/.exec(url)?.[1] ?? null;
  } catch {
    return null;
  }
}

async function gh(args) {
  const { stdout } = await run("gh", args, { encoding: "utf8", maxBuffer: 32 * 1024 * 1024, timeout: 60_000 });
  return JSON.parse(stdout);
}

async function mergedPulls(repo, sinceMs) {
  const rows = await gh(["pr", "list", "--repo", repo, "--state", "merged", "--limit", String(GH_LIMIT),
    "--search", `merged:>=${isoSeconds(sinceMs)}`, "--json", "number,createdAt,mergedAt,headRefName"]);
  return rows.filter((pr) => Date.parse(pr.mergedAt) >= sinceMs);
}

function cycleTime(pulls) {
  const rows = pulls.map((pr) => ({ pr: pr.number, minutes: Math.round((Date.parse(pr.mergedAt) - Date.parse(pr.createdAt)) / 60_000) }));
  const minutes = sortedNumbers(rows.map((r) => r.minutes));
  return {
    status: "ok",
    mergedPrs: rows.length,
    truncated: rows.length >= GH_LIMIT,
    p50Minutes: percentile(minutes, 0.5),
    p95Minutes: percentile(minutes, 0.95),
    slowest: rows.sort((a, b) => b.minutes - a.minutes || a.pr - b.pr).slice(0, TOP),
  };
}

// Flaky = one run failed and a rerun of that same run passed: same commit and event. Two separate runs on one
// commit don't count, because the pull request's text or its base may have changed between them.
async function flakeRate(repo, nowMs) {
  const since = isoSeconds(nowMs - CI_WINDOW_HOURS * 3_600_000);
  const list = (status) => gh(["run", "list", "--repo", repo, "--status", status, "--created", `>=${since}`,
    "--limit", String(GH_LIMIT), "--json", "databaseId,attempt,workflowName"]);
  const [failed, passed] = await Promise.all([list("failure"), list("success")]);
  const reruns = passed.filter((r) => r.attempt > 1);
  const looked = await Promise.all(reruns.slice(0, MAX_RERUN_LOOKUPS).map(async (r) => {
    const before = await gh(["api", `repos/${repo}/actions/runs/${r.databaseId}/attempts/${r.attempt - 1}`]);
    return before.conclusion === "failure" ? r : null;
  }));
  const flaky = looked.filter(Boolean);

  const workflows = new Map();
  const of = (r) => {
    const name = safeName(r.workflowName);
    if (!workflows.has(name)) workflows.set(name, { workflow: name, runs: 0, flakyRuns: 0 });
    return workflows.get(name);
  };
  for (const r of [...failed, ...passed]) of(r).runs += 1;
  for (const r of flaky) of(r).flakyRuns += 1;
  const rows = [...workflows.values()];
  const runs = failed.length + passed.length;
  const percent = (part, whole) => (whole ? round((part / whole) * 100) : null);
  return {
    status: "ok",
    windowHours: CI_WINDOW_HOURS,
    truncated: failed.length >= GH_LIMIT || passed.length >= GH_LIMIT || reruns.length > MAX_RERUN_LOOKUPS,
    runs,
    failedRuns: failed.length,
    flakyRuns: flaky.length,
    flakeRatePercent: percent(flaky.length, runs),
    flakyWorkflows: rows.filter((w) => w.flakyRuns > 0)
      .map((w) => ({ ...w, flakeRatePercent: percent(w.flakyRuns, w.runs) }))
      .sort((a, b) => b.flakyRuns - a.flakyRuns || a.workflow.localeCompare(b.workflow)).slice(0, TOP),
  };
}

async function ledgerRows(ledger, sql) {
  const { stdout } = await run("sqlite3", ["-batch", "-init", "/dev/null", "-readonly", "-json", "-cmd", ".timeout 2000", ledger, sql],
    { encoding: "utf8", maxBuffer: 32 * 1024 * 1024, timeout: 20_000 });
  return stdout.trim() ? JSON.parse(stdout) : [];
}

// A launch belongs to the pull request opened from its own branch, else to the primary pull request of the card it is
// linked to. Each launch counts once. session.usage holds running totals, so only a launch's last sample counts.
async function tokenBurn(repo, pulls, ledger) {
  const [usage, sessions, bound] = await Promise.all([
    ledgerRows(ledger, `SELECT json_extract(payload_json, '$.launchId') AS launch, json_extract(payload_json, '$.inputTokens') AS input,
      json_extract(payload_json, '$.cacheReadTokens') AS cached, json_extract(payload_json, '$.outputTokens') AS output
      FROM events WHERE seq IN (SELECT max(seq) FROM events WHERE type = 'session.usage' GROUP BY json_extract(payload_json, '$.launchId'))`),
    ledgerRows(ledger, `SELECT json_extract(payload_json, '$.card') AS card, json_extract(payload_json, '$.reference') AS reference
      FROM events WHERE type = 'board.card.linked' AND json_extract(payload_json, '$.kind') = 'session' ORDER BY seq`),
    ledgerRows(ledger, `SELECT json_extract(payload_json, '$.card') AS card, json_extract(payload_json, '$.primaryPr') AS pr
      FROM events WHERE type = 'board.card.pr.bound' ORDER BY seq`),
  ]);

  const cardPull = new Map(bound.map((b) => [b.card, String(b.pr ?? "").toLowerCase()]));
  const launchPull = new Map();
  for (const s of sessions) {
    const launch = LAUNCH_RE.exec(s.reference ?? "")?.[0];
    const [name, number] = (cardPull.get(s.card) ?? "").split("#");
    if (launch && name === repo.toLowerCase()) launchPull.set(launch, Number(number));
  }
  for (const pr of pulls) {
    const launch = LAUNCH_RE.exec(pr.headRefName ?? "")?.[0];
    if (launch) launchPull.set(launch, pr.number);
  }

  const merged = new Set(pulls.map((pr) => pr.number));
  const burn = new Map();
  for (const u of usage) {
    const pr = launchPull.get(u.launch);
    if (!merged.has(pr)) continue;
    const row = burn.get(pr) ?? { pr, freshTokens: 0, cacheReadTokens: 0, launches: 0 };
    row.freshTokens += Math.max(0, (u.input ?? 0) - (u.cached ?? 0)) + (u.output ?? 0);
    row.cacheReadTokens += u.cached ?? 0;
    row.launches += 1;
    burn.set(pr, row);
  }
  const rows = [...burn.values()].sort((a, b) => b.freshTokens - a.freshTokens || a.pr - b.pr);
  const fresh = sortedNumbers(rows.map((r) => r.freshTokens));
  return {
    status: "ok",
    mergedPrs: merged.size,
    prsWithUsage: rows.length,
    p50FreshTokens: percentile(fresh, 0.5),
    p95FreshTokens: percentile(fresh, 0.95),
    totalFreshTokens: fresh.reduce((sum, n) => sum + n, 0),
    costliest: rows.slice(0, TOP),
  };
}

const EMPTY = {
  cycle: { mergedPrs: null, p50Minutes: null, p95Minutes: null, slowest: [] },
  ci: { windowHours: CI_WINDOW_HOURS, runs: null, flakyRuns: null, flakeRatePercent: null, flakyWorkflows: [] },
  tokens: { mergedPrs: null, prsWithUsage: null, p50FreshTokens: null, p95FreshTokens: null, totalFreshTokens: null, costliest: [] },
};

/** Collects the three metrics. `windowHours` covers merged pull requests; CI runs always cover the last 48 hours. */
export async function collectPrMetrics({ repoDir, sindriHome, windowHours, nowMs = Date.now() }) {
  const none = (key, status) => ({ status, ...EMPTY[key] });
  const repo = githubRepo(repoDir);
  if (!repo) return { windowHours, cycle: none("cycle", "skipped"), ci: none("ci", "skipped"), tokens: none("tokens", "skipped") };

  const settle = (key, promise) => promise.catch((error) => {
    if (error.code === "ENOENT" && error.path === "sqlite3") console.error("sqlite3 is missing: token use is skipped (install sqlite3)");
    return none(key, error.code === "ENOENT" ? "skipped" : "failed");
  });
  const pulls = mergedPulls(repo, nowMs - windowHours * 3_600_000);
  const ledger = join(sindriHome, "ledger.db");
  const hasLedger = statSync(ledger, { throwIfNoEntry: false })?.isFile() ?? false;
  const [cycle, ci, tokens] = await Promise.all([
    settle("cycle", pulls.then(cycleTime)),
    settle("ci", flakeRate(repo, nowMs)),
    settle("tokens", pulls.then((rows) => (hasLedger ? tokenBurn(repo, rows, ledger) : none("tokens", "skipped")))),
  ]);
  return { windowHours, cycle, ci, tokens };
}
