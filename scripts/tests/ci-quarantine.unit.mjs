// Unit tests of scripts/ci/quarantine.mjs and quarantine-publish.mjs; scripts/tests/ci-quarantine.test.sh runs them.
// The publisher talks to a fake gh: a small GitHub that keeps its branches, pull requests and issues in one JSON file.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { CAP, History, carry, decide, filterArgs, guardProblems, isDenied, parseManifest, readReport, render } from "../ci/quarantine.mjs";
import { prBody } from "../ci/quarantine-publish.mjs";
import { checkPrDescription } from "../ci/pr-description.mjs";

const CI = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "ci");
const HOUR = 3_600_000;
const NOW = Date.parse("2027-01-20T12:00:00Z");
const T = "Aw.Foo.Tests.BarTests.Works";
const at = (ms) => new Date(ms).toISOString().replace(/\.\d+Z$/, "Z");
const entry = (name, { since = NOW - 24 * HOUR, days = 14, runs = [1, 2] } = {}) => ({ test: name, since: at(since), expires: at(since + days * 24 * HOUR), runs });

// One report every 6 hours, the last one an hour ago. Each test has a string, one letter per report: p passed, f failed, - not in it.
function history(tests) {
  const h = new History();
  const n = Math.max(...Object.values(tests).map((s) => s.length));
  for (let i = 0; i < n; i++) {
    const outcomes = new Map(Object.entries(tests).filter(([, s]) => (s[i] ?? "-") !== "-").map(([t, s]) => [t, s[i] === "f"]));
    h.add(1000 + i, NOW - HOUR - (n - 1 - i) * 6 * HOUR, outcomes);
  }
  return h;
}
const plan = (tests, entries = []) => decide(entries, history(tests), NOW);

test("two flaky failures in 7 days enter, one does not", () => {
  const two = plan({ [T]: "pfppfp" });
  assert.deepEqual(two.entered, [T]);
  assert.deepEqual(two.manifest.entries, [{ test: T, since: "2027-01-20T12:00:00Z", expires: "2027-02-03T12:00:00Z", runs: [1001, 1004] }]);
  assert.equal(two.changed, true);
  assert.deepEqual(parseManifest(render(two.manifest.entries)).problems, []);
  assert.equal(plan({ [T]: "ppppfp" }).changed, false);
});

test("a broken test is not a flaky one", () => {
  assert.deepEqual(plan({ [T]: "pffffff" }).entered, [], "still red");
  assert.deepEqual(plan({ [T]: "pfffffp" }).entered, [], "broken once, then fixed");
  assert.deepEqual(plan({ [T]: "ffpfp" }).entered, [], "a new test that never passed before its first failures");
  assert.deepEqual(plan({ [T]: "p-f-p-f-p" }).entered, [T], "a report without the test changes nothing");
});

test("a flaky failure counts for 7 days", () => {
  // 28 reports are 7 days: the first failure is older, and a later one keeps the green streak away
  assert.deepEqual(plan({ [T]: `pfp${"p".repeat(22)}pppfp` }).entered, []);
  assert.deepEqual(plan({ [T]: `pfp${"p".repeat(12)}pppfp` }).entered, [T]);
});

test("20 green runs in a row graduate, 19 do not, and a graduate does not come back at once", () => {
  assert.equal(plan({ [T]: `pfpf${"p".repeat(19)}` }, [entry(T)]).changed, false);
  const out = plan({ [T]: `pfpf${"p".repeat(20)}` }, [entry(T)]);
  assert.deepEqual(out.graduated, [{ test: T, runs: Array.from({ length: 20 }, (_, i) => 1004 + i) }]);
  assert.deepEqual(out.manifest.entries, []);
  assert.deepEqual(plan({ [T]: `pfpf${"p".repeat(20)}` }).entered, [], "its two failures are still in the window");
});

