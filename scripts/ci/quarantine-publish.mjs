#!/usr/bin/env node
// scripts/ci/quarantine-publish.mjs — puts the plan of `quarantine.mjs evaluate --json` on GitHub: the pull request ci/quarantine-sync
// and one issue per listed test. quarantine.yml's publish job runs it with the publisher App's token (GH_TOKEN); nobody runs it by hand.
//
//   PLAN='<the plan>' node scripts/ci/quarantine-publish.mjs --repo OWNER/NAME --app '<slug>[bot]'
//
// The branch is moved only when the list on it has to change, so a waiting pull request is not rebuilt every 6 hours. The new commit
// is made first and the branch moves to it in one step. Every text is a fixed template around test names, counts and links to runs: no
// failure message and no log line, because those can hold anything a test printed.
// Exit codes: 0 done, 2 a bad plan or an API error (the next run picks up where this one stopped). Node builtins only.

import path from "node:path";
import { pathToFileURL } from "node:url";
import { ToolError, requireFlagValue } from "./guard-cli.mjs";
import { BRANCH, CAP, FLAKES, FLAKE_DAYS, GREEN_RUNS, MANIFEST, TTL_DAYS, carry, gh, parseManifest, render, sameEntries } from "./quarantine.mjs";

const PR_TITLE = "test: update the list of quarantined flaky tests";
const issueTitle = (test) => `Flaky test: ${test}`;
const rule = `A test enters after ${FLAKES} flaky failures in ${FLAKE_DAYS} days and leaves after ${GREEN_RUNS} green runs in a row or after ${TTL_DAYS} days.`;

export function prBody(before, after, runUrl) {
  const count = (n) => `${n} test${n === 1 ? "" : "s"}`;
  const added = after.filter((e) => !before.some((b) => b.test === e.test));
  const renewed = after.filter((e) => before.some((b) => b.test === e.test && b.since !== e.since));
  const removed = before.filter((b) => !after.some((e) => e.test === b.test));
  const entry = (e) => `- \`${e.test}\`, until ${e.expires}: ${e.runs.map(runUrl).join(" ")}`;
  const part = (title, rows) => (rows.length > 0 ? `\n${title}\n\n${rows.join("\n")}\n` : "");
  return `## What

Pull requests skip ${count(after.length)} after this, of at most ${CAP}: ${added.length} new, ${renewed.length} renewed, ${removed.length} removed.

## Why

Main's own test runs show which tests fail now and then.

## How

The quarantine workflow read main's test reports of the last ${TTL_DAYS} days and changed the list.

## Media

N/A: a list of test names.

<details>
<summary>Agent Notes</summary>

### Changes
${part("New, with the runs they failed in:", added.map(entry))}${part("Renewed, still flaky:", renewed.map(entry))}${part("Removed:", removed.map((e) => `- \`${e.test}\``))}
### Decisions

${rule} Main keeps running every test. Rules: docs/testing/quarantine.md.

