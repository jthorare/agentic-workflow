#!/usr/bin/env node
// scripts/ci/check-line-length-diff.mjs — checks added or modified non-comment C# lines in src/**/*.cs against the
// 160-character limit (AW1011). Pairs with compile-time AW1011 on audited declarative registries so non-registry files
// never accumulate >160-char lines without needing thousands of .editorconfig ratchet rows.
//
// Usage:
//   node scripts/ci/check-line-length-diff.mjs --base <ref> [--head <ref>] [--root <dir>] [--max <n>] [--json]
//   node scripts/ci/check-line-length-diff.mjs --diff-file <path> [--root <dir>] [--max <n>] [--json]
//
// Exit codes: 0 clean (or no-op when --base is absent/zero), 1 violations found, 2 usage or tool error.
// Node builtins only; linear O(n) scanning with zero backtracking regexes.

import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { pathToFileURL } from "node:url";
import { ZERO_SHA, ToolError, parseCommonGuardArgs, requireFlagValue, resolveMergeBase } from "./guard-cli.mjs";

export const DEFAULT_MAX_LINE_LENGTH = 160;

function isGeneratedPath(relPath) {
  const norm = relPath.replace(/\\/g, "/");
  const base = path.posix.basename(norm);
  if (norm.includes("/obj/") || norm.includes("/bin/")) return true;
  return base.endsWith(".g.cs") || base.endsWith(".Designer.cs") || base.endsWith(".generated.cs");
}

function isSrcCSharp(relPath) {
  const norm = relPath.replace(/\\/g, "/");
  return norm.startsWith("src/") && norm.endsWith(".cs") && !isGeneratedPath(norm);
}

// Linear O(n) check for a single-token URL line (bare or string literal token, no whitespace).
export function isSingleTokenUrl(line) {
  let first = 0;
  while (first < line.length && (line[first] === " " || line[first] === "\t")) first++;
  let last = line.length;
  while (last > first && (line[last - 1] === " " || line[last - 1] === "\t")) last--;
  if (first >= last) return false;

  let start = first;
  if (line[start] === "@" || line[start] === "$") start++;
  if (start < last && line[start] === '"') start++;
  const rest = line.slice(start, last);
  if (!rest.startsWith("https://") && !rest.startsWith("http://")) return false;

  for (let i = first; i < last; i++) {
    const ch = line[i];
    if (ch === " " || ch === "\t" || ch === "\r" || ch === "\n") return false;
  }
  return true;
}

// Linear O(n) check for // and /// comment lines.
export function isCommentLine(line) {
  let i = 0;
  while (i < line.length && (line[i] === " " || line[i] === "\t")) i++;
  return i + 1 < line.length && line[i] === "/" && line[i + 1] === "/";
}

function countQuotes(line, i) {
  let q = 0;
  while (i + q < line.length && line[i + q] === '"') q++;
  return q;
}