test("an entry ends after 14 days: out, or renewed when it still is flaky", () => {
  const old = entry(T, { since: NOW - 14 * 24 * HOUR });
  assert.deepEqual(plan({ [T]: "ppp" }, [old]).expired, [T]);
  assert.deepEqual(plan({ Other: "ppp" }, [old]).expired, [T], "a test that is gone leaves too");
  const renewed = plan({ [T]: "pfpfp" }, [old]);
  assert.deepEqual(renewed.renewed, [T]);
  assert.equal(renewed.manifest.entries[0].since, at(NOW));
  assert.deepEqual(filterArgs([old], NOW), [], "pull requests run it from its end on, merged or not");
  assert.deepEqual(filterArgs([entry(T)], NOW), ["--filter-not-method", T]);
});

test("the list has 15 places, the flakiest first, and nobody in it is pushed out", () => {
  const many = Object.fromEntries(Array.from({ length: CAP + 2 }, (_, i) => [`Aw.Foo.T${String(i).padStart(2, "0")}`, i % 2 ? "-pfpfp" : "pfpfp"]));
  many["Aw.Foo.T16"] = "pfpfpfp";
  const full = plan(many);
  assert.equal(full.manifest.entries.length, CAP);
  assert.ok(full.entered.includes("Aw.Foo.T16"));
  assert.deepEqual(full.capped, ["Aw.Foo.T14", "Aw.Foo.T15"]);
  const held = Array.from({ length: CAP }, (_, i) => entry(`Aw.Held.T${String(i).padStart(2, "0")}`));
  const none = plan({ [T]: "pfpfp" }, held);
  assert.deepEqual([none.changed, none.capped], [false, [T]]);
});

test("a run with more failed tests than places says nothing about one test", () => {
  const tests = Object.fromEntries(Array.from({ length: CAP + 1 }, (_, i) => [`Aw.Foo.T${i}`, "pfpfp"]));
  const h = history(tests);
  assert.deepEqual(h.broken, [1001, 1003]);
  assert.equal(decide([], h, NOW).changed, false);
});

test("a security test is never listed, filtered or accepted", () => {
  for (const t of ["Aw.Redaction.Tests.ScrubTests.X", "Aw.Architecture.Tests.Y.Z", "Aw.Sindri.Tests.Sandbox.Plan.A.B", "Aw.Sindri.Tests.Sandbox.Egress.A.B", "Aw.Sindri.Tests.BubblewrapSandboxTests.A", "Aw.LaneCap.Testing.A.B"]) {
    assert.ok(isDenied(t), t);
    const p = plan({ [t]: "pfpfp" });
    assert.deepEqual([p.entered, p.denied, p.changed], [[], [t], false]);
    assert.deepEqual(filterArgs([entry(t)], NOW), []);
    assert.match(parseManifest(render([entry(t)])).problems[0], /denylist/);
  }
  assert.ok(!isDenied(T));
});

test("a bad manifest is refused with its reason", () => {
  const bad = (entries, want) => assert.match(parseManifest(render(entries)).problems.join("\n"), want);
  assert.match(parseManifest("{").problems[0], /not JSON/);
  assert.match(parseManifest('{"version":2,"entries":[]}').problems[0], /version/);
  assert.match(parseManifest("null").problems[0], /version/);
  bad([entry("Aw.*")], /must match/);
  bad([entry("--results-directory")], /must match/);
  bad([entry(T, { days: 15 })], /at most 14 days/);
  bad([entry(T), entry(T)], /sorted/);
  bad([{ ...entry(T), note: "x" }], /nothing else/);
  bad([entry(T, { runs: ["1"] })], /run ids/);
  bad(Array.from({ length: CAP + 1 }, (_, i) => entry(`A.T${String(i).padStart(2, "0")}`)), /16 entries, at most 15/);
});

