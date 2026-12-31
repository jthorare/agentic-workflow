// Unit tests for scripts/ci/check-line-length-diff.mjs and scripts/ci/check-editorconfig-ratchet.mjs.
// Run via scripts/tests/ci-line-length-and-ratchet.test.sh.
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { checkDiff } from "../ci/check-line-length-diff.mjs";
import { SENTINEL, checkRatchet } from "../ci/check-editorconfig-ratchet.mjs";

let passed = 0;
const failures = [];
const t = (name, fn) => {
  try {
    fn();
    passed++;
  } catch (e) {
    failures.push(`${name}: ${e.message}`);
  }
};

const tempDirs = [];
function makeTempRepo(files) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "aw-ci-line-ratchet-"));
  tempDirs.push(dir);
  for (const [rel, content] of Object.entries(files)) {
    const abs = path.join(dir, rel);
    fs.mkdirSync(path.dirname(abs), { recursive: true });
    fs.writeFileSync(abs, content, "utf8");
  }
  return dir;
}

// ---- check-line-length-diff.mjs ----

t("DiffLineLength: flags added >160-char code line in src/**/*.cs with measured/limit/fix", () => {
  const longLine = `    private const string Msg = "${"a".repeat(145)}";`;
  assert.ok(longLine.length > 160);
  const diff = [
    "diff --git a/src/Pkg/Sample.cs b/src/Pkg/Sample.cs",
    "--- a/src/Pkg/Sample.cs",
    "+++ b/src/Pkg/Sample.cs",
    "@@ -1,0 +2,1 @@",
    `+${longLine}`,
  ].join("\n");
  const root = makeTempRepo({ "src/Pkg/Sample.cs": `namespace P;\n${longLine}\n` });

  const res = checkDiff({ diffText: diff, root });
  assert.equal(res.failures.length, 1);
  assert.equal(res.failures[0].rule, "AW1011");
  assert.equal(res.failures[0].file, "src/Pkg/Sample.cs");
  assert.equal(res.failures[0].line, 2);
  assert.match(res.failures[0].message, /Line is \d+ chars \(limit 160\)/);
});

t("DiffLineLength: skips comments, XML docs, single-token URLs, raw strings, generated files, and tests/", () => {
  const comment = `// ${"c".repeat(180)}`;
  const xmlDoc = `/// <summary>${"d".repeat(180)}</summary>`;
  const url = `    "https://example.com/${"u".repeat(170)}";`;
  const rawBody = `    ${"r".repeat(180)}`;
  const srcFile = [
    "namespace P;",
    comment,
    xmlDoc,
    "internal static class C {",
    '    private const string S = """',
    rawBody,
    '        """;',
    "    private const string U =",
    url,
    "}",
  ].join("\n");

  const diff = [
    "diff --git a/src/Pkg/Sample.cs b/src/Pkg/Sample.cs",
    "+++ b/src/Pkg/Sample.cs",
    "@@ -1,0 +2,8 @@",
    `+${comment}`,
    `+${xmlDoc}`,
    "+internal static class C {",
    '+    private const string S = """',
    `+${rawBody}`,
    '+        """;',
    "+    private const string U =",
    `+${url}`,
    "diff --git a/src/Pkg/Auto.g.cs b/src/Pkg/Auto.g.cs",
    "+++ b/src/Pkg/Auto.g.cs",
    "@@ -1,0 +1,1 @@",
    `+var x = "${"g".repeat(200)}";`,
    "diff --git a/tests/Pkg.Tests/Test.cs b/tests/Pkg.Tests/Test.cs",
    "+++ b/tests/Pkg.Tests/Test.cs",
    "@@ -1,0 +1,1 @@",
    `+var x = "${"t".repeat(200)}";`,
  ].join("\n");
  const root = makeTempRepo({ "src/Pkg/Sample.cs": srcFile });

  const res = checkDiff({ diffText: diff, root });
  assert.deepEqual(res.failures, []);
});

t("DiffLineLength: honors #pragma warning disable AW1011 block", () => {
  const longLine = `    private const string Msg = "${"p".repeat(150)}";`;
  const srcFile = [
    "namespace P;",
    "#pragma warning disable AW1011 // intentional test fixture",
    longLine,
    "#pragma warning restore AW1011",
  ].join("\n");
  const diff = [
    "diff --git a/src/Pkg/Pragma.cs b/src/Pkg/Pragma.cs",
    "+++ b/src/Pkg/Pragma.cs",
    "@@ -1,0 +2,3 @@",
    "+#pragma warning disable AW1011 // intentional test fixture",
    `+${longLine}`,
    "+#pragma warning restore AW1011",
  ].join("\n");
  const root = makeTempRepo({ "src/Pkg/Pragma.cs": srcFile });

  const res = checkDiff({ diffText: diff, root });
  assert.deepEqual(res.failures, []);
});

