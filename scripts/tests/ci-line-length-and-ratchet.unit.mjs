// Unit and CLI integration tests for scripts/ci/check-line-length-diff.mjs and scripts/ci/check-editorconfig-ratchet.mjs.
// Run via scripts/tests/ci-line-length-and-ratchet.test.sh.
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { checkDiff, collectExemptFileLines } from "../ci/check-line-length-diff.mjs";
import { SENTINEL, checkRatchet } from "../ci/check-editorconfig-ratchet.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(HERE, "..", "..");
const LINE_LENGTH_CLI = path.join(REPO, "scripts/ci/check-line-length-diff.mjs");
const RATCHET_CLI = path.join(REPO, "scripts/ci/check-editorconfig-ratchet.mjs");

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

function makeGitRepo(initialFiles) {
  const dir = makeTempRepo(initialFiles);
  const git = (args) => execFileSync("git", args, { cwd: dir, encoding: "utf8" });
  git(["init", "-q", "-b", "main"]);
  git(["config", "user.name", "Test"]);
  git(["config", "user.email", "test@example.com"]);
  git(["add", "-A"]);
  git(["commit", "-q", "-m", "base"]);
  const baseSha = git(["rev-parse", "HEAD"]).trim();
  return { dir, git, baseSha };
}

function runCli(script, args) {
  const res = spawnSync("node", [script, ...args], { encoding: "utf8" });
  return { status: res.status, stdout: res.stdout, stderr: res.stderr };
}

// ---- check-line-length-diff.mjs (unit) ----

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

t("DiffLineLength: triple quotes in block comments or multi-line verbatim strings do not exempt subsequent lines", () => {
  const longLine = `    private const string TooLong = "${"a".repeat(150)}";`;
  const srcWithBlock = [
    "namespace P;",
    "internal static class A {",
    '    /* raw string delimiter is """ */',
    longLine,
    "}",
  ].join("\n");
  assert.equal(collectExemptFileLines(srcWithBlock).has(4), false);

  const srcWithVerbatim = [
    "namespace P;",
    "internal static class B {",
    '    private const string V = @"line1',
    '"""" + "x";',
    longLine,
    "}",
  ].join("\n");
  assert.equal(collectExemptFileLines(srcWithVerbatim).has(5), false);
});

// ---- check-editorconfig-ratchet.mjs (unit) ----

const BASE_ROOT = [
  "root = true",
  "[*.cs]",
  "dotnet_analyzer_diagnostic.severity = error",
  "dotnet_diagnostic.MA0048.severity = error",
  "dotnet_diagnostic.MA0051.severity = error",
  "dotnet_diagnostic.CA2100.severity = error",
  "dotnet_diagnostic.RCS1229.severity = error",
  SENTINEL,
  "[src/Old/Legacy.cs]",
  "dotnet_diagnostic.MA0051.severity = warning",
].join("\n");

const BASE_TESTS = [
  "root = false",
  "[*.cs]",
  "dotnet_diagnostic.AW1005.severity = none",
].join("\n");

t("RatchetValidator: allows shrinking ratchet block, tests/.editorconfig AW1011 = none, approved PR 3 globs, and small App boundary glob", () => {
  const headRoot = [
    "root = true",
    "[*.cs]",
    "dotnet_analyzer_diagnostic.severity = error",
    "dotnet_diagnostic.MA0048.severity = error",
    "dotnet_diagnostic.MA0051.severity = error",
    "dotnet_diagnostic.CA2100.severity = error",
    "dotnet_diagnostic.RCS1229.severity = error",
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
  const smallApp = "root = false\n[{Infrastructure/**.cs,Commands/**.cs,Program.cs,Composition.cs}]\ndotnet_diagnostic.CA1031.severity = none\n";

  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT], ["tests/.editorconfig", BASE_TESTS]]),
    headFiles: new Map([
      [".editorconfig", headRoot],
      ["tests/.editorconfig", headTests],
      ["src/Demo/Aw.Demo.App/.editorconfig", smallApp],
    ]),
  });
  assert.deepEqual(res.failures, []);
});

t("RatchetValidator: rejects [*.cs] CA1031 suppression in small-shape App/.editorconfig", () => {
  const badSmallApp = "root = false\n[*.cs]\ndotnet_diagnostic.CA1031.severity = none\n";
  const res = checkRatchet({
    baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
    headFiles: new Map([
      [".editorconfig", BASE_ROOT],
      ["src/Demo/Aw.Demo.App/.editorconfig", badSmallApp],
    ]),
  });
  assert.ok(res.failures.some((f) => f.rule === "RATCHET-SUPPRESS-001"));
});