test("CTRF: the name is type and method, the rows of a [Theory] are one test, a skipped one is no result", () => {
  const row = (status, name, extra) => ({ status, name, extra });
  const seen = readReport({ results: { tests: [
    row("passed", "Shown(1)", { type: "Aw.Foo+Inner", method: "M" }), row("failed", "Shown(2)", { type: "Aw.Foo+Inner", method: "M" }), row("passed", "Shown(3)", { type: "Aw.Foo+Inner", method: "M" }),
    row("passed", "Aw.Bar.N(x: \"a(b)\")"), row("skipped", "Aw.Bar.Skipped"), row("passed", "a display name"),
  ] } });
  assert.deepEqual([...seen], [["Aw.Foo+Inner.M", true], ["Aw.Bar.N", false]]);
  assert.throws(() => readReport({}), /results.tests/);
});

test("waiting for a merge changes no date", () => {
  const next = plan({ [T]: "pfpfp" }).manifest.entries;
  const pending = [entry(T, { since: NOW - 6 * HOUR })];
  assert.deepEqual(carry(next, [], pending, NOW), pending);
  assert.deepEqual(carry(next, [], [entry(T, { since: NOW - 14 * 24 * HOUR })], NOW), next, "an ended one is not kept");
  const old = [entry(T, { since: NOW - 14 * 24 * HOUR })];
  assert.deepEqual(carry(next, old, old, NOW), next, "a renewal is not undone by main's own entry");
});

test("only the publisher App adds an entry; anybody may take one out", () => {
  const app = "quarantine-bot[bot]";
  const file = ".github/quarantine.json";
  const good = { before: [], after: [entry(T)], files: [file], author: app, actor: app, app, repo: "o/r", headRepo: "o/r", headRef: "ci/quarantine-sync" };
  assert.deepEqual(guardProblems(good), []);
  for (const wrong of [{ author: "jthorare" }, { actor: "jthorare" }, { app: "" }, { app: "", author: "", actor: "" }, { headRepo: "fork/r" }, { headRef: "feature" }, { files: [file, "src/a.cs"] }]) {
    assert.notDeepEqual(guardProblems({ ...good, ...wrong }), [], JSON.stringify(wrong));
  }
  const person = { author: "me", actor: "me", headRef: "fix/flake", files: [file, "src/a.cs"] };
  assert.deepEqual(guardProblems({ ...good, ...person, before: [entry(T)], after: [] }), []);
  assert.deepEqual(guardProblems({ ...good, ...person, before: [entry(T)], after: [entry(T)] }), []);
  assert.notDeepEqual(guardProblems({ ...good, ...person, before: [entry(T)], after: [entry(T, { since: NOW })] }), [], "a later end is a new entry");
  assert.notDeepEqual(guardProblems({ ...good, author: "me", actor: "me", after: [] }), [], "nobody else uses the App's branch");
});

