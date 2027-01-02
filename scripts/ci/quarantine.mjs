#!/usr/bin/env node
// scripts/ci/quarantine.mjs — the flaky-test quarantine: which tests pull requests skip, decided from main's own test reports.
// Full description: docs/testing/quarantine.md. Model: specs/tla/FlakyQuarantine.
//
//   node scripts/ci/quarantine.mjs evaluate (--repo OWNER/NAME | --reports DIR) [--workflow FILE]... [--manifest FILE] [--now ISO] [--json]
//     Reads the main-ctrf reports of the last 14 days (--repo: with gh, needs GH_TOKEN) and prints what changes in the list.
//     --reports DIR reads DIR/reports.json ([{"run": 1, "at": "<ISO>", "dir": "<folder of *.ctrf>"}]) instead. Writes nothing.
//     --json: {quarantined[], entered[], renewed[], graduated[], expired[], denied[], capped[], filterArgs[], changed, manifest}
//   node scripts/ci/quarantine.mjs filter-args [--manifest FILE]
//     Prints the `dotnet test` arguments that leave the listed tests out, one per line, and a warning in the run's summary.
//   node scripts/ci/quarantine.mjs guard [--base REF] [--head REF] [--author L] [--actor L] [--app L] [--repo R] [--head-repo R] [--head-ref B]
//     Checks the manifest. With --base, a pull request may take entries out; only the publisher App may put one in.
//
// The rule (owner, readiness spec §4e B11): in after 2 flaky failures in 7 days, out after 20 green runs in a row.
// A flaky failure is a pass, then one or more failures, then a pass. A test that broke and stays red is not flaky.
// Exit codes: 0 ok, 1 a policy is broken (a bad manifest, an entry nobody may add, more flaky tests than places),
// 2 a report or the API can't be read, or a usage error; nothing is proposed then. Node builtins only.

