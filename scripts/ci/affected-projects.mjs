#!/usr/bin/env node
// scripts/ci/affected-projects.mjs — which C# test projects a change can reach. The one place that decides it: CI's `changes` job
// (through scripts/ci/changed-areas.sh) and, through scripts/ci/affected-tests.sh, test-branch.sh, main-watch.sh and verify-changed.sh.
//
//   node scripts/ci/affected-projects.mjs [--root DIR] (--base REF | --files FILE|-) [--graph-only] [--json]
//
//   --base         the changed files are `git diff --no-renames` from this commit to HEAD
//   --files        the changed files are this list, one path a line. `-` is stdin
//   --graph-only   only the build graph decides. Without it, a file that every build, or a test at run time, depends on also picks
//                  every project (CI_WIDE below). The local callers use it: a lock file must not start every suite on a laptop
//   --json         {mode: "full"|"affected", reason, projects: ["tests/X.Tests"], sandboxProjects: [...]}. Else one folder a line
//
// It follows ProjectReference, literal and $(MSBuildThisFileDirectory) Imports and linked files (Include="..\..."), from the
// *.Tests folders under tests/ to the changed projects. A change under src/ always adds Aw.Architecture.Tests, which reads sources.
// The project files are read as text: no entity is expanded, and a path that leaves the root is never opened.
// AW_CI_FULL_SOLUTION=1 picks every project. Exit: 0 answered, 1 the change or the tree can't be read, 2 usage.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