</details>
`;
}

async function publish(plan, repo, app, now) {
  const api = async (method, route, body) => {
    const out = await gh(["api", "-X", method, `repos/${repo}/${route}`, ...(body ? ["--input", "-"] : [])], { input: body && JSON.stringify(body), write: method !== "GET" });
    return out.trim() ? JSON.parse(out) : null;
  };
  const maybe = async (route) => { try { return await api("GET", route); } catch (e) { if (e.status === 404) return null; throw e; } };
  const listAt = async (ref) => {
    const file = await maybe(`contents/${MANIFEST}?ref=${ref}`);
    return file ? parseManifest(Buffer.from(file.content, "base64").toString("utf8")).entries : [];
  };
  const runUrl = (id) => `https://github.com/${repo}/actions/runs/${id}`;

  const mainSha = (await api("GET", "git/ref/heads/main")).object.sha;
  const main = await listAt(mainSha);
  const branch = await maybe(`git/ref/heads/${BRANCH}`);
  const pending = branch ? await listAt(branch.object.sha) : [];
  const next = carry(plan.manifest.entries, main, pending, now);
  const check = parseManifest(render(next));
  if (check.problems.length > 0) throw new ToolError(`the plan is not a valid list: ${check.problems.join("; ")}`);
  const owner = repo.split("/")[0];
  const pr = (await api("GET", `pulls?state=open&base=main&head=${owner}:${BRANCH}`))[0];

  let moved = false;
  if (sameEntries(next, main)) {
    if (pr) await api("PATCH", `pulls/${pr.number}`, { state: "closed" });
    if (branch) await api("DELETE", `git/refs/heads/${BRANCH}`);
    console.log("main's list is right; no pull request needed");
  } else {
    // A commit of anybody else on the branch (the Update branch button, say) is replaced: the gate takes the App's own commits only.
    const tip = branch && (await api("GET", `commits/${branch.object.sha}`));
    if (!branch || !sameEntries(next, pending) || tip.author?.login !== app) {
      const tree = await api("POST", "git/trees", { base_tree: (await api("GET", `git/commits/${mainSha}`)).tree.sha, tree: [{ path: MANIFEST, mode: "100644", type: "blob", content: render(next) }] });
      const commit = await api("POST", "git/commits", { message: PR_TITLE, tree: tree.sha, parents: [mainSha] });
      if (branch) await api("PATCH", `git/refs/heads/${BRANCH}`, { sha: commit.sha, force: true });
      else await api("POST", "git/refs", { ref: `refs/heads/${BRANCH}`, sha: commit.sha });
      moved = true;
    }
    const body = prBody(main, next, runUrl);
    if (!pr) console.log(`opened ${(await api("POST", "pulls", { title: PR_TITLE, head: BRANCH, base: "main", body })).html_url}`);
    else if (moved) { await api("PATCH", `pulls/${pr.number}`, { body }); console.log(`updated ${pr.html_url}`); } else console.log(`${pr.html_url} waits unchanged`);
  }

  // Issues follow the list: one open issue per listed test. Only the App's own count, since anybody can open one with the same title.
  const open = new Map();
  for (let page = 1; ; page++) {
    const batch = await api("GET", `issues?state=open&creator=${encodeURIComponent(app)}&per_page=100&page=${page}`);
    for (const i of batch) if (!i.pull_request && i.user?.login === app && i.title.startsWith(issueTitle(""))) open.set(i.title, i.number);
    if (batch.length < 100) break;
  }
  for (const e of next) {
    const title = issueTitle(e.test);
    const number = open.get(title);
    open.delete(title);
    const facts = `\`${e.test}\` failed in between passes on main: ${e.runs.map(runUrl).join(" ")}\n\nPull requests skip it until ${e.expires} once ${BRANCH} is merged. ${rule}`;
    if (!number) await api("POST", "issues", { title, body: facts });
    else if (moved && plan.renewed.includes(e.test)) await api("POST", `issues/${number}/comments`, { body: `Renewed: still flaky.\n\n${facts}` });
  }
  for (const [title, number] of open) {
    const green = plan.graduated.find((g) => issueTitle(g.test) === title);
    const body = green
      ? `${GREEN_RUNS} green runs in a row on main:\n\n${green.runs.map((r) => `- ${runUrl(r)}`).join("\n")}`
      : `It no longer has ${FLAKES} flaky failures in ${FLAKE_DAYS} days, so pull requests run it again. A new issue opens when it flakes again.`;
    await api("POST", `issues/${number}/comments`, { body });
    await api("PATCH", `issues/${number}`, { state: "closed", state_reason: "completed" });
  }
}

function parsePlan(text) {
  let plan;
  try { plan = JSON.parse(text ?? ""); } catch { throw new ToolError("PLAN is not JSON"); }
  const { problems } = parseManifest(JSON.stringify(plan?.manifest ?? null));
  const names = (v) => Array.isArray(v) && v.every((t) => typeof t === "string");
  const graduated = Array.isArray(plan?.graduated) && plan.graduated.every((g) => typeof g?.test === "string" && Array.isArray(g.runs) && g.runs.every(Number.isSafeInteger));
  if (problems.length > 0 || !names(plan.renewed) || !graduated) throw new ToolError(`PLAN is not a plan of quarantine.mjs evaluate --json ${problems.join("; ")}`);
  return plan;
}

export async function main(argv) {
  try {
    const o = {};
    for (let i = 0; i < argv.length; i += 2) {
      if (!["--repo", "--app"].includes(argv[i])) throw new ToolError(`unknown argument '${argv[i]}'`);
      o[argv[i].slice(2)] = requireFlagValue(argv, i, argv[i]);
    }
    if (!/^[\w.-]+\/[\w.-]+$/.test(o.repo ?? "") || !/^[\w-]+\[bot\]$/.test(o.app ?? "")) throw new ToolError("usage: quarantine-publish.mjs --repo OWNER/NAME --app '<slug>[bot]'");
    await publish(parsePlan(process.env.PLAN), o.repo, o.app, Date.now());
    return 0;
  } catch (e) {
    if (!(e instanceof ToolError)) throw e;
    console.error(`quarantine-publish: ${e.message}`);
    return 2;
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) process.exitCode = await main(process.argv.slice(2));
