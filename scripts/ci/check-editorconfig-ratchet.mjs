#!/usr/bin/env node
// scripts/ci/check-editorconfig-ratchet.mjs — enforces the .editorconfig ratchet baseline and suppression guard
// (spec §4b.6; rules/engineering/csharp/ratchet-baseline-shrinks.yaml).
//
// Always checks structural invariants on root .editorconfig:
//   - sentinel `# ---- ratchet-baseline: generated entries only below this line ----` appears exactly once
//   - no per-file sections appear above the sentinel
//   - below the sentinel, only per-file sections and `dotnet_diagnostic.<ID>.severity` entries appear
//   - zero `AW1011` ratchet rows and zero protected security/correctness rule suppressions below the sentinel
//
// When --base <ref> is given, also compares base vs head across every tracked .editorconfig (excluding test fixtures):
//   - the ratchet baseline below the sentinel may ONLY shrink (never add a new file or diagnostic entry)
//   - any new or weakened suppression of protected security/correctness rules (CA2100, MA0009, AW1001, RS0030, CA5xxx,
//     SYSLIB1045, CA2000, CA2213, CA2025, RCS1229, MA0040, MA0042) fails everywhere
//   - any unauthorized new or weakened diagnostic suppression fails (explicitly allowlisting tests/.editorconfig
//     `AW1011 = none`, root `[**/Features/**/*Contracts.cs]` & `[**/*.Features/**/*Contracts.cs]` `MA0048 = none`,
//     root `[**/*ServiceCollectionExtensions*.cs]` `MA0051 = none`, and scaffolded Host/Infrastructure CA1031 /
//     Testing MA0182 project configs)
//
// Usage:
//   node scripts/ci/check-editorconfig-ratchet.mjs [--base <ref>] [--head <ref>] [--root <dir>] [--json]
//
// Exit codes: 0 ok, 1 violation(s), 2 usage or tool error. Node builtins only.

import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { pathToFileURL } from "node:url";

export const SENTINEL = "# ---- ratchet-baseline: generated entries only below this line ----";
const ZERO_SHA = "0000000000000000000000000000000000000000";

const PROTECTED_EXACT = new Set([
  "CA2100",
  "MA0009",
  "AW1001",
  "RS0030",
  "SYSLIB1045",
  "CA2000",
  "CA2213",
  "CA2025",
  "RCS1229",
  "MA0040",
  "MA0042",
]);

const SEVERITY_RANK = new Map([
  ["none", 0],
  ["silent", 1],
  ["suggestion", 2],
  ["default", 2],
  ["warning", 3],
  ["error", 4],
]);

class ToolError extends Error {}

export function isProtectedRule(diagId) {
  const id = diagId.toUpperCase();
  return PROTECTED_EXACT.has(id) || /^CA5[0-9]{3}$/.test(id);
}

function isWildcardSection(section) {
  return section.includes("*") || section.includes("?") || section.includes("{");
}

function stripInlineComment(line) {
  let quote = null;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (quote) {
      if (ch === quote) quote = null;
    } else if (ch === '"' || ch === "'") {
      quote = ch;
    } else if ((ch === "#" || ch === ";") && (i === 0 || /\s/.test(line[i - 1]))) {
      return line.slice(0, i).trim();
    }
  }
  return line.trim();
}

/**
 * Parses an .editorconfig file into structured entries with line numbers and above/below sentinel tracking.
 */
