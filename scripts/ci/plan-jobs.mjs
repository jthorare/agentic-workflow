#!/usr/bin/env node
// scripts/ci/plan-jobs.mjs — which of ci.yml's optional jobs a run needs, and how its C# tests are split over runners.
//
//   bash scripts/ci/changed-areas.sh ... | node scripts/ci/plan-jobs.mjs [--root DIR]
//
// It reads the outputs of changed-areas.sh on stdin and prints two more:
//   jobs=["dotnet-tests", ...]                   the optional jobs that must run. Any other optional job is skipped, and `CI result` takes
//                                                a skip only for a job that is not in this list
//   shards=[{"name": "ui", "projects": "...", "filter": ""}]   the matrix of dotnet-tests: each test project of the run in one shard, or
//                                                in the two halves of SPLIT, whose filters leave out nothing and overlap nowhere
// Each shard builds what it tests, so none waits for another job. Exit: 0 answered, 1 an output is missing or the tree can't be read.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

// The slow test projects, grouped so that each shard takes 5 to 9 minutes on a GitHub runner, its build included (runs 53270551688 and
// 53272905049). Every other project, a new one too, goes to `others`.
const SHARDS = {
  ui: ["Aw.Sindri.Ui.Tests"],
  phone: ["Aw.Sindri.Ui.Phone.Tests"],
  "frames-shell": ["Aw.Sindri.Ui.Frames.Shell.Tests", "Aw.Sindri.Ui.Controls.Tests"],
  "frames-panels": ["Aw.Sindri.Ui.Frames.Panels.Tests"],
  "frames-pages": ["Aw.Sindri.Ui.Frames.Pages.Tests", "Aw.Sindri.Ui.Frames.Workflows.Tests"],
};
// One project on two runners: the first runs these namespaces, and the second every test that is not in them, so a new or renamed namespace
// can't fall between the two. They hold half of the test time. On one runner the shard took 9 to 12 minutes.
const SPLIT = { name: "sindri", project: "Aw.Sindri.Tests", namespaces: ["ApiGoldens", "ContextCalls", "Launch"] };
// Their smokes run in dotnet-hooks, which needs the published programs.
const HOOK_PACKAGES = ["Hooks", "Judge"];
const NEEDED = ["dotnet_full", "projects", "aot_packages", "judge_hooks", "sandbox", "tool_suites", "scaffold"];

const here = path.dirname(fileURLToPath(import.meta.url));
const at = process.argv.indexOf("--root");
const root = at < 0 ? path.join(here, "../..") : process.argv[at + 1];
const words = (text) => text.split(" ").filter(Boolean);

function everyTestProject() {
  const answer = execFileSync(process.execPath, [path.join(here, "affected-projects.mjs"), "--root", root, "--files", "-", "--json"],
    { input: "", encoding: "utf8", env: { ...process.env, AW_CI_FULL_SOLUTION: "1" } });
  return JSON.parse(answer).projects;
}

const out = Object.fromEntries(fs.readFileSync(0, "utf8").split("\n").filter((line) => line.includes("="))
  .map((line) => [line.slice(0, line.indexOf("=")), line.slice(line.indexOf("=") + 1)]));
const missing = NEEDED.filter((key) => out[key] === undefined);
if (missing.length > 0) {
  console.error(`plan-jobs: no ${missing.join(", ")} on stdin`);
  process.exit(1);
}

const on = (key) => out[key] === "true";
const projects = on("dotnet_full") ? everyTestProject() : words(out.projects);
const splitProject = projects.find((project) => path.posix.basename(project) === SPLIT.project);
const patterns = SPLIT.namespaces.map((name) => `${SPLIT.project}.${name}*`).join(" ");
const halves = splitProject === undefined ? [] : ["--filter-namespace", "--filter-not-namespace"]
  .map((option, i) => ({ name: `${SPLIT.name}-${i + 1}`, projects: splitProject, filter: `${option} ${patterns}` }));
const shardOf = (project) => Object.keys(SHARDS).find((name) => SHARDS[name].includes(path.posix.basename(project))) ?? "others";
const shards = [...halves, ...[...Object.keys(SHARDS), "others"]
  .map((name) => ({ name, projects: projects.filter((project) => project !== splitProject && shardOf(project) === name).join(" "), filter: "" }))
  .filter((shard) => shard.projects !== "")];
const sandboxed = on("judge_hooks") || on("sandbox");
const jobs = [
  ["dotnet-tests", shards.length > 0],
  ["dotnet-hooks", sandboxed || on("tool_suites")],
  ["dotnet-sandbox", sandboxed],
  ["dotnet-aot", on("dotnet_full") || words(out.aot_packages).some((name) => !HOOK_PACKAGES.includes(name))],
  ["scaffold", on("scaffold")],
].filter(([, needed]) => needed).map(([name]) => name);
console.log(`jobs=${JSON.stringify(jobs)}\nshards=${JSON.stringify(shards)}`);