// ---- check-editorconfig-ratchet.mjs ----

const BASE_ROOT = [
  "root = true",
  "[*.cs]",
  "dotnet_diagnostic.MA0048.severity = error",
  "dotnet_diagnostic.MA0051.severity = error",
  "dotnet_diagnostic.CA2100.severity = error",
  SENTINEL,
  "[src/Old/Legacy.cs]",
  "dotnet_diagnostic.MA0051.severity = none",
].join("\n");

const BASE_TESTS = [
  "root = false",
  "[*.cs]",
  "dotnet_diagnostic.AW1005.severity = none",
].join("\n");

t("RatchetValidator: allows shrinking ratchet block, tests/.editorconfig AW1011 = none, and approved PR 3 globs", () => {
  const headRoot = [
    "root = true",
    "[*.cs]",
    "dotnet_diagnostic.MA0048.severity = error",
    "dotnet_diagnostic.MA0051.severity = error",
    "dotnet_diagnostic.CA2100.severity = error",
    "dotnet_diagnostic.AW1011.severity = error",
    "[**/Features/**/*Contracts.cs]",
    "dotnet_diagnostic.MA0048.severity = none",
    "[**/*.Features/**/*Contracts.cs]",
    "dotnet_diagnostic.MA0048.severity = none",
    "[**/*ServiceCollectionExtensions*.cs]",
    "dotnet_diagnostic.MA0051.severity = none",
    SENTINEL,
  ].join("\n");
  const headTests = `${BASE_TESTS}\ndotnet_diagnostic.AW1011.severity = none\n`;

  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT], ["tests/.editorconfig", BASE_TESTS]]),
    headFiles: new Map([[".editorconfig", headRoot], ["tests/.editorconfig", headTests]]),
  });
  assert.deepEqual(res.failures, []);
});

t("RatchetValidator: rejects new ratchet entries below sentinel (RATCHET-GROW-001)", () => {
  const headRoot = `${BASE_ROOT}\n[src/New/Big.cs]\ndotnet_diagnostic.MA0051.severity = none\n`;
  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
    headFiles: new Map([[".editorconfig", headRoot]]),
  });
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-GROW-001"));
});

t("RatchetValidator: rejects AW1011 ratchet entry below sentinel (RATCHET-AW1011-001)", () => {
  const headRoot = `${BASE_ROOT}\n[src/New/Wide.cs]\ndotnet_diagnostic.AW1011.severity = none\n`;
  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
    headFiles: new Map([[".editorconfig", headRoot]]),
  });
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-AW1011-001"));
});

t("RatchetValidator: rejects new security/correctness rule suppressions (CA2100, MA0009, AW1001, RS0030, CA5350)", () => {
  for (const id of ["CA2100", "MA0009", "AW1001", "RS0030", "CA5350"]) {
    const headRoot = [
      "root = true",
      "[*.cs]",
      "dotnet_diagnostic.MA0048.severity = error",
      `dotnet_diagnostic.${id}.severity = none`,
      SENTINEL,
    ].join("\n");
    const res = checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", headRoot]]),
    });
    assert.ok(res.failures.some((f) => f.rule === "RATCHET-SEC-001"), `expected RATCHET-SEC-001 for ${id}`);
  }
});

t("RatchetValidator: rejects unauthorized suppression in nested .editorconfig", () => {
  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
    headFiles: new Map([
      [".editorconfig", BASE_ROOT],
      ["src/Sindri/Aw.Sindri.Core/.editorconfig", "[*.cs]\ndotnet_diagnostic.AW1005.severity = none\n"],
    ]),
  });
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-SUPPRESS-001"));
});

t("RatchetValidator: rejects per-file section above sentinel and non-diagnostic key below sentinel", () => {
  const headRoot = [
    "root = true",
    "[src/Sneaky/File.cs]",
    "dotnet_diagnostic.MA0051.severity = none",
    SENTINEL,
    "indent_size = 2",
  ].join("\n");
  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
    headFiles: new Map([[".editorconfig", headRoot]]),
  });
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-SECTION-001"));
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-ENTRY-001"));
});

for (const d of tempDirs) fs.rmSync(d, { recursive: true, force: true });

if (failures.length) {
  for (const f of failures) console.error(`FAIL ${f}`);
  process.exit(1);
}
console.log(`${passed} passed`);