// A change to one of these can reach every project, whatever the references say.
const BUILD_WIDE = [/^Directory\./, /^global\.json$/, /^nuget\.config$/, /^\.editorconfig$/, /^BannedSymbols/, /\.slnx$/,
  /^tests\/fixtures\//, /^tests\/.*\.props$/, /^src\/.*\.props$/, /^src\/Aw\.Analyzers\//];
// CI also runs everything for these: what each package references, what each build restores or fetches, and the gate itself.
const CI_WIDE = [/(^|\/)packages\.lock\.json$/, /^deps\.yaml$/, /^scripts\/deps\//, /^binaries\.lock$/, /^scripts\/binaries-lock\.sh$/,
  /^scripts\/dotnet-verify-packages\.sh$/, /^CodeMetricsConfig\.txt$/, /^\.config\/dotnet-tools\.json$/, /^src\/Aw\.Kernel/,
  /^src\/Aw\.Generators\//, /^src\/Redaction\//, /^\.github\/(workflows\/ci\.yml$|actions\/)/, /^scripts\/ci\//, /^\.nvmrc$/];
// Files outside src/ and tests/ that a test reads at run time, so no project file names them.
const READ_AT_RUN_TIME = [
  [/^schemas\/packets\//, "tests/Aw.Packets.Tests"],
  [/^schemas\/evidence\//, "tests/Aw.Evidence.Tests"],
  [/^config\/lib\/(locks|heavy-config)\.sh$/, "tests/Aw.Evidence.Tests"],
  [/^templates\/workflows\//, "tests/Aw.Sindri.Tests"],
  [/^templates\/workflows\//, "tests/Aw.Sindri.Engine.Tests"],
];
const ARCHITECTURE = "tests/Aw.Architecture.Tests";
const SANDBOX_TESTS = path.join(path.dirname(fileURLToPath(import.meta.url)), "sandbox-tests.sh");

class Unreadable extends Error {}
class Usage extends Error {}

function parseArgs(argv) {
  const o = { root: process.cwd(), base: null, files: null, graphOnly: false, json: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--json") o.json = true;
    else if (a === "--graph-only") o.graphOnly = true;
    else if (["--root", "--base", "--files"].includes(a)) {
      const value = argv[++i];
      if (!value || (value.startsWith("-") && value !== "-")) throw new Usage(`${a} needs a value`);
      o[a.slice(2)] = value;
    } else throw new Usage(`unknown argument '${a}'`);
  }
  if ((o.base === null) === (o.files === null)) throw new Usage("want --base or --files");
  return o;
}

function changedFiles(o) {
  let text;
  try {
    text = o.files !== null
      ? fs.readFileSync(o.files === "-" ? 0 : o.files, "utf8")
      : execFileSync("git", ["-C", o.root, "diff", "--no-renames", "--name-only", "-z", o.base, "HEAD", "--"], { encoding: "utf8", maxBuffer: 1 << 28 });
  } catch (e) { throw new Unreadable(`cannot read the changed files: ${String(e.stderr || e.message).trim()}`); }
  return text.split(o.files === null ? "\0" : /\r?\n/).filter(Boolean);
}

// A path relative to the root, with `.` and `..` folded; null when it is absolute or climbs out.
function inside(raw) {
  const out = [];
  const text = raw.replaceAll("\\", "/");
  if (text.startsWith("/") || /^[A-Za-z]:/.test(text)) return null;
  for (const part of text.split("/")) {
    if (part === "" || part === ".") continue;
    if (part !== "..") out.push(part);
    else if (out.pop() === undefined) return null;
  }
  return out.join("/");
}

function choose(rootArg, files, { graphOnly, full }) {
  let root;
  try { root = fs.realpathSync(rootArg); } catch (e) { throw new Unreadable(e.message); }
  const list = (dir) => { try { return fs.readdirSync(path.join(root, dir)); } catch { return []; } };
  const projectFiles = (dir) => list(dir).filter((f) => f.endsWith(".csproj")).sort();
  const tests = list("tests").filter((d) => d.endsWith(".Tests") && projectFiles(`tests/${d}`).length > 0).map((d) => `tests/${d}`).sort();
  const all = (reason) => ({ mode: "full", reason, projects: tests });
  if (full) return all("AW_CI_FULL_SOLUTION is 1");

  const changed = new Set();
  const named = new Set();
  const wide = graphOnly ? BUILD_WIDE : [...BUILD_WIDE, ...CI_WIDE];
  for (const file of files) {
    if (inside(file) !== file) throw new Unreadable(`not a path inside the repository: ${file}`);
    if (wide.some((re) => re.test(file))) return all(file);
    for (const [re, project] of READ_AT_RUN_TIME) if (re.test(file) && tests.includes(project)) named.add(project);
    if (!/^(src|tests)\//.test(file)) continue;
    if (file.startsWith("src/") && tests.includes(ARCHITECTURE)) named.add(ARCHITECTURE);
    let dir = path.posix.dirname(file);
    while (dir !== "." && projectFiles(dir).length === 0) dir = path.posix.dirname(dir);
    if (dir === ".") {
      // A map for agents compiles into nothing.
      if (/(^|\/)(AGENTS|CLAUDE)\.md$/.test(file)) continue;
      return all(`${file} is in no project`);
    }
    changed.add(dir);
  }

  // The text of a file of the tree without its comments; empty when it is missing or a link that leaves the root.
  const read = (rel) => {
    try {
      const real = fs.realpathSync(path.join(root, rel));
      if (real !== root && !real.startsWith(root + path.sep)) return "";
      return fs.readFileSync(real, "utf8").replace(/<!--[\s\S]*?-->/g, "");
    } catch { return ""; }
  };
  const links = (dir, include) => {
    const glob = include.search(/[*?%]/);
    const at = inside(`${dir}/${glob < 0 ? include : include.slice(0, glob)}`);
    if (!at) return false;
    const folder = glob < 0 || /[\\/]$/.test(include.slice(0, glob));
    return files.some((f) => (folder ? f === at || f.startsWith(`${at}/`) : f.startsWith(at)));
  };
  const nodes = new Map();
  const node = (dir) => {
    if (nodes.has(dir)) return nodes.get(dir);
    const found = { hit: changed.has(dir), refs: new Set() };
    nodes.set(dir, found);
    const queue = projectFiles(dir).map((f) => `${dir}/${f}`);
    for (const seen = new Set(); queue.length > 0;) {
      const file = queue.shift();
      if (seen.has(file)) continue;
      seen.add(file);
      for (const [, tag, , value] of read(file).matchAll(/<(\w+)\b[^<>]*?\s(?:Include|Project)\s*=\s*(["'])(.*?)\2/gs)) {
        for (const item of value.split(";").map((v) => v.trim()).filter(Boolean)) {
          if (tag === "Import") {
            const at = inside(`${path.posix.dirname(file)}/${item.replace(/^\$\(MSBuildThisFileDirectory\)/, "")}`);
            if (at && !at.includes("$(")) queue.push(at);
          } else if (tag === "ProjectReference") {
            const at = inside(`${dir}/${item}`);
            if (at) found.refs.add(path.posix.dirname(at));
          } else if (item.startsWith("..") && links(dir, item)) found.hit = true;
        }
      }
    }
    return found;
  };
  const reached = (start) => {
    const seen = new Set([start]);
    for (const dir of seen) {
      const { hit, refs } = node(dir);
      if (hit) return true;
      for (const ref of refs) seen.add(ref);
    }
    return false;
  };
  const projects = tests.filter((t) => named.has(t) || reached(t));
  return { mode: "affected", reason: `${projects.length} of ${tests.length} test projects`, projects };
}

// The projects with a class that needs a real sandbox, from the list in sandbox-tests.sh.
function sandboxProjects(projects) {
  const script = fs.existsSync(SANDBOX_TESTS) ? fs.readFileSync(SANDBOX_TESTS, "utf8") : "";
  const listed = new Set([.../^classes='\n([\s\S]*?)^'/m.exec(script)?.[1].matchAll(/^(\S+) /gm) ?? []].map((m) => `tests/${m[1]}`));
  return projects.filter((p) => listed.has(p));
}

try {
  const o = parseArgs(process.argv.slice(2));
  const result = choose(o.root, changedFiles(o), { graphOnly: o.graphOnly, full: process.env.AW_CI_FULL_SOLUTION === "1" });
  if (o.json) console.log(JSON.stringify({ ...result, sandboxProjects: sandboxProjects(result.projects) }));
  else if (result.projects.length > 0) console.log(result.projects.join("\n"));
} catch (e) {
  if (!(e instanceof Usage) && !(e instanceof Unreadable)) throw e;
  console.error(`affected-projects: ${e.message}`);
  process.exitCode = e instanceof Usage ? 2 : 1;
}