import { execFile, execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { promisify } from "node:util";
import { pathToFileURL } from "node:url";
import { ToolError, requireFlagValue, resolveMergeBase } from "./guard-cli.mjs";

export const MANIFEST = ".github/quarantine.json";
export const BRANCH = "ci/quarantine-sync";
export const FLAKES = 2;
export const FLAKE_DAYS = 7;
export const GREEN_RUNS = 20;
export const TTL_DAYS = 14;
export const CAP = 15;
const ARTIFACT = "main-ctrf";
const DAY = 86_400_000;
const NAME = /^[A-Za-z0-9_.+]+$/;
// Security tests and the tests of the gate itself: a pull request never skips one, however flaky it is.
export const DENYLIST = ["Aw.Redaction.*", "Aw.Architecture.*", "*.Sandbox.*", "*.Egress.*", "*.Bubblewrap*", "Aw.LaneCap.*"];
const DENIED = DENYLIST.map((g) => new RegExp(`^${g.split("*").map((p) => p.replaceAll(".", "\\.")).join(".*")}$`, "i"));

export const isDenied = (test) => DENIED.some((re) => re.test(test));
const byTest = (a, b) => (a.test < b.test ? -1 : a.test > b.test ? 1 : 0);
const iso = (ms) => new Date(ms).toISOString().replace(/\.\d+Z$/, "Z");
const sameEntry = (a, b) => a.test === b.test && a.since === b.since && a.expires === b.expires && a.runs.join() === b.runs.join();
export const sameEntries = (a, b) => a.length === b.length && a.every((e, i) => sameEntry(e, b[i]));
export const render = (entries) => `${JSON.stringify({ version: 1, entries }, null, 2)}\n`;

// What is wrong with a manifest's text, one line each, and its entries when nothing is.
export function parseManifest(text) {
  let doc;
  try { doc = JSON.parse(text); } catch (e) { return { problems: [`not JSON: ${e.message}`], entries: [] }; }
  const keys = (o) => Object.keys(o).sort().join();
  if (doc === null || typeof doc !== "object" || keys(doc) !== "entries,version" || doc.version !== 1 || !Array.isArray(doc.entries)) {
    return { problems: ['want {"version": 1, "entries": [...]} and nothing else'], entries: [] };
  }
  const problems = [];
  const date = (s) => typeof s === "string" && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/.test(s) && !Number.isNaN(Date.parse(s)) && iso(Date.parse(s)) === s;
  doc.entries.forEach((e, i) => {
    if (e === null || typeof e !== "object" || keys(e) !== "expires,runs,since,test") { problems.push(`entry ${i}: want test, since, expires and runs, and nothing else`); return; }
    if (typeof e.test !== "string" || !NAME.test(e.test)) { problems.push(`entry ${i}: test must match ${NAME.source}`); return; }
    if (isDenied(e.test)) problems.push(`${e.test}: on the denylist (${DENYLIST.join(", ")}); pull requests always run it`);
    if (!date(e.since) || !date(e.expires)) problems.push(`${e.test}: since and expires must be UTC times like 2027-01-31T00:00:00Z`);
    else if (Date.parse(e.expires) <= Date.parse(e.since) || Date.parse(e.expires) - Date.parse(e.since) > TTL_DAYS * DAY) {
      problems.push(`${e.test}: expires must be after since, by at most ${TTL_DAYS} days`);
    }
    if (!Array.isArray(e.runs) || e.runs.length === 0 || e.runs.length > 20 || !e.runs.every((r) => Number.isSafeInteger(r) && r > 0)) {
      problems.push(`${e.test}: runs must list 1 to 20 run ids`);
    }
    if (i > 0 && doc.entries[i - 1]?.test >= e.test) problems.push(`${e.test}: entries must be sorted by test, each test once`);
  });
  if (doc.entries.length > CAP) problems.push(`${doc.entries.length} entries, at most ${CAP}`);
  return { problems, entries: problems.length > 0 ? [] : doc.entries };
}

// One CTRF report's outcome per test method. A [Theory]'s rows share type and method: one failed row fails the test.
export function readReport(doc, into = new Map()) {
  const tests = doc?.results?.tests;
  if (!Array.isArray(tests)) throw new ToolError("a report has no results.tests");
  for (const t of tests) {
    if (t.status !== "passed" && t.status !== "failed") continue;
    const { type, method } = t.extra ?? {};
    const name = type && method ? `${type}.${method}` : String(t.name ?? "").replace(/\(.*$/s, "");
    if (!NAME.test(name)) continue;
    if (t.status === "failed" || !into.has(name)) into.set(name, t.status === "failed");
  }
  return into;
}

// Every report's outcome per test, oldest first. One byte per test and report: 40 000 names times 300 reports would not fit as text.
export class History {
  constructor() { this.ids = new Map(); this.reports = []; this.broken = []; this.failed = new Set(); }

  add(run, at, outcomes) {
    const failures = [...outcomes].filter(([, failed]) => failed).map(([test]) => test);
    // More failed tests than the list has places: the run itself was broken (no disk, no server). It says nothing about one test.
    if (failures.length > CAP) { this.broken.push(run); return; }
    if (outcomes.size === 0) return;
    for (const test of outcomes.keys()) if (!this.ids.has(test)) this.ids.set(test, this.ids.size);
    const codes = new Uint8Array(this.ids.size);
    for (const [test, failed] of outcomes) codes[this.ids.get(test)] = failed ? 2 : 1;
    for (const test of failures) this.failed.add(test);
    this.reports.push({ run, at, codes });
  }

  of(test) {
    const id = this.ids.get(test);
    return id === undefined ? [] : this.reports.filter((r) => r.codes[id]).map((r) => ({ run: r.run, at: r.at, failed: r.codes[id] === 2 }));
  }

  failedTests() { return [...this.failed].sort(); }
}

export function measure(seen, now) {
  let passedBefore = false;
  let red = [];
  const flakes = [];
  let green = [];
  for (const r of seen) {
    if (r.failed) { red.push(r); green = []; continue; }
    if (red.length > 0 && passedBefore) flakes.push(red.at(-1));
    red = [];
    passedBefore = true;
    green.push(r.run);
  }
  const recent = flakes.filter((f) => f.at > now - FLAKE_DAYS * DAY);
  return { flakes: recent.length, runs: [...new Set(recent.map((f) => f.run))].slice(-20), streak: green.length, greenRuns: green.slice(-GREEN_RUNS) };
}

// The new list, from main's list and the reports. Pure: same input, same answer (Plans in the TLA+ model).
export function decide(entries, history, now) {
  const stats = new Map([...history.failedTests(), ...entries.map((e) => e.test)].map((t) => [t, measure(history.of(t), now)]));
  const flaky = (t) => stats.get(t).flakes >= FLAKES && stats.get(t).streak < GREEN_RUNS;
  const fresh = (test) => ({ test, since: iso(now), expires: iso(Date.parse(iso(now)) + TTL_DAYS * DAY), runs: stats.get(test).runs });
  const plan = { entered: [], renewed: [], graduated: [], expired: [], denied: [], capped: [] };
  const next = [];
  for (const e of entries) {
    const s = stats.get(e.test);
    if (s.streak >= GREEN_RUNS) plan.graduated.push({ test: e.test, runs: s.greenRuns });
    else if (Date.parse(e.expires) > now) next.push(e);
    else if (flaky(e.test)) { plan.renewed.push(e.test); next.push(fresh(e.test)); }
    else plan.expired.push(e.test);
  }
  const listed = new Set(entries.map((e) => e.test));
  const wanted = [...stats.keys()].filter((t) => !listed.has(t) && flaky(t));
  plan.denied = wanted.filter(isDenied).sort();
  const queue = wanted.filter((t) => !isDenied(t)).sort((a, b) => stats.get(b).flakes - stats.get(a).flakes || (a < b ? -1 : 1));
  const room = Math.max(0, CAP - next.length);
  plan.entered = queue.slice(0, room).sort();
  plan.capped = queue.slice(room);
  next.push(...plan.entered.map(fresh));
  next.sort(byTest);
  return { ...plan, manifest: { version: 1, entries: next }, changed: !sameEntries(next, entries) };
}

// An entry that is new compared with main keeps the dates it has in the open pull request, so waiting for a merge changes nothing.
export function carry(next, main, pending, now) {
  return next.map((e) => {
    if (main.some((m) => sameEntry(m, e))) return e;
    const open = pending.find((p) => p.test === e.test);
    const old = main.find((m) => m.test === e.test);
    return open && Date.parse(open.expires) > now && !(old && sameEntry(old, open)) ? open : e;
  });
}

// What a pull request skips now: an entry past its end runs again, merged or not.
export function filterArgs(entries, now) {
  const live = entries.filter((e) => Date.parse(e.expires) > now && !isDenied(e.test)).map((e) => e.test);
  return live.length > 0 ? ["--filter-not-method", ...live] : [];
}

// Who may change the list: anybody may take entries out; only the publisher App, from its own branch and with nothing else, may put one in.
export function guardProblems({ before, after, files, author, actor, app, repo, headRepo, headRef }) {
  const added = after.filter((e) => !before.some((b) => sameEntry(b, e)));
  const sync = headRef === BRANCH;
  if (added.length === 0 && !sync) return [];
  const why = sync ? `the branch ${BRANCH}` : `adding or changing an entry (${added.map((e) => e.test).join(", ")})`;
  const problems = [];
  if (!app) problems.push(`${why} is only for the publisher App, and none is set up (docs/testing/quarantine.md)`);
  else if (author !== app || actor !== app) problems.push(`${why} is only for ${app}; this pull request is by ${author || "?"}, last changed by ${actor || "?"}`);
  if (!sync || !repo || headRepo !== repo) problems.push(`${why} must come from ${BRANCH} in this repository`);
  if (files.some((f) => f !== MANIFEST)) problems.push(`${why} may change ${MANIFEST} only, not ${files.filter((f) => f !== MANIFEST).join(", ")}`);
  return problems;
}

// --- GitHub ---
const run = promisify(execFile);
const sleep = (ms) => new Promise((done) => { setTimeout(done, ms); });

// gh with up to 4 tries for a read that hit a rate limit, a 5xx or a dropped connection. A write is never sent twice.
export async function gh(args, { input, encoding = "utf8", waits = [5, 30, 120], write = input !== undefined } = {}) {
  for (let i = 0; ; i++) {
    try {
      const child = run("gh", args, { encoding, maxBuffer: 512 * 1024 * 1024 });
      if (input !== undefined) child.child.stdin.end(input);
      return (await child).stdout;
    } catch (e) {
      const text = String(e.stderr || e.message);
      if (write || i >= waits.length || !/rate limit|HTTP (429|5\d\d)|timeout|timed out|connection|EOF/i.test(text)) {
        throw Object.assign(new ToolError(`gh ${args.slice(0, 4).join(" ")}: ${text.trim().slice(0, 300)}`), { status: Number(/HTTP (\d{3})/.exec(text)?.[1] ?? 0) });
      }
      await sleep(waits[i] * 1000);
    }
  }
}

const jsonOf = (text, what) => { try { return JSON.parse(text); } catch { throw new ToolError(`${what}: not JSON`); } };

function readFolder(dir) {
  const outcomes = new Map();
  for (const f of fs.readdirSync(dir, { recursive: true }).filter((n) => n.endsWith(".ctrf")).sort()) {
    readReport(jsonOf(fs.readFileSync(path.join(dir, f), "utf8"), f), outcomes);
  }
  return outcomes;
}

// Main's reports, one at a time: a run's reports are about 50 MB unpacked, so each is read, reduced and deleted.
async function fetchHistory(repo, workflows, now, waits) {
  const history = new History();
  const pages = jsonOf(await gh(["api", "--paginate", "--slurp", `repos/${repo}/actions/artifacts?name=${ARTIFACT}&per_page=100`], { waits }), "the list of reports");
  const all = pages.flatMap((p) => p.artifacts ?? []);
  const recent = all.filter((a) => a.name === ARTIFACT && !a.expired && Date.parse(a.created_at) > now - TTL_DAYS * DAY && a.workflow_run?.head_branch === "main")
    .sort((a, b) => Date.parse(a.created_at) - Date.parse(b.created_at));
  for (const a of recent) {
    const r = jsonOf(await gh(["api", `repos/${repo}/actions/runs/${a.workflow_run.id}`], { waits }), `run ${a.workflow_run.id}`);
    // A fork's pull request can come from a branch named main: the event and the repository say whose code ran.
    if (r.head_branch !== "main" || !["push", "schedule"].includes(r.event) || r.head_repository?.full_name !== repo) continue;
    if (!workflows.some((w) => r.path === `.github/workflows/${w}`)) continue;
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), "aw-quarantine."));
    try {
      const zip = path.join(dir, "reports.zip");
      fs.writeFileSync(zip, await gh(["api", `repos/${repo}/actions/artifacts/${a.id}/zip`], { encoding: "buffer", waits }));
      try { execFileSync("unzip", ["-q", zip, "-d", path.join(dir, "out")], { stdio: ["ignore", "ignore", "pipe"] }); } catch (e) { throw new ToolError(`report ${a.id}: can't unpack it (${e.message})`); }
      history.add(r.id, Date.parse(a.created_at), readFolder(path.join(dir, "out")));
    } finally { fs.rmSync(dir, { recursive: true, force: true }); }
  }
  return history;
}