t("RatchetValidator: rejects missing sentinel, wildcard below sentinel, protected rule below sentinel, and ratchet weakening", () => {
  const noSentinel = "root = true\n[*.cs]\ndotnet_diagnostic.MA0048.severity = error\n";
  assert.ok(checkRatchet({ headFiles: new Map([[".editorconfig", noSentinel]]) }).failures.some((f) => f.rule === "RATCHET-SENTINEL-001"));

  const wildcardBelow = `${BASE_ROOT}\n[src/**/*.cs]\ndotnet_diagnostic.MA0051.severity = none\n`;
  assert.ok(checkRatchet({ headFiles: new Map([[".editorconfig", wildcardBelow]]) }).failures.some((f) => f.rule === "RATCHET-ENTRY-001"));

  const protectedBelow = `${BASE_ROOT}\n[src/Old/Sql.cs]\ndotnet_diagnostic.CA2100.severity = none\n`;
  assert.ok(checkRatchet({ headFiles: new Map([[".editorconfig", protectedBelow]]) }).failures.some((f) => f.rule === "RATCHET-SEC-001"));

  const protectedBelowWarning = `${BASE_ROOT}\n[src/Old/Sql.cs]\ndotnet_diagnostic.CA2100.severity = warning\n`;
  assert.ok(checkRatchet({ headFiles: new Map([[".editorconfig", protectedBelowWarning]]) }).failures.some((f) => f.rule === "RATCHET-SEC-001"));

  const weakenedRatchet = BASE_ROOT.replace("dotnet_diagnostic.MA0051.severity = warning", "dotnet_diagnostic.MA0051.severity = none");
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", weakenedRatchet]]),
    }).failures.some((f) => f.rule === "RATCHET-GROW-001"),
  );
});

t("RatchetValidator: rejects deleted root error rule, bulk category suppression, and nested root = true", () => {
  const deletedCa2100 = BASE_ROOT.replace("dotnet_diagnostic.CA2100.severity = error\n", "");
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", deletedCa2100]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const bulkSuppress = BASE_ROOT.replace(SENTINEL, "dotnet_analyzer_diagnostic.category-security.severity = none\n" + SENTINEL);
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", bulkSuppress]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const deletedBulkError = BASE_ROOT.replace("dotnet_analyzer_diagnostic.severity = error\n", "");
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", deletedBulkError]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001" && f.measured.includes("dotnet_analyzer_diagnostic.severity")),
  );

  const rootErrorToWarning = BASE_ROOT.replace("dotnet_diagnostic.CA2100.severity = error", "dotnet_diagnostic.CA2100.severity = warning");
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", rootErrorToWarning]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const rootUnlistedWarning = BASE_ROOT.replace(SENTINEL, "dotnet_diagnostic.CA5350.severity = warning\n" + SENTINEL);
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", rootUnlistedWarning]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const rootBulkWarning = BASE_ROOT.replace(SENTINEL, "dotnet_analyzer_diagnostic.category-security.severity = warning\n" + SENTINEL);
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", rootBulkWarning]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const nestedWarning = "[*.cs]\ndotnet_diagnostic.CA2100.severity = warning\n";
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", BASE_ROOT], ["src/Pkg/.editorconfig", nestedWarning]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );

  const nestedRootTrue = "root = true\n[*.cs]\n";
  assert.ok(
    checkRatchet({
      baseFiles: new Map([[".editorconfig", BASE_ROOT]]),
      headFiles: new Map([[".editorconfig", BASE_ROOT], ["src/Sindri/Aw.Sindri.Core/.editorconfig", nestedRootTrue]]),
    }).failures.some((f) => f.rule === "RATCHET-SEC-001"),
  );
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
    const headRoot = `${BASE_ROOT.replace(SENTINEL, `dotnet_diagnostic.${id}.severity = none\n${SENTINEL}`)}`;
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
    "[*.cs]",
    "dotnet_analyzer_diagnostic.severity = error",
    "dotnet_diagnostic.MA0048.severity = error",
    "dotnet_diagnostic.MA0051.severity = error",
    "dotnet_diagnostic.CA2100.severity = error",
    "dotnet_diagnostic.RCS1229.severity = error",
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