// Linear O(n) pass over a C# source file returning 1-based line numbers that are exempt due to:
// - multi-line or single-line raw string literals ("""...""")
// - `#pragma warning disable AW1011` ... `#pragma warning restore AW1011`
// Tracks multi-line block comments (/* ... */) and multi-line verbatim strings (@"...") across lines
// so triple quotes inside them never falsely open rawQuotes.
export function collectExemptFileLines(sourceText) {
  const exempt = new Set();
  const lines = sourceText.split("\n");
  let rawQuotes = 0;
  let pragmaDisabled = false;
  let inVerbatim = false;
  let inBlockComment = false;
  const interpStack = [];

  for (let idx = 0; idx < lines.length; idx++) {
    const lineNo = idx + 1;
    const rawLine = lines[idx].endsWith("\r") ? lines[idx].slice(0, -1) : lines[idx];

    if (rawQuotes > 0) {
      exempt.add(lineNo);
      let trimmedStart = 0;
      while (trimmedStart < rawLine.length && (rawLine[trimmedStart] === " " || rawLine[trimmedStart] === "\t")) trimmedStart++;
      const closeCount = countQuotes(rawLine, trimmedStart);
      if (closeCount >= rawQuotes) {
        rawQuotes = 0;
      }
      continue;
    }

    const inStringLiteral = inVerbatim || interpStack.some((f) => !f.inHole);
    if (!inStringLiteral && !inBlockComment) {
      const trimmed = rawLine.trim();
      if (trimmed.startsWith("#pragma")) {
        if (trimmed.includes("warning disable") && /\bAW1011\b/.test(trimmed)) pragmaDisabled = true;
        else if (trimmed.includes("warning restore") && /\bAW1011\b/.test(trimmed)) pragmaDisabled = false;
        continue;
      }
    }

    if (pragmaDisabled) {
      exempt.add(lineNo);
    }

    if (!inStringLiteral && !inBlockComment && isCommentLine(rawLine)) {
      continue;
    }

    // Scan line linearly for raw string openers while tracking comments, verbatim strings, and interpolated holes.
    let inString = false;
    let inChar = false;
    for (let i = 0; i < rawLine.length; i++) {
      const ch = rawLine[i];
      const next = rawLine[i + 1];
      if (inBlockComment) {
        if (ch === "*" && next === "/") { inBlockComment = false; i++; }
        continue;
      }
      if (inVerbatim) {
        if (ch === '"') {
          if (next === '"') i++;
          else inVerbatim = false;
        }
        continue;
      }
      if (inChar) {
        if (ch === "\\") i++;
        else if (ch === "'") inChar = false;
        continue;
      }
      if (inString) {
        if (ch === "\\") i++;
        else if (ch === '"') inString = false;
        continue;
      }

      const topInterp = interpStack.length > 0 ? interpStack[interpStack.length - 1] : null;
      if (topInterp && !topInterp.inHole) {
        if (!topInterp.verbatim && ch === "\\") { i++; continue; }
        if (ch === '"') {
          if (topInterp.verbatim && next === '"') { i++; continue; }
          interpStack.pop();
          continue;
        }
        if (ch === "{") {
          if (next === "{") { i++; continue; }
          topInterp.inHole = true;
          topInterp.braceDepth = 1;
          topInterp.parenDepth = 0;
          topInterp.bracketDepth = 0;
          topInterp.inFormat = false;
        }
        continue;
      }

      if (topInterp && topInterp.inHole && topInterp.inFormat) {
        if (!topInterp.verbatim && ch === "\\") { i++; continue; }
        if (topInterp.verbatim && ch === '"' && next === '"') { i++; continue; }
        if (ch === "}") {
          topInterp.inHole = false;
          topInterp.inFormat = false;
        }
        continue;
      }

      if (ch === "/" && next === "/") break;
      if (ch === "/" && next === "*") { inBlockComment = true; i++; continue; }
      if (ch === "'") { inChar = true; continue; }

      if (topInterp && topInterp.inHole) {
        if (ch === "(") { topInterp.parenDepth++; continue; }
        if (ch === ")") { topInterp.parenDepth = Math.max(0, topInterp.parenDepth - 1); continue; }
        if (ch === "[") { topInterp.bracketDepth++; continue; }
        if (ch === "]") { topInterp.bracketDepth = Math.max(0, topInterp.bracketDepth - 1); continue; }
        if (ch === "{") { topInterp.braceDepth++; continue; }
        if (ch === "}") {
          topInterp.braceDepth--;
          if (topInterp.braceDepth === 0) topInterp.inHole = false;
          continue;
        }
        if (ch === ":" && topInterp.braceDepth === 1 && topInterp.parenDepth === 0 && topInterp.bracketDepth === 0) {
          topInterp.inFormat = true;
          continue;
        }
      }

      if (ch === "$" || ch === "@" || ch === '"') {
        let j = i;
        let verbatim = false;
        let interpolated = false;
        while (j < rawLine.length && (rawLine[j] === "$" || rawLine[j] === "@")) {
          if (rawLine[j] === "@") verbatim = true;
          if (rawLine[j] === "$") interpolated = true;
          j++;
        }
        if (j < rawLine.length && rawLine[j] === '"') {
          const q = countQuotes(rawLine, j);
          if (!verbatim && q >= 3) {
            exempt.add(lineNo);
            const closeMarker = '"'.repeat(q);
            const closeAt = rawLine.indexOf(closeMarker, j + q);
            if (closeAt >= 0) {
              i = closeAt + q - 1;
            } else {
              rawQuotes = q;
              break;
            }
          } else if (interpolated) {
            interpStack.push({ verbatim, inHole: false, braceDepth: 0, parenDepth: 0, bracketDepth: 0, inFormat: false });
            i = j;
          } else if (verbatim) {
            inVerbatim = true;
            i = j;
          } else if (q === 2) {
            i = j + 1; // empty string ""
          } else {
            inString = true;
            i = j;
          }
        }
      }
    }
  }
  return exempt;
}

// Parses unified diff text and returns added lines in src/**/*.cs: [{ file, line, text }].
export function parseAddedCSharpLines(diffText) {
  const added = [];
  let currentFile = null;
  let newLine = 0;

  for (const raw of diffText.split("\n")) {
    const line = raw.endsWith("\r") ? raw.slice(0, -1) : raw;
    if (line.startsWith("+++ b/")) {
      const rel = line.slice(6);
      currentFile = isSrcCSharp(rel) ? rel : null;
      continue;
    }
    if (line.startsWith("+++ /dev/null") || line.startsWith("diff --git ")) {
      if (line.startsWith("+++ /dev/null")) currentFile = null;
      continue;
    }
    if (!currentFile) continue;
    if (line.startsWith("@@ ")) {
      const plusAt = line.indexOf("+");
      if (plusAt >= 0) {
        let end = plusAt + 1;
        while (end < line.length && line[end] >= "0" && line[end] <= "9") end++;
        newLine = Number.parseInt(line.slice(plusAt + 1, end), 10);
      }
      continue;
    }
    if (line.startsWith("+") && !line.startsWith("+++")) {
      added.push({ file: currentFile, line: newLine, text: line.slice(1) });
      newLine++;
    } else if (line.startsWith(" ")) {
      newLine++;
    }
  }
  return added;
}