// --- the publisher on the fake GitHub ---
const APP = "quarantine-bot[bot]";
const FAKE = `#!/usr/bin/env node
const fs = require("fs"), db = process.env.FAKE_DB, s = JSON.parse(fs.readFileSync(db, "utf8"));
const a = process.argv.slice(2), method = a[a.indexOf("-X") + 1], [route, q = ""] = a[a.indexOf("-X") + 2].replace("repos/o/r/", "").split("?");
const body = a.includes("--input") ? JSON.parse(fs.readFileSync(0, "utf8")) : null, query = new URLSearchParams(q);
if (method !== "GET") s.log.push(method + " " + route);
const end = (v) => { fs.writeFileSync(db, JSON.stringify(s)); if (v !== undefined) console.log(JSON.stringify(v)); process.exit(0); };
const miss = () => { fs.writeFileSync(db, JSON.stringify(s)); console.error("gh: Not Found (HTTP 404)"); process.exit(1); };
if (s.fail && (method + " " + route).startsWith(s.fail)) { fs.writeFileSync(db, JSON.stringify(s)); console.error("gh: HTTP 500"); process.exit(1); }
const sha = () => "c" + ++s.n;
let m;
if ((m = /^git\\/ref\\/heads\\/(.+)$/.exec(route))) s.refs[m[1]] ? end({ object: { sha: s.refs[m[1]] } }) : miss();
if (route.startsWith("contents/")) { const c = s.commits[query.get("ref")]; c && c.text !== null ? end({ content: Buffer.from(c.text).toString("base64") }) : miss(); }
if ((m = /^git\\/commits\\/(.+)$/.exec(route))) end({ tree: { sha: "tree-" + m[1] } });
if ((m = /^commits\\/(.+)$/.exec(route))) end({ author: { login: s.commits[m[1]].by } });
if (route === "git/trees") { const t = sha(); s.trees[t] = body.tree; end({ sha: t }); }
if (route === "git/commits") { const c = sha(); s.commits[c] = { text: s.trees[body.tree][0].content, by: ${JSON.stringify(APP)}, parents: body.parents, files: s.trees[body.tree].map((t) => t.path) }; end({ sha: c }); }
if (route === "git/refs") { s.refs[body.ref.replace("refs/heads/", "")] = body.sha; end({}); }
if ((m = /^git\\/refs\\/heads\\/(.+)$/.exec(route))) { if (method === "DELETE") { delete s.refs[m[1]]; end(); } s.refs[m[1]] = body.sha; end({}); }
if (route === "pulls" && method === "GET") end(s.pulls.filter((p) => p.state === "open"));
if (route === "pulls") { const p = { number: 100 + s.pulls.length, state: "open", html_url: "pr", ...body }; s.pulls.push(p); end(p); }
if ((m = /^pulls\\/(\\d+)$/.exec(route))) { Object.assign(s.pulls.find((p) => p.number == m[1]), body); end({}); }
if (route === "issues" && method === "GET") end(s.issues.filter((i) => i.state === "open"));
if (route === "issues") { s.issues.push({ number: 200 + s.issues.length, state: "open", user: { login: ${JSON.stringify(APP)} }, comments: [], ...body }); end({}); }
if ((m = /^issues\\/(\\d+)\\/comments$/.exec(route))) { s.issues.find((i) => i.number == m[1]).comments.push(body.body); end({}); }
if ((m = /^issues\\/(\\d+)$/.exec(route))) { Object.assign(s.issues.find((i) => i.number == m[1]), body); end({}); }
console.error("fake gh: unknown " + method + " " + route); process.exit(1);
`;

function github(t, mainList) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "aw-quarantine-test."));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  fs.writeFileSync(path.join(dir, "gh"), FAKE, { mode: 0o755 });
  const db = path.join(dir, "db.json");
  const read = () => JSON.parse(fs.readFileSync(db, "utf8"));
  const edit = (change) => { const s = read(); change(s); fs.writeFileSync(db, JSON.stringify(s)); };
  fs.writeFileSync(db, JSON.stringify({ n: 0, log: [], refs: { main: "m1" }, commits: { m1: { text: mainList && render(mainList), by: "me" } }, trees: {}, pulls: [], issues: [] }));
  const publish = (p) => {
    edit((s) => { s.log = []; });
    const r = spawnSync(process.execPath, [path.join(CI, "quarantine-publish.mjs"), "--repo", "o/r", "--app", APP],
      { encoding: "utf8", env: { ...process.env, PATH: `${dir}:${process.env.PATH}`, FAKE_DB: db, PLAN: typeof p === "string" ? p : JSON.stringify(p) } });
    return { ...r, ...read() };
  };
  return { publish, edit };
}
// The publisher reads the real clock, so these entries start now.
const live = (name, extra) => entry(name, { since: Math.floor(Date.now() / 1000) * 1000 - HOUR, ...extra });
const planOf = (entries, more = {}) => ({ renewed: [], graduated: [], manifest: { version: 1, entries }, ...more });

test("publish: a new entry opens one pull request and one issue, and the next run writes nothing", (t) => {
  const gh = github(t, []);
  const first = gh.publish(planOf([live(T)]));
  assert.equal(first.status, 0, first.stderr);
  const commit = first.commits[first.refs["ci/quarantine-sync"]];
  assert.deepEqual([commit.files, commit.parents], [[".github/quarantine.json"], ["m1"]]);
  assert.deepEqual(parseManifest(commit.text).entries[0].test, T);
  assert.deepEqual([first.pulls.length, first.pulls[0].head, first.pulls[0].base], [1, "ci/quarantine-sync", "main"]);
  assert.deepEqual(first.issues.map((i) => i.title), [`Flaky test: ${T}`]);
  const again = gh.publish(planOf([live(T, { since: Math.floor(Date.now() / 1000) * 1000 })]));
  assert.deepEqual([again.status, again.log], [0, []], "a later date alone moves nothing");
});