// ---- End-to-end CLI tests via shipped entry points ----

t("CLI check-editorconfig-ratchet.mjs: passes clean git diff (0), rejects violation (1), rejects missing flag value (2)", () => {
  const { dir, git, baseSha } = makeGitRepo({
    ".editorconfig": `${BASE_ROOT}\n`,
    "tests/.editorconfig": `${BASE_TESTS}\n`,
  });

  // Clean diff with allowlisted tests/.editorconfig AW1011 = none
  fs.writeFileSync(path.join(dir, "tests/.editorconfig"), `${BASE_TESTS}\ndotnet_diagnostic.AW1011.severity = none\n`);
  const okRes = runCli(RATCHET_CLI, ["--root", dir, "--base", baseSha]);
  assert.equal(okRes.status, 0, okRes.stdout + okRes.stderr);

  // Violation: add unauthorized suppression to nested .editorconfig
  fs.mkdirSync(path.join(dir, "src/Pkg"), { recursive: true });
  fs.writeFileSync(path.join(dir, "src/Pkg/.editorconfig"), "[*.cs]\ndotnet_diagnostic.CA2100.severity = none\n");
  const badRes = runCli(RATCHET_CLI, ["--root", dir, "--base", baseSha]);
  assert.equal(badRes.status, 1, badRes.stdout + badRes.stderr);
  assert.match(badRes.stdout, /RATCHET-SEC-001/);

  // Usage error: missing --base value must exit 2 (never silently exit 0)
  const usageRes = runCli(RATCHET_CLI, ["--root", dir, "--base"]);
  assert.equal(usageRes.status, 2, usageRes.stdout + usageRes.stderr);
});

t("CLI check-line-length-diff.mjs: passes clean diff (0), flags >160-char line (1), reads --head from git (not working tree), rejects missing flag (2)", () => {
  const { dir, git, baseSha } = makeGitRepo({
    "src/Demo/Sample.cs": "namespace Demo;\ninternal static class Sample { }\n",
  });

  // Clean short edit -> exit 0
  fs.writeFileSync(path.join(dir, "src/Demo/Sample.cs"), "namespace Demo;\ninternal static class Sample { public const string S = \"ok\"; }\n");
  const okRes = runCli(LINE_LENGTH_CLI, ["--root", dir, "--base", baseSha]);
  assert.equal(okRes.status, 0, okRes.stdout + okRes.stderr);

  // Commit a >160-char line inside a #pragma warning disable AW1011 block, then delete file in working tree
  const longLine = `    public const string Long = "${"x".repeat(150)}";`;
  fs.writeFileSync(
    path.join(dir, "src/Demo/Sample.cs"),
    `namespace Demo;\ninternal static class Sample\n{\n#pragma warning disable AW1011 // test\n${longLine}\n#pragma warning restore AW1011\n}\n`,
  );
  git(["add", "-A"]);
  git(["commit", "-q", "-m", "pragma-ok"]);
  const pragmaHead = git(["rev-parse", "HEAD"]).trim();
  fs.rmSync(path.join(dir, "src/Demo/Sample.cs"));
  const headOkRes = runCli(LINE_LENGTH_CLI, ["--root", dir, "--base", baseSha, "--head", pragmaHead]);
  assert.equal(headOkRes.status, 0, headOkRes.stdout + headOkRes.stderr);

  // --diff-file combined with --head <ref> must still load <ref>:<rel> so pragma/raw-string exemptions hold
  const patchPath = path.join(dir, "pragma.patch");
  fs.writeFileSync(patchPath, git(["diff", "--unified=0", baseSha, pragmaHead, "--", "src/**/*.cs"]));
  const diffFileHeadRes = runCli(LINE_LENGTH_CLI, ["--root", dir, "--diff-file", patchPath, "--head", pragmaHead]);
  assert.equal(diffFileHeadRes.status, 0, diffFileHeadRes.stdout + diffFileHeadRes.stderr);

  // --diff-file combined with explicit --root <dir> (without --head) reads working tree files under <dir> and fails on missing dir
  git(["checkout", pragmaHead, "--", "src/Demo/Sample.cs"]);
  const diffFileRootRes = runCli(LINE_LENGTH_CLI, ["--root", dir, "--diff-file", patchPath]);
  assert.equal(diffFileRootRes.status, 0, diffFileRootRes.stdout + diffFileRootRes.stderr);
  assert.equal(runCli(LINE_LENGTH_CLI, ["--root", path.join(dir, "does-not-exist"), "--diff-file", patchPath]).status, 2);

  // Unprotected >160-char line in working tree -> exit 1 (even under diff.mnemonicPrefix=true and diff.noprefix=true)
  fs.writeFileSync(path.join(dir, "src/Demo/Sample.cs"), `namespace Demo;\ninternal static class Sample\n{\n${longLine}\n}\n`);
  const badRes = runCli(LINE_LENGTH_CLI, ["--root", dir, "--base", baseSha]);
  assert.equal(badRes.status, 1, badRes.stdout + badRes.stderr);
  assert.match(badRes.stdout, /FAIL AW1011 src\/Demo\/Sample\.cs:4/);

  const mnemonicRes = spawnSync(process.execPath, [LINE_LENGTH_CLI, "--root", dir, "--base", baseSha], {
    encoding: "utf8",
    env: { ...process.env, GIT_CONFIG_PARAMETERS: "'diff.mnemonicPrefix=true' 'diff.noprefix=true'" },
  });
  assert.equal(mnemonicRes.status, 1, mnemonicRes.stdout + mnemonicRes.stderr);
  assert.match(mnemonicRes.stdout, /FAIL AW1011 src\/Demo\/Sample\.cs:4/);

  // Usage error: missing --base or --head value must exit 2
  assert.equal(runCli(LINE_LENGTH_CLI, ["--root", dir, "--base"]).status, 2);
  assert.equal(runCli(LINE_LENGTH_CLI, ["--root", dir, "--base", baseSha, "--head"]).status, 2);
});