// Validates added lines in a diff against the line-length limit.
// When readFile is provided (or root is set), reads the full file at the diff's head revision to resolve multi-line
// raw strings and #pragma warning disable AW1011 ranges accurately.
export function checkDiff({ diffText, root = null, readFile = null, max = DEFAULT_MAX_LINE_LENGTH }) {
  const added = parseAddedCSharpLines(diffText);
  const fileExemptCache = new Map();
  const failures = [];

  const loader = readFile ?? (root
    ? (rel) => {
        const fullPath = path.join(root, rel);
        if (!fs.existsSync(fullPath)) throw new ToolError(`cannot read changed file at working tree: ${rel}`);
        return fs.readFileSync(fullPath, "utf8");
      }
    : null);

  for (const entry of added) {
    if (entry.text.length <= max) continue;
    if (isCommentLine(entry.text) || isSingleTokenUrl(entry.text)) continue;

    if (loader) {
      if (!fileExemptCache.has(entry.file)) {
        fileExemptCache.set(entry.file, collectExemptFileLines(loader(entry.file)));
      }
      if (fileExemptCache.get(entry.file).has(entry.line)) continue;
    } else if (entry.text.includes('"""')) {
      continue;
    }

    failures.push({
      rule: "AW1011",
      file: entry.file,
      line: entry.line,
      length: entry.text.length,
      limit: max,
      message: `Line is ${entry.text.length} chars (limit ${max}). Wrap onto multiple lines; comments, raw strings, and single-token URLs are exempt, or justify a #pragma warning disable AW1011.`,
    });
  }

  return { checked: added.length, failures };
}

function resolveDiff(root, base, head) {
  const mergeBase = resolveMergeBase(root, base, head);
  const diffArgs = head
    ? ["diff", "--unified=0", "--no-color", mergeBase, head, "--", "src/**/*.cs"]
    : ["diff", "--unified=0", "--no-color", mergeBase, "--", "src/**/*.cs"];
  return execFileSync("git", diffArgs, { cwd: root, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
}

function main(argv) {
  const opts = parseCommonGuardArgs(argv, {
    usage: "usage: node scripts/ci/check-line-length-diff.mjs --base <ref> [--head <ref>] [--root <dir>] [--max <n>] [--json]",
    defaults: { max: DEFAULT_MAX_LINE_LENGTH, diffFile: null },
    handleExtra(flag, args, index, out) {
      if (flag === "--max") {
        const raw = requireFlagValue(args, index, flag);
        const n = Number.parseInt(raw, 10);
        if (!Number.isInteger(n) || n < 1) throw new ToolError("--max must be a positive integer");
        out.max = n;
        return 2;
      }
      if (flag === "--diff-file") {
        out.diffFile = requireFlagValue(args, index, flag);
        return 2;
      }
      return 0;
    },
  });
  if (!opts.diffFile && (!opts.base || opts.base === ZERO_SHA)) {
    if (opts.json) console.log(JSON.stringify({ schemaVersion: 1, checked: 0, failures: [], skipped: "no base commit" }, null, 2));
    else console.log("line-length-diff: no-op (no base commit to diff against)");
    return 0;
  }

  const diffText = opts.diffFile
    ? fs.readFileSync(opts.diffFile, "utf8")
    : resolveDiff(opts.root, opts.base, opts.head);

  const readFile = opts.head
    ? (rel) => {
        try {
          return execFileSync("git", ["show", `${opts.head}:${rel}`], { cwd: opts.root, encoding: "utf8", maxBuffer: 32 * 1024 * 1024 });
        } catch (e) {
          throw new ToolError(`cannot read ${rel} at ref ${opts.head}: ${e.message}`);
        }
      }
    : null;

  const result = checkDiff({
    diffText,
    root: opts.diffFile || opts.head ? null : opts.root,
    readFile,
    max: opts.max,
  });
  if (opts.json) {
    console.log(JSON.stringify({ schemaVersion: 1, ...result }, null, 2));
    return result.failures.length ? 1 : 0;
  }

  for (const f of result.failures) {
    console.log(`FAIL ${f.rule} ${f.file}:${f.line} — ${f.message}`);
  }
  if (result.failures.length) {
    console.log(`line-length-diff: ${result.failures.length} line(s) exceed ${opts.max} chars (checked ${result.checked} added line(s))`);
    return 1;
  }
  console.log(`line-length-diff: ok (${result.checked} added src/**/*.cs line(s) checked, limit ${opts.max})`);
  return 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (e) {
    console.error(`check-line-length-diff: error: ${e instanceof ToolError ? e.message : e.stack}`);
    process.exitCode = 2;
  }
}