function readHistory(dir) {
  const history = new History();
  const list = jsonOf(fs.readFileSync(path.join(dir, "reports.json"), "utf8"), "reports.json");
  for (const r of [...list].sort((a, b) => Date.parse(a.at) - Date.parse(b.at))) history.add(r.run, Date.parse(r.at), readFolder(path.join(dir, r.dir)));
  return history;
}

// --- commands ---
const summary = (text) => { if (process.env.GITHUB_STEP_SUMMARY) fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${text}\n\n`); };

// mayBeEmpty: CI passes guard's flags as they are, empty outside a pull request or before the App exists.
function options(argv, flags, { mayBeEmpty = false } = {}) {
  const o = { workflow: [] };
  for (let i = 0; i < argv.length; i++) {
    const flag = argv[i].replace(/^--/, "");
    if (argv[i] === "--json" && flags.includes("json")) { o.json = true; continue; }
    if (!argv[i].startsWith("--") || !flags.includes(flag)) throw new ToolError(`unknown argument '${argv[i]}'`);
    if (flag === "workflow") o.workflow.push(requireFlagValue(argv, i, argv[i]));
    else o[flag] = mayBeEmpty ? argv[i + 1] ?? "" : requireFlagValue(argv, i, argv[i]);
    i++;
  }
  return o;
}

async function evaluate(argv) {
  const o = options(argv, ["repo", "reports", "workflow", "manifest", "now", "json", "retry-waits"]);
  if (!o.repo === !o.reports) throw new ToolError("evaluate needs --repo or --reports");
  const now = o.now ? Date.parse(o.now) : Date.now();
  if (Number.isNaN(now)) throw new ToolError("--now needs a time");
  const main = parseManifest(fs.readFileSync(o.manifest ?? MANIFEST, "utf8"));
  if (main.problems.length > 0) { for (const p of main.problems) console.error(`quarantine: ${p}`); return 1; }
  const waits = o["retry-waits"]?.split(",").map(Number);
  const history = o.repo ? await fetchHistory(o.repo, o.workflow.length > 0 ? o.workflow : ["main-watch.yml"], now, waits) : readHistory(o.reports);
  // No report is no evidence. Without this, a lost artifact would empty the list.
  if (history.reports.length === 0 && main.entries.length > 0) throw new ToolError("no report of main in the last 14 days; the list stays as it is");
  const plan = decide(main.entries, history, now);
  const quarantined = plan.manifest.entries.map((e) => e.test);
  const lines = [`${history.reports.length} reports of main read, ${history.broken.length} left out because more than ${CAP} tests failed in them.`];
  for (const [what, tests] of Object.entries({
    "In the list now": quarantined, Entered: plan.entered, Renewed: plan.renewed, "Out after 20 green runs": plan.graduated.map((g) => g.test),
    "Out at the end of its 14 days": plan.expired, "Flaky, but on the denylist": plan.denied, "Flaky, but the list is full": plan.capped,
  })) if (tests.length > 0) lines.push(`${what}: ${tests.join(", ")}`);
  summary(`### Flaky-test quarantine\n\n${lines.map((l) => `- ${l}`).join("\n")}`);
  if (o.json) console.log(JSON.stringify({ ...plan, quarantined, filterArgs: filterArgs(plan.manifest.entries, now) }));
  else for (const l of lines) console.log(l);
  return plan.capped.length > 0 ? 1 : 0;
}