t("LineLengthDiff: interpolated strings with embedded quotes cannot poison block-comment or verbatim state", () => {
  const globAndRaw = [
    "namespace Demo;",
    "internal static class GlobCase",
    "{",
    '    public static string Show(string? p) => $"glob: {p ?? "/**"}";',
    '    public const string Raw = """',
    `        ${"r".repeat(170)}`,
    '        """;',
    "}",
  ].join("\n");
  const globExempt = collectExemptFileLines(globAndRaw);
  assert.equal(globExempt.has(6), true, "line 6 inside raw string must stay exempt after interpolated \"/**\"");

  const interpVerbatim = [
    "namespace Demo;",
    "internal static class VerbatimCase",
    "{",
    '    public static string V(string? x) => $@"line 1 {x ?? "none"}',
    '""" + "x";',
    `    public const string TooLong = "${"b".repeat(160)}";`,
    "}",
  ].join("\n");
  const verbatimExempt = collectExemptFileLines(interpVerbatim);
  assert.equal(verbatimExempt.has(6), false, "line 6 code must NOT be exempt after $@\"...{x ?? \"none\"}\\n\"\"\"");

  const aliasQual = [
    "namespace Demo;",
    'public static string S(int[] xs) => $"{global::System.String.Join("}", xs)}" + "/*";',
    'public const string Raw = """',
    `    ${"r".repeat(170)}`,
    '    """;',
  ].join("\n");
  assert.equal(collectExemptFileLines(aliasQual).has(4), true, "line 4 raw string stays exempt after global:: in interpolation");

  const interpRaw = [
    "namespace Demo;",
    'public static string S(string? x) => $"""{x ?? @"a""""b"}""";',
    `public const string TooLong = "${"c".repeat(170)}";`,
  ].join("\n");
  assert.equal(collectExemptFileLines(interpRaw).has(3), false, "line 3 code must NOT be exempt after single-line interpolated raw string");

  const pairRaw = [
    "public static readonly (string, string) Pair = (",
    '    """',
    "    first",
    '    """, """',
    `    ${"d".repeat(170)}`,
    '    """',
    ");",
    `public const string TooLong = "${"e".repeat(170)}";`,
  ].join("\n");
  const pairExempt = collectExemptFileLines(pairRaw);
  assert.equal(pairExempt.has(5), true, "line 5 inside second raw string opened on closing line must be exempt");
  assert.equal(pairExempt.has(8), false, "line 8 code after closing second raw string must NOT be exempt");
});

for (const d of tempDirs) fs.rmSync(d, { recursive: true, force: true });

if (failures.length) {
  for (const f of failures) console.error(`FAIL ${f}`);
  process.exit(1);
}
console.log(`${passed} passed`);
