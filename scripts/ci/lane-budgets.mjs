#!/usr/bin/env node
// scripts/ci/lane-budgets.mjs — the per-package lane budget check (spec §4b.5,
// .agents/rules/csharp-testing.md "Lane budgets").
//
//   node scripts/ci/lane-budgets.mjs [--root DIR] [--configuration C] [--dotnet PATH] [--budget unit=S,integration=S]
//   node scripts/ci/lane-budgets.mjs --from-results DIR [--projects A,B] [--root DIR] [--budget unit=S,integration=S]
//
// --from-results runs no test: it reads the CTRF reports (*.ctrf) that `dotnet test --report-xunit-ctrf --results-directory DIR` wrote.
// CI uses it, so the lanes need no second build and test run. A project's time in a lane is the clock time in which at least one of
// that lane's tests ran: tests that run side by side count once. It leaves out the start of the test host. Every test project of the
// solution needs a report; --projects (names or paths) narrows that to the projects the run was for.
//
// --list-missing with it prints the projects without a report, one path per line, and checks nothing else (scripts/ci/lost-reports.sh).
//
// Without it, for every test project in AgenticWorkflow.slnx (a project named *.Tests, or *.Tests.<x>) and every
// budgeted lane, it times
//   dotnet test --project <test project> --no-build --configuration <C> --filter-trait "Lane=<lane>" --ignore-exit-code 8
// sums the wall clock per package (the deps.yaml package whose projectPrefix starts the project's name,
// longest wins; a test assembly no package owns, such as Aw.Architecture.Tests, is its own row, and so is a project listed in
// PROJECT_BUDGETS) and warns about a row at or over its lane's budget (owner, 2026-12-23: a slow run never blocks a pull request, a failed test does). Budgets: unit 10 s, integration 60 s, with the owner's per-package
// and per-project exceptions below; heavy has none and isn't run.
//
// The wall clock is the test run only: run it after the solution is built (CI's `dotnet build` step), so
// --no-build keeps compile time out of the budget. It includes each test host's start-up, which is part
// of what an agent waits for. --budget overrides the numbers (for this check's own tests); CI passes none.
//
// Rule ids: LANE-PKG-001 a package's lane at or over its budget (a warning, also shown on the GitHub run); LANE-PKG-002 a timed run
// failed (a red test, or any exit but 0 and 8), or, with --from-results, a report has a failed test, is missing or can't be read. Exit codes: 0 ok or only over budget, 1 a timed run failed, 2 a tool error. Node builtins only.

import { spawnSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { parseYaml } from "../deps/yaml.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const BUDGETS = { unit: 10, integration: 60 };
// Per-package exceptions to the lane budget, each an owner decision: SindriUi's headless Avalonia tests (real fonts, rendering)
// cannot run in 60 s on CI (owner, 2026-10-16). Sindri's integration lane is wait-bound on real Temporal servers: 120 s
// (owner, 2026-10-16: 63.7 s in CI after fail-fast + 8 threads). An explicit --budget for a lane overrides this table too.
// Raised by the owner on 2026-10-28 (q148, superseding q147's measured + 25%) to about twice the slowest main CI run seen, since
// the same lanes swing 35-80% between runs on GitHub's shared runners (run 40734081015 then 40747387454: Sindri unit 27.3 s then
// 48.4 s, SindriUi integration 224.7 s then 303.3 s, Context unit 9.66 s then 14.9 s). #1546 brings them back down.
// Sindri unit brought back down by the owner on 2026-10-30 (#1546) to the slowest of the last six main CI runs + 25%: 29.4 s
// (job 123538665909; the others 12.8-23.8 s) -> 37 s.
// SindriUi unit brought down on 2026-10-31 (#1546) by the same rule, after 8 test threads (#1801): the slowest of the 9 main CI
// runs since, 12.9 s (run 41224242504; the others 9.2-12.5 s), + 25% -> 17 s.
// Both integration lanes brought down on 2026-11-02 (#1546, owner q163) by the same rule, over the 10 green main CI runs
// 41215726914-41389389340: Sindri 130.2 s (run 41218010358; the others 104.2-129.2 s) -> 165 s, SindriUi 82.5 s
// (run 41224242504; the others 62-82.2 s) -> 105 s. Each limit is rounded up to a multiple of 5 s.
// Both integration lanes raised on 2026-11-12 (#2841): 15 of the 22 main CI runs from 2026-11-11 21:00Z to 2026-11-12 07:00Z
// went over 165 s / 105 s. The owner asked for about 185 s for Sindri, but 185 s was red on 2 of the 22 runs (192.4 s in run
// 43160828385, 189.6 s in run 43166096903). Meta picked the slowest run rounded up to 5 s: Sindri 192.4 s -> 195 s, SindriUi
// 129.2 s (run 43164688102) -> 130 s. This leaves no headroom, so the next slow CI box goes over it again.
const PACKAGE_BUDGETS = {
  SindriUi: { unit: 17, integration: 130 },
  Workshop: { unit: 5 },
  Sindri: { unit: 37, integration: 195 },
  Context: { unit: 30 },
};
// Per-test-project rows: a test project named here is measured as a row of its own (the row is the project's name) and kept out
// of its package's sum, with its own limits. For a package whose slow suites cannot fit one project's budget: Aw.Sindri.Engine.Tests
// holds the Temporal-bound suites split out of Aw.Sindri.Tests so that package's integration lane fits 120 s (owner, 2026-10-18).
// An explicit --budget for a lane overrides this table too. Raised by the owner on 2026-10-28 (q148, superseding q147) to about
// twice the slowest run seen (125.3 s in run 40734081015); #1546 brings it back down. Aw.Sindri.Ui.Controls.Tests and
// Aw.Sindri.Ui.Frames.Tests hold the view tests split out of Aw.Sindri.Ui.Tests (#1546, owner 2026-10-29: each its own row), so
// each runs on a headless UI thread of its own: 55 s and 69 s alone on a 4-core box, budgeted at about 3x that (CI runs these
// lanes 1.2-1.7x slower than a local run, and q148 allows twice the slowest CI run).
// Brought down on 2026-11-02 (#1546, owner q163) to the slowest of the same 10 green main CI runs as above + 25%, rounded up to
// 5 s: Aw.Sindri.Engine.Tests 85.3 s (run 41217292972) -> 110 s, Aw.Sindri.Ui.Frames.Tests 69.6 s (run 41218010358) -> 90 s,
// Aw.Sindri.Ui.Controls.Tests 43.4 s (run 41218010358) -> 55 s, under the 60 s default, so it gets the default. It stays listed so it
// stays a row of its own: unlisted, it would count toward SindriUi's sum.
// #3692: Aw.Sindri.Ui.Frames.Tests grew to 126 s, over its 90 s row, so suites moved to Aw.Sindri.Ui.Frames.Panels.Tests: the
// system panel, todo panel, clickable-state, overlay opener, Needs you, Linear-since card, whole map and context map suites.
// #2841: Home, Pages, Shell and Workflows also run on independent headless UI threads.
// #5561: Panels reached 141 s and Pages 91 s in CI, so the System page suites moved to Aw.Sindri.Ui.Frames.SystemPage.Tests and the
// Services card suites to Aw.Sindri.Ui.Frames.Services.Tests.
// Every frame assembly keeps the same 90 s integration limit.
const PROJECT_BUDGETS = {
  "Aw.Sindri.Engine.Tests": { integration: 110 },
  "Aw.Sindri.Ui.Controls.Tests": { integration: 60 },
  "Aw.Sindri.Ui.Frames.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Home.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Pages.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Panels.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Services.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Shell.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.SystemPage.Tests": { integration: 90 },
  "Aw.Sindri.Ui.Frames.Workflows.Tests": { integration: 90 },
};
const SOLUTION = "AgenticWorkflow.slnx";

class ToolError extends Error {}

function parseArgs(argv) {
  const opts = { root: path.resolve(HERE, "..", ".."), configuration: "Release", dotnet: "dotnet", budgets: { ...BUDGETS }, explicit: new Set(), results: null, projects: null, listMissing: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const value = () => {
      if (i + 1 >= argv.length) throw new ToolError(`${a} needs a value`);
      return argv[++i];
    };
    if (a === "--root") opts.root = path.resolve(value());
    else if (a === "--configuration") opts.configuration = value();
    else if (a === "--dotnet") opts.dotnet = value();
    else if (a === "--from-results") opts.results = path.resolve(value());
    else if (a === "--list-missing") opts.listMissing = true;
    else if (a === "--projects") opts.projects = value().split(",").map((p) => p.trim()).filter(Boolean);
    else if (a === "--budget") {
      for (const pair of value().split(",")) {
        const [lane, secs] = pair.split("=");
        if (!Object.hasOwn(BUDGETS, lane)) throw new ToolError(`--budget: unknown lane '${lane}' (lanes: ${Object.keys(BUDGETS).join(", ")})`);
        const n = Number(secs);
        if (!Number.isFinite(n) || n <= 0) throw new ToolError(`--budget: '${pair}' needs a positive number of seconds`);
        opts.budgets[lane] = n;
        opts.explicit.add(lane);
      }
    } else throw new ToolError(`unknown argument '${a}'`);
  }
  if (opts.projects && !opts.results) throw new ToolError("--projects needs --from-results");
  if (opts.listMissing && !opts.results) throw new ToolError("--list-missing needs --from-results");
  if (opts.projects?.length === 0) throw new ToolError("--projects names no project");
  return opts;
}

const nameOf = (project) => path.basename(project, ".csproj");

// The solution's test projects that --projects names, by project name or path.
function chosen(projects, wanted) {
  if (!wanted) return projects;
  const names = new Set(wanted.map((w) => nameOf(w.replaceAll("\\", "/"))));
  const unknown = [...names].filter((n) => !projects.some((p) => nameOf(p) === n));
  if (unknown.length > 0) throw new ToolError(`--projects: not a test project of ${SOLUTION}: ${unknown.join(", ")}`);
  return projects.filter((p) => names.has(nameOf(p)));
}

// Test projects in the solution, as repo-relative paths. Only *.Tests projects run tests; *.Testing
// projects are test support (fakes, builders, contract bases) and have none.
function testProjects(root) {
  const sln = path.join(root, SOLUTION);
  if (!fs.existsSync(sln)) throw new ToolError(`${SOLUTION} not found under ${root}`);
  const paths = [...fs.readFileSync(sln, "utf8").matchAll(/<Project\b[^>]*\sPath="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/"));
  const tests = paths.filter((p) => /\.Tests(\.[^./]+)?\.csproj$/.test(path.basename(p))).sort();
  // Nothing timed is not a pass: a naming or solution-format drift must not turn the check off.
  if (tests.length === 0) throw new ToolError(`no *.Tests project in ${SOLUTION}; nothing to time`);
  return tests;
}

function packagesOf(root) {
  const file = path.join(root, "deps.yaml");
  if (!fs.existsSync(file)) throw new ToolError(`deps.yaml not found under ${root}`);
  let doc;
  try { doc = parseYaml(fs.readFileSync(file, "utf8")); } catch (e) { throw new ToolError(`deps.yaml: ${e.message}`); }
  return (doc.packages ?? []).filter((p) => p.projectPrefix);
}

// The package a project belongs to: the longest projectPrefix that starts its name (check-deps' rule).
function ownerOf(name, packages) {
  if (Object.hasOwn(PROJECT_BUDGETS, name)) return name;
  let best = null;
  for (const p of packages) {
    const pre = p.projectPrefix;
    if ((name === pre || name.startsWith(`${pre}.`)) && (!best || pre.length > best.projectPrefix.length)) best = p;
  }
  return best ? best.id : `(${name})`;
}

const commandFor = (opts, project, lane) => [
  "test", "--project", project, "--no-build", "--configuration", opts.configuration,
  "--filter-trait", `Lane=${lane}`, "--ignore-exit-code", "8",
];
const shown = (args) => `dotnet ${args.map((a) => (a.startsWith("Lane=") ? `"${a}"` : a)).join(" ")}`;

function time(opts, project, lane) {
  const args = commandFor(opts, project, lane);
  const t0 = process.hrtime.bigint();
  const r = spawnSync(opts.dotnet, args, { cwd: opts.root, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
  const secs = Number(process.hrtime.bigint() - t0) / 1e9;
  if (r.error) throw new ToolError(`could not run ${opts.dotnet}: ${r.error.message}`);
  return { secs, status: r.status ?? -1, output: `${r.stdout ?? ""}${r.stderr ?? ""}`, command: shown(args) };
}

// What a failed timed run shows (#6947): the first 20 failed tests, how many more there are, then the run's totals. The runner prints
// `failed <test> (<time>)` at the start of a line and indents that test's message and stack below it. A run with no failed test, no
// totals or an exit code other than 2 (a crash) shows its last 40 lines. The JSON log lines a host writes are left out: they hid the failed test (run 41368768064).
const SHOWN = { tests: 20, message: 15, stack: 5, tail: 40 };
export function failedLines(output, status) {
  const lines = output.replace(/\x1b\[[0-9;]*m/g, "").trim().split("\n").filter((l) => !/^\s*\|?\s*\{"timestamp"/.test(l));
  const shown = [];
  let failed = 0;
  for (let i = 0; i < lines.length; i++) {
    if (!/^failed \S.*\(\d[\w ]*\)\s*$/.test(lines[i])) continue;
    failed++;
    if (failed > SHOWN.tests) continue;
    let end = i + 1;
    while (end < lines.length && !/^\S/.test(lines[end])) end++;
    const body = lines.slice(i + 1, end).filter((l) => l.trim() !== "");
    const firstFrame = body.findIndex((l) => /^ {4,}at \S/.test(l));
    const messageEnd = firstFrame < 0 ? body.length : firstFrame;
    shown.push(lines[i], ...body.slice(0, Math.min(messageEnd, SHOWN.message)), ...body.slice(messageEnd, messageEnd + SHOWN.stack));
  }
  if (failed > SHOWN.tests) shown.push(`… and ${failed - SHOWN.tests} more failed tests`);
  const totals = lines.findLastIndex((l) => l.startsWith("Test run summary:"));
  return [...shown, ...(status === 2 && failed > 0 && totals >= 0 ? lines.slice(totals) : lines).slice(-SHOWN.tail)];
}

// The seconds covered by at least one [start, stop] interval (milliseconds).
function unionSeconds(intervals) {
  let total = 0;
  let end = -Infinity;
  for (const [start, stop] of [...intervals].sort((a, b) => a[0] - b[0])) {
    if (stop > end) { total += stop - Math.max(start, end); end = stop; }
  }
  return total / 1000;
}

// Every CTRF report in dir, as project name -> { lanes: lane -> intervals, failed: tests }, and the files that are no whole report.
// The report's own file name says nothing about the project; the suite's filePath is the test assembly.
function readReports(dir) {
  const reports = new Map();
  const unreadable = [];
  const files = fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => f.endsWith(".ctrf")).sort() : [];
  for (const file of files) {
    let results;
    try { results = JSON.parse(fs.readFileSync(path.join(dir, file), "utf8")).results; } catch { results = null; }
    const assembly = results?.extra?.suites?.[0]?.filePath;
    if (typeof assembly !== "string" || !Array.isArray(results.tests)) { unreadable.push(file); continue; }
    const name = path.basename(assembly, path.extname(assembly));
    if (!reports.has(name)) reports.set(name, { lanes: new Map(), failed: [] });
    const report = reports.get(name);
    for (const test of results.tests) {
      if (test.status === "failed") report.failed.push(test);
      if (!Number.isFinite(test.start) || !Number.isFinite(test.stop)) throw new ToolError(`${file}: ${test.name} has no start and stop time`);
      for (const lane of [test.labels?.Lane ?? []].flat()) {
        if (!report.lanes.has(lane)) report.lanes.set(lane, []);
        report.lanes.get(lane).push([test.start, test.stop]);
      }
    }
  }
  return { reports, unreadable };
}

// A report's failed tests, in the words of a failed timed run, cut to the same sizes.
function reportedFailures(name, failed) {
  const head = (text, n) => String(text ?? "").split("\n").filter((l) => l.trim() !== "").slice(0, n).map((l) => `  ${l}`);
  const lines = failed.slice(0, SHOWN.tests).flatMap((t) => [`failed ${t.name}`, ...head(t.message, SHOWN.message), ...head(t.trace, SHOWN.stack)]);
  if (failed.length > SHOWN.tests) lines.push(`… and ${failed.length - SHOWN.tests} more failed tests`);
  return [`LANE-PKG-002 ${name}: ${failed.length} failed test${failed.length === 1 ? "" : "s"}`, ...lines.map((l) => `    | ${l}`)];
}

// A package's limit for a lane: --budget, else the package's own exception, else the lane's budget.
const limitFor = (opts, pkg, lane) => (opts.explicit.has(lane) ? undefined : (PROJECT_BUDGETS[pkg] ?? PACKAGE_BUDGETS[pkg])?.[lane]) ?? opts.budgets[lane];

// Truncated, never rounded up, so a passing row just under its limit never prints the limit itself.
const fmt = (s) => {
  const digits = s < 10 ? 2 : 1;
  const f = 10 ** digits;
  return (Math.floor(s * f + 1e-9) / f).toFixed(digits).replace(/\.?0+$/, "") || "0";
};

// Which part of the solution the step summary's table covers.
function scopeLine(all, projects, packages) {
  if (projects.length === all.length) return `Scope: full-solution (${all.length} test projects)`;
  const owners = (list) => new Set(list.map((p) => ownerOf(nameOf(p), packages)));
  const ran = owners(projects);
  const skipped = [...owners(all)].filter((p) => !ran.has(p)).sort();
  return `Scope: affected (${projects.length} of ${all.length} test projects). Skipped packages: ${skipped.join(", ") || "none"}`;
}

export function main(argv, out = (l) => console.log(l)) {
  let opts;
  let all;
  let projects;
  let packages;
  let read = null;
  try {
    opts = parseArgs(argv);
    all = testProjects(opts.root);
    projects = chosen(all, opts.projects);
    packages = packagesOf(opts.root);
    if (opts.results) read = readReports(opts.results);
  } catch (e) {
    if (e instanceof ToolError) { console.error(`lane-budgets: ${e.message}`); return 2; }
    throw e;
  }

  const rows = new Map(); // `${pkg}\t${lane}` -> { pkg, lane, secs, projects: [{ project, secs, command }] }
  const failures = [];
  const warnings = [];
  if (read) {
    for (const file of read.unreadable) failures.push(`LANE-PKG-002 ${file}: not a whole CTRF report; its test host may have died while it wrote`);
    const expected = new Set(projects.map(nameOf));
    for (const name of read.reports.keys()) {
      if (!expected.has(name)) failures.push(`LANE-PKG-002 ${name}: has a report but is not in this run; empty the results folder before a run`);
    }
  }
  if (opts.listMissing) {
    for (const project of projects) if (!read.reports.has(nameOf(project))) out(project);
    return 0;
  }
  for (const project of projects) {
    const name = nameOf(project);
    const pkg = ownerOf(name, packages);
    const report = read?.reports.get(name);
    if (read && !report) failures.push(`LANE-PKG-002 ${name}: no test report in ${opts.results}; its test host crashed or never ran`);
    if (report?.failed.length > 0) failures.push(...reportedFailures(name, report.failed));
    for (const lane of Object.keys(opts.budgets)) {
      let run;
      try {
        run = read
          ? { secs: unionSeconds(report?.lanes.get(lane) ?? []), status: 0, command: shown(commandFor(opts, project, lane)) }
          : time(opts, project, lane);
      } catch (e) {
        if (e instanceof ToolError) { console.error(`lane-budgets: ${e.message}`); return 2; }
        throw e;
      }
      const key = `${pkg}\t${lane}`;
      if (!rows.has(key)) rows.set(key, { pkg, lane, secs: 0, projects: [] });
      const row = rows.get(key);
      row.secs += run.secs;
      row.projects.push({ project, secs: run.secs, command: run.command });
      if (run.status !== 0) {
        failures.push(`LANE-PKG-002 ${name} ${lane}: the timed run failed (exit ${run.status}); rerun: ${run.command}`);
        for (const l of failedLines(run.output, run.status)) failures.push(`    | ${l}`);
      }
    }
  }

  const sorted = [...rows.values()].sort((a, b) => a.pkg.localeCompare(b.pkg) || a.lane.localeCompare(b.lane));
  const width = Math.max(7, ...sorted.map((r) => r.pkg.length));
  const summary = ["| Package | Lane | Seconds | Limit | Projects |", "|---|---|---|---|---|"];
  for (const r of sorted) {
    const limit = limitFor(opts, r.pkg, r.lane);
    const over = r.secs >= limit;
    out(`${over ? "OVER" : "ok  "}  ${r.pkg.padEnd(width)}  ${r.lane.padEnd(11)}  ${fmt(r.secs)} s  limit ${fmt(limit)} s  (${r.projects.length} project${r.projects.length === 1 ? "" : "s"})`);
    summary.push(`| ${r.pkg} | ${r.lane} | ${fmt(r.secs)} | ${fmt(limit)} | ${r.projects.map((p) => `${path.basename(p.project, ".csproj")} ${fmt(p.secs)} s`).join(", ")} |`);
    if (over) {
      const slowest = [...r.projects].sort((a, b) => b.secs - a.secs)[0];
      warnings.push(`LANE-PKG-001 ${r.pkg} ${r.lane} lane: ${fmt(r.secs)} s, limit ${fmt(limit)} s (spec §4b.5). `
        + `Slowest project: ${path.basename(slowest.project, ".csproj")} ${fmt(slowest.secs)} s. `
        + `Fix: move slow tests to the integration or heavy lane, or speed them up; measure with: ${slowest.command}`);
    }
  }
  if (process.env.GITHUB_STEP_SUMMARY) {
    fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, `### Lane budgets per package\n\n${scopeLine(all, projects, packages)}\n\n${summary.join("\n")}\n\n`);
  }
  if (warnings.length > 0) {
    out("");
    for (const w of warnings) out(process.env.GITHUB_ACTIONS ? `::warning title=Over the lane budget::${w}` : `warning: ${w}`);
  }
  if (failures.length > 0) {
    out("");
    for (const f of failures) out(f);
    return 1;
  }
  if (warnings.length > 0) {
    out(`lane budgets: ${warnings.length} of ${sorted.length} package lanes over budget (a warning), every test passed (${projects.length} test projects)`);
    return 0;
  }
  out(`lane budgets: ${sorted.length} package lanes within budget (${projects.length} test projects)`);
  return 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  process.exitCode = main(process.argv.slice(2));
}