test("publish: the branch moves in one step, and a foreign commit on it is replaced", (t) => {
  const gh = github(t, []);
  gh.publish(planOf([live(T)]));
  const moved = gh.publish(planOf([live(T), live("Aw.Foo.Zed")]));
  assert.deepEqual(moved.log.filter((l) => l.includes("refs")), ["PATCH git/refs/heads/ci/quarantine-sync"]);
  assert.equal(moved.pulls.length, 1);
  gh.edit((s) => { s.commits[s.refs["ci/quarantine-sync"]].by = "jthorare"; });
  const replaced = gh.publish(planOf([live(T), live("Aw.Foo.Zed")]));
  assert.ok(replaced.log.includes("PATCH git/refs/heads/ci/quarantine-sync"));
});

test("publish: a graduate closes its issue with the links to 20 runs", (t) => {
  const e = live(T);
  const gh = github(t, [e]);
  gh.publish(planOf([e]));
  const runs = Array.from({ length: 20 }, (_, i) => 5000 + i);
  const out = gh.publish(planOf([], { graduated: [{ test: T, runs }] }));
  assert.equal(out.status, 0, out.stderr);
  assert.equal(out.issues[0].state, "closed");
  assert.equal(out.issues[0].comments[0].match(/actions\/runs\/50\d\d/g).length, 20);
  assert.deepEqual(parseManifest(out.commits[out.refs["ci/quarantine-sync"]].text).entries, []);
});

test("publish: when main is right, the pull request and its branch go, and so does a left issue", (t) => {
  const gh = github(t, []);
  gh.publish(planOf([live(T)]));
  const out = gh.publish(planOf([]));
  assert.deepEqual([out.pulls[0].state, out.refs, out.issues[0].state], ["closed", { main: "m1" }, "closed"]);
});

test("publish: somebody else's issue with the same title is left alone", (t) => {
  const gh = github(t, []);
  gh.edit((s) => s.issues.push({ number: 1, state: "open", title: `Flaky test: ${T}`, user: { login: "stranger" }, comments: [] }));
  const out = gh.publish(planOf([]));
  assert.deepEqual([out.issues[0].state, out.issues[0].comments], ["open", []]);
});

test("publish: an API error ends with 2, sends no write twice, and the next run finishes", (t) => {
  const gh = github(t, []);
  gh.edit((s) => { s.fail = "POST pulls"; });
  const bad = gh.publish(planOf([live(T)]));
  assert.equal(bad.status, 2);
  assert.equal(bad.log.filter((l) => l === "POST pulls").length, 1);
  gh.edit((s) => { s.fail = ""; });
  const good = gh.publish(planOf([live(T)]));
  assert.deepEqual([good.status, good.pulls.length, good.issues.length], [0, 1, 1]);
});

test("publish: a bad plan writes nothing", (t) => {
  const gh = github(t, []);
  for (const p of ["", "{}", JSON.stringify(planOf([entry("Aw.Redaction.Tests.X")])), JSON.stringify(planOf([live(T)], { graduated: [{ test: T, runs: ["x"] }] }))]) {
    const r = gh.publish(p);
    assert.deepEqual([r.status, r.log], [2, []], p);
  }
});

test("the pull request's text passes this repo's own description check and holds names, counts and links only", () => {
  const url = (id) => `https://github.com/o/r/actions/runs/${id}`;
  for (const [before, after] of [[[], [entry(T)]], [[entry(T)], []], [[entry(T)], [entry(T, { since: NOW }), entry("Aw.Foo.Zed")]]]) {
    assert.deepEqual(checkPrDescription({ body: prBody(before, after, url) }), []);
  }
});