export function parseEditorConfig(text, { expectSentinel = false } = {}) {
  const lines = text.split("\n").map((l) => (l.endsWith("\r") ? l.slice(0, -1) : l));
  const sentinelLines = [];
  for (let i = 0; i < lines.length; i++) {
    if (lines[i].trim() === SENTINEL) sentinelLines.push(i + 1);
  }

  const sentinelIndex = sentinelLines.length === 1 ? sentinelLines[0] - 1 : -1;
  const aboveSections = [];
  const belowSections = [];
  const aboveDiagnostics = [];
  const belowDiagnostics = [];
  const belowNonDiagnostic = [];

  let section = null;
  for (let i = 0; i < lines.length; i++) {
    const lineNo = i + 1;
    const raw = lines[i];
    const trimmed = raw.trim();
    if (!trimmed || trimmed.startsWith("#") || trimmed.startsWith(";")) continue;

    const below = expectSentinel && sentinelIndex >= 0 && i > sentinelIndex;
    const secMatch = trimmed.match(/^\[(.*)\]$/);
    if (secMatch) {
      section = secMatch[1].trim();
      (below ? belowSections : aboveSections).push({ section, line: lineNo });
      continue;
    }

    const cleaned = stripInlineComment(raw);
    const kv = cleaned.match(/^([\w.\-]+)\s*[=:]\s*(.+)$/);
    if (!kv) {
      if (below) belowNonDiagnostic.push({ line: lineNo, text: cleaned });
      continue;
    }
    const key = kv[1].toLowerCase();
    const value = kv[2].trim().toLowerCase();
    const diag = key.match(/^dotnet_diagnostic\.([a-z0-9_]+)\.severity$/);
    if (diag) {
      const entry = { section: section ?? "", id: diag[1].toUpperCase(), severity: value, line: lineNo };
      (below ? belowDiagnostics : aboveDiagnostics).push(entry);
    } else if (below) {
      belowNonDiagnostic.push({ line: lineNo, text: cleaned });
    }
  }

  return { sentinelLines, aboveSections, belowSections, aboveDiagnostics, belowDiagnostics, belowNonDiagnostic };
}

function isAllowlistedSuppression(relPath, section, id, severity) {
  const norm = relPath.replace(/\\/g, "/");
  const upperId = id.toUpperCase();
  const sev = severity.toLowerCase();

  // Explicitly allowlisted by PR 3 policy:
  if (norm === "tests/.editorconfig" && section === "*.cs" && upperId === "AW1011" && sev === "none") return true;
  if (norm === ".editorconfig" && (section === "**/Features/**/*Contracts.cs" || section === "**/*.Features/**/*Contracts.cs") && upperId === "MA0048" && sev === "none") return true;
  if (norm === ".editorconfig" && section === "**/*ServiceCollectionExtensions*.cs" && upperId === "MA0051" && sev === "none") return true;

  // Scaffolded project-level policies (/new-package):
  if (/^src\/[^/]+\/Aw\.[^/]+\.(Host|Infrastructure|App)\/\.editorconfig$/.test(norm) && section === "*.cs" && upperId === "CA1031") return true;
  if (/^tests\/Aw\.[^/]+\.Testing\/\.editorconfig$/.test(norm) && section === "*.cs" && upperId === "MA0182") return true;

  return false;
}

function isIgnoredFixture(relPath) {
  return relPath.replace(/\\/g, "/").startsWith("scripts/tests/fixtures/");
}

function diagKey(section, id) {
  return `${section}\0${id.toUpperCase()}`;
}

function rankOf(severity) {
  return SEVERITY_RANK.get(severity.toLowerCase()) ?? 0;
}

/**
 * Validates structural invariants on headFiles and, when baseFiles is provided, ensures the ratchet baseline
 * never grows and no unauthorized suppression is added or weakened.
 */
