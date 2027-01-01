#!/usr/bin/env node
// node scripts/perf-sweep-probe.mjs --json [--state-dir DIR] [--sindri-home DIR]
//   [--with-lane-budgets | --skip-lane-budgets]
// Regressions are data (exit 0). An incomplete probe takes command_gate's failed edge.
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, statSync } from "node:fs";
import { homedir, tmpdir } from "node:os";
import { basename, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";

const windowHours = 48;
const scripts = fileURLToPath(new URL(".", import.meta.url));

function heavyWaits(stateDir) {
  const path = join(stateDir, "locks", "heavy-waited.log");
  const now = Math.floor(Date.now() / 1000);
  const waits = [];
  let log;
  try {
    log = readFileSync(path, "utf8");
  } catch (error) {
    if (error.code !== "ENOENT") throw error;
    log = "";
  }
  // heavy.sh retains completed waits by end time and only prunes on a new wait.
  for (const line of log.split(/\r?\n/)) {
    const match = /^(\d+) (\d+) (.+)$/.exec(line);
    if (!match) continue;
    const start = Number(match[1]);
    const end = Number(match[2]);
    if (start > end || end > now || end < now - windowHours * 3600) continue;
    waits.push({ seconds: end - start, repo: basename(match[3]).slice(0, 100) });
  }
  waits.sort((a, b) => a.seconds - b.seconds);
  const percentile = p => waits[Math.ceil(waits.length * p) - 1]?.seconds ?? 0;
  return {
    sampleCount: waits.length,
    heavyWaitP50Sec: percentile(0.5),
    heavyWaitP95Sec: percentile(0.95),
    heavyWaitMaxSec: waits.at(-1)?.seconds ?? 0,
    longestWaits: waits.slice(-5).reverse(),
  };
}

const queries = {
  "ledger.db": ["SELECT seq, type FROM events WHERE seq > ?"],
  "views.db": [
    "SELECT key FROM view_board_cards WHERE board = ?",
    "SELECT key FROM view_board_bindings WHERE board = ?",
  ],
};

function queryPlans(home) {
  const scans = [];
  const checked = [];
  const deadline = Date.now() + 9000;
  for (const [name, statements] of Object.entries(queries)) {
    const source = resolve(home, name);
    if (!statSync(source, { throwIfNoEntry: false })) continue;
    step = "backing up " + name;
    const dir = mkdtempSync(join(tmpdir(), "perf-sweep-"));
    // Use a fixed .backup target in a private directory. No paths enter SQLite shell commands.
    function sqlite(database, command) {
      const timeout = deadline - Date.now();
      if (timeout <= 0) throw new Error("SQLite probe timed out");
      return execFileSync("sqlite3", [
        "-batch", "-init", "/dev/null", "-readonly", "-cmd", ".timeout 2000", database, command,
      ], { cwd: dir, encoding: "utf8", stdio: "pipe", timeout });
    }
    try {
      sqlite(source, ".backup snapshot.db");
      step = "checking query plans for " + name;
      // Only the finished backup is immutable. It needs no WAL side files to open read-only.
      for (const query of statements) {
        const plan = sqlite("file:snapshot.db?immutable=1", "EXPLAIN QUERY PLAN " + query);
        if (/\bSCAN\b/.test(plan)) scans.push(query);
        else if (!/\bSEARCH\b/.test(plan)) throw new Error("Unknown SQLite plan");
      }
      checked.push(name);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  }
  return { checked, scans };
}

function laneBudgets() {
  const heavy = join(scripts, "heavy.sh");
  step = "Release build";
  execFileSync(heavy, ["--expensive", "dotnet", "build", "AgenticWorkflow.slnx", "-c", "Release"],
    { stdio: "ignore" });
  step = "test lane budgets";
  const output = execFileSync(heavy, [
    "--expensive", process.execPath, join(scripts, "ci/lane-budgets.mjs"), "--root", process.cwd(),
  ], { encoding: "utf8", stdio: "pipe", maxBuffer: 16 * 1024 * 1024 });
  // Both plain and GitHub Actions warnings exit zero. Drop the trailing rerun command.
  const warnings = output.split(/\r?\n/).filter(line => /\bLANE-PKG-001\b/.test(line));
  const lanes = warnings.slice(0, 20).map(line =>
    line.match(/LANE-PKG-001 [\w.()-]+ (?:unit|integration) lane: [\d.]+ s, limit [\d.]+ s/)?.[0] ?? "LANE-PKG-001");
  return { count: warnings.length, lanes };
}

let step = "arguments";
try {
  const { values } = parseArgs({ options: {
    json: { type: "boolean" },
    "state-dir": { type: "string" },
    "sindri-home": { type: "string" },
    "with-lane-budgets": { type: "boolean" },
    "skip-lane-budgets": { type: "boolean" },
  } });
  if (values["with-lane-budgets"] && values["skip-lane-budgets"]) throw new Error("Conflicting lane flags");
  const stateDir = values["state-dir"] || process.env.AW_STATE_DIR || join(homedir(), ".agentic-workflow");
  const home = values["sindri-home"] || process.env.AW_SINDRI_HOME || join(stateDir, "sindri-app");

  step = "heavy wait log";
  const { longestWaits, ...waits } = heavyWaits(stateDir);
  step = "SQLite backup or query plan";
  const { checked, scans } = queryPlans(home);
  const budgets = values["with-lane-budgets"] ? laneBudgets() : null;
  const laneOverBudget = budgets?.count ?? 0;
  console.log(JSON.stringify({
    regressions: Number(waits.heavyWaitP95Sec > 120) + scans.length + laneOverBudget,
    windowHours, ...waits, laneOverBudget, fullTableScans: scans.length,
    sqliteStatus: checked.length ? "checked" : "skipped",
    details: { longestWaits, checked, scans, lanes: budgets?.lanes ?? null },
  }));
} catch (error) {
  // The workflow forwards stderr. Child diagnostics can contain local paths and test output.
  console.error("perf-sweep: failed at " + step + " (" + (error.code ?? error.status ?? "invalid input") + ")");
  process.exitCode = 1;
}