function printFilterArgs(argv) {
  const o = options(argv, ["manifest", "now"]);
  const file = o.manifest ?? MANIFEST;
  const now = o.now ? Date.parse(o.now) : Date.now();
  // A missing or empty file lists nothing. A bad one skips nothing either: running too many tests is the safe side.
  const text = fs.existsSync(file) ? fs.readFileSync(file, "utf8") : "";
  if (text.trim() === "") return 0;
  const { problems, entries } = parseManifest(text);
  if (problems.length > 0) { console.error(`::warning title=Quarantine list not used::${problems[0]}. Every test runs.`); return 0; }
  const args = filterArgs(entries, now);
  if (args.length === 0) return 0;
  const tests = args.slice(1);
  console.log(args.join("\n"));
  console.error(`::warning title=Flaky tests skipped::${tests.length} quarantined: ${tests.join(", ")}`);
  summary(`### ${tests.length} flaky test${tests.length === 1 ? "" : "s"} skipped\n\nMain still runs them (docs/testing/quarantine.md).\n\n${tests.map((t) => `- \`${t}\``).join("\n")}`);
  return 0;
}

function guard(argv) {
  const o = options(argv, ["base", "head", "author", "actor", "app", "repo", "head-repo", "head-ref"], { mayBeEmpty: true });
  const git = (...args) => execFileSync("git", args, { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], maxBuffer: 64 * 1024 * 1024 });
  const at = (ref) => { const listed = git("ls-tree", "--name-only", ref, "--", MANIFEST).trim(); return listed ? git("show", `${ref}:${MANIFEST}`) : ""; };
  let text;
  let before = [];
  let files = [];
  try {
    if (o.base) {
      const head = o.head || "HEAD";
      const from = resolveMergeBase(process.cwd(), o.base, head);
      files = git("diff", "--name-only", "--no-renames", "-z", from, head).split("\0").filter(Boolean);
      text = at(head);
      const old = at(from);
      before = old ? parseManifest(old).entries : [];
    } else text = fs.existsSync(MANIFEST) ? fs.readFileSync(MANIFEST, "utf8") : "";
  } catch (e) { throw new ToolError(`git: ${String(e.stderr || e.message).trim()}`); }
  const now = text ? parseManifest(text) : { problems: [], entries: [] };
  const problems = [...now.problems];
  if (o.base && problems.length === 0) {
    problems.push(...guardProblems({ before, after: now.entries, files, author: o.author, actor: o.actor, app: o.app, repo: o.repo, headRepo: o["head-repo"], headRef: o["head-ref"] }));
  }
  for (const p of problems) console.log(`${MANIFEST}: ${p}`);
  if (problems.length === 0) console.log(`${MANIFEST}: ok (${now.entries.length} of ${CAP} entries)`);
  return problems.length > 0 ? 1 : 0;
}

export async function main(argv) {
  const commands = { evaluate, "filter-args": printFilterArgs, guard };
  try {
    if (!Object.hasOwn(commands, argv[0] ?? "")) throw new ToolError(`usage: quarantine.mjs ${Object.keys(commands).join("|")} [options]`);
    return await commands[argv[0]](argv.slice(1));
  } catch (e) {
    if (!(e instanceof ToolError) && e.code !== "ENOENT") throw e;
    console.error(`quarantine: ${e.message}`);
    return 2;
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) process.exitCode = await main(process.argv.slice(2));