export function checkRatchet({ headFiles, baseFiles = null }) {
  const failures = [];
  const fail = (rule, file, line, measured, limit, fix) => failures.push({ rule, file, line, measured, limit, fix });

  const rootText = headFiles.get(".editorconfig");
  if (typeof rootText !== "string") {
    fail("RATCHET-SENTINEL-001", ".editorconfig", 1, "root .editorconfig is missing", "root .editorconfig with ratchet sentinel", "restore root .editorconfig");
    return { failures };
  }

  const headRoot = parseEditorConfig(rootText, { expectSentinel: true });
  if (headRoot.sentinelLines.length !== 1) {
    fail(
      "RATCHET-SENTINEL-001",
      ".editorconfig",
      headRoot.sentinelLines[0] ?? 1,
      `found ${headRoot.sentinelLines.length} ratchet sentinel line(s)`,
      "exactly 1 sentinel line",
      `keep '${SENTINEL}' once at the end of root .editorconfig`,
    );
  }

  for (const sec of headRoot.aboveSections) {
    if (!isWildcardSection(sec.section)) {
      fail(
        "RATCHET-SECTION-001",
        ".editorconfig",
        sec.line,
        `per-file section [${sec.section}] appears above the ratchet sentinel`,
        "only wildcard policy sections above the sentinel",
        "fix the code instead of adding a per-file suppression, or use an approved policy glob",
      );
    }
  }

  for (const sec of headRoot.belowSections) {
    if (isWildcardSection(sec.section)) {
      fail(
        "RATCHET-ENTRY-001",
        ".editorconfig",
        sec.line,
        `wildcard section [${sec.section}] appears below the ratchet sentinel`,
        "only per-file sections below the sentinel",
        "move policy globs above the sentinel",
      );
    }
  }

  for (const bad of headRoot.belowNonDiagnostic) {
    fail(
      "RATCHET-ENTRY-001",
      ".editorconfig",
      bad.line,
      `non-diagnostic entry '${bad.text}' below the ratchet sentinel`,
      "only dotnet_diagnostic.<ID>.severity entries below the sentinel",
      "remove the non-diagnostic entry from the ratchet baseline",
    );
  }

  for (const entry of headRoot.belowDiagnostics) {
    if (entry.id === "AW1011") {
      fail(
        "RATCHET-AW1011-001",
        ".editorconfig",
        entry.line,
        `AW1011 ratchet entry under [${entry.section}]`,
        "0 AW1011 ratchet entries",
        "wrap the long lines instead of adding an AW1011 ratchet entry",
      );
    } else if (isProtectedRule(entry.id) && rankOf(entry.severity) < 3) {
      fail(
        "RATCHET-SEC-001",
        ".editorconfig",
        entry.line,
        `protected rule ${entry.id} lowered to ${entry.severity} under [${entry.section}]`,
        "no suppression of protected security/correctness rules",
        `remove the ${entry.id} suppression and fix the underlying violation`,
      );
    }
  }

  if (!baseFiles) return { failures };

  // 1. Ratchet block below sentinel may only shrink.
  const baseRootText = baseFiles.get(".editorconfig");
  const baseBelow = new Map();
  if (typeof baseRootText === "string") {
    const parsedBase = parseEditorConfig(baseRootText, { expectSentinel: true });
    for (const e of parsedBase.belowDiagnostics) {
      baseBelow.set(diagKey(e.section, e.id), e.severity);
    }
  }

  for (const entry of headRoot.belowDiagnostics) {
    const k = diagKey(entry.section, entry.id);
    if (!baseBelow.has(k)) {
      fail(
        "RATCHET-GROW-001",
        ".editorconfig",
        entry.line,
        `new ratchet baseline entry [${entry.section}] ${entry.id} = ${entry.severity}`,
        "ratchet baseline may only shrink",
        `fix ${entry.id} in ${entry.section} instead of adding a ratchet entry`,
      );
    } else if (rankOf(entry.severity) < rankOf(baseBelow.get(k))) {
      fail(
        "RATCHET-GROW-001",
        ".editorconfig",
        entry.line,
        `ratchet baseline entry [${entry.section}] ${entry.id} weakened from ${baseBelow.get(k)} to ${entry.severity}`,
        "ratchet baseline entries may not weaken",
        `restore ${entry.id} severity or fix the violation`,
      );
    }
  }

  // 2. Check all .editorconfig files (root above sentinel + nested .editorconfig files) for new/weakened suppressions.
  for (const [relPath, text] of [...headFiles.entries()].sort((a, b) => (a[0] < b[0] ? -1 : 1))) {
    if (isIgnoredFixture(relPath)) continue;
    const isRoot = relPath === ".editorconfig";
    const headParsed = parseEditorConfig(text, { expectSentinel: isRoot });
    const baseText = baseFiles.get(relPath);
    const baseMap = new Map();
    if (typeof baseText === "string") {
      const baseParsed = parseEditorConfig(baseText, { expectSentinel: isRoot });
      for (const e of baseParsed.aboveDiagnostics) {
        baseMap.set(diagKey(e.section, e.id), e.severity);
      }
    }

    for (const entry of headParsed.aboveDiagnostics) {
      if (rankOf(entry.severity) >= 3) continue; // error or warning is not a suppression
      const k = diagKey(entry.section, entry.id);
      const prev = baseMap.get(k);
      const isNewOrWeakened = prev === undefined || rankOf(entry.severity) < rankOf(prev);
      if (!isNewOrWeakened) continue;

      if (isProtectedRule(entry.id)) {
        fail(
          "RATCHET-SEC-001",
          relPath,
          entry.line,
          `new suppression of protected security/correctness rule ${entry.id} = ${entry.severity} in [${entry.section}]`,
          "zero new suppressions of protected rules (CA2100, MA0009, AW1001, RS0030, CA5xxx, ...)",
          `remove the ${entry.id} suppression in ${relPath} and fix the violation`,
        );
        continue;
      }

      if (isAllowlistedSuppression(relPath, entry.section, entry.id, entry.severity)) continue;

      fail(
        "RATCHET-SUPPRESS-001",
        relPath,
        entry.line,
        `unauthorized suppression ${entry.id} = ${entry.severity} in [${entry.section}]`,
        "no new .editorconfig diagnostic suppressions outside the reviewed allowlist",
        `fix ${entry.id} in code or use a justified #pragma warning disable ${entry.id} at the specific line`,
      );
    }
  }

  return { failures };
}

function listTrackedEditorConfigs(root) {
  const out = execFileSync("git", ["ls-files", "--cached", "--others", "--exclude-standard", ".editorconfig", "**/.editorconfig"], {
    cwd: root,
    encoding: "utf8",
  });
  return out.split("\n").map((s) => s.trim()).filter((s) => s && !isIgnoredFixture(s));
}

function readHeadFiles(root) {
  const files = new Map();
  for (const rel of listTrackedEditorConfigs(root)) {
    const abs = path.join(root, rel);
    if (fs.existsSync(abs)) files.set(rel, fs.readFileSync(abs, "utf8"));
  }
  return files;
}

function readGitRefFiles(root, ref) {
  const git = (args) => execFileSync("git", args, { cwd: root, encoding: "utf8", maxBuffer: 32 * 1024 * 1024 });
  const list = git(["ls-tree", "-r", "--name-only", ref]).split("\n")
    .filter((p) => (p === ".editorconfig" || p.endsWith("/.editorconfig")) && !isIgnoredFixture(p));
  const files = new Map();
  for (const rel of list) {
    files.set(rel, git(["show", `${ref}:${rel}`]));
  }
  return files;
}

function resolveMergeBase(root, base, head) {
  try {
    return execFileSync("git", ["merge-base", base, head ?? "HEAD"], { cwd: root, encoding: "utf8" }).trim();
  } catch {
    return base;
  }
}

function parseArgs(argv) {
  const opts = { base: null, head: null, root: process.cwd(), json: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--base") opts.base = argv[++i] ?? "";
    else if (a === "--head") opts.head = argv[++i] ?? "";
    else if (a === "--root") opts.root = path.resolve(argv[++i] ?? "");
    else if (a === "--json") opts.json = true;
    else if (a === "-h" || a === "--help") {
      console.log("usage: node scripts/ci/check-editorconfig-ratchet.mjs [--base <ref>] [--head <ref>] [--root <dir>] [--json]");
      process.exit(0);
    } else {
      throw new ToolError(`unknown argument: ${a}`);
    }
  }
  return opts;
}

function main(argv) {
  const opts = parseArgs(argv);
  const headFiles = opts.head ? readGitRefFiles(opts.root, opts.head) : readHeadFiles(opts.root);
  const hasBase = opts.base && opts.base !== ZERO_SHA;
  const baseFiles = hasBase ? readGitRefFiles(opts.root, resolveMergeBase(opts.root, opts.base, opts.head)) : null;

  const { failures } = checkRatchet({ headFiles, baseFiles });
  if (opts.json) {
    console.log(JSON.stringify({ schemaVersion: 1, filesChecked: headFiles.size, comparedBase: Boolean(hasBase), failures }, null, 2));
    return failures.length ? 1 : 0;
  }

  for (const f of failures) {
    console.log(`FAIL ${f.rule} ${f.file}:${f.line}\n  measured: ${f.measured}\n  limit: ${f.limit}\n  fix: ${f.fix}`);
  }
  if (failures.length) {
    console.log(`editorconfig-ratchet: ${failures.length} failure(s)`);
    return 1;
  }
  console.log(`editorconfig-ratchet: ok (${headFiles.size} file(s) checked${hasBase ? ", diff verified against base" : ", structural check"})`);
  return 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (e) {
    console.error(`check-editorconfig-ratchet: error: ${e instanceof ToolError ? e.message : e.stack}`);
    process.exitCode = 2;
  }
}
