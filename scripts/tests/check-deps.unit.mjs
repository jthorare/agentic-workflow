// Unit table for the deps.yaml parser and schema validator in scripts/check-deps.mjs.
// Run by scripts/tests/check-deps.test.sh; prints "<n> passed" and exits 1 on any failure.
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { check, parseYaml, validate, SUPPORTED_KEYWORDS } from "../check-deps.mjs";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const SCHEMA = JSON.parse(fs.readFileSync(path.join(HERE, "..", "..", "schemas", "deps.schema.json"), "utf8"));
let passed = 0;
const failures = [];
const t = (name, fn) => { try { fn(); passed++; } catch (e) { failures.push(`${name}: ${e.message}`); } };
const y = (text) => JSON.parse(JSON.stringify(parseYaml(text)));
const yamlError = (text, re) => assert.throws(() => parseYaml(text), (e) => e.constructor.name === "YamlError" && re.test(e.message));

// ---- parser ----
t("CRLF line endings", () => assert.deepEqual(y("a: 1\r\nb: x\r\n"), { a: 1, b: "x" }));
t("# inside quotes is not a comment", () => assert.deepEqual(y("a: 'x # y'\nb: \"p # q\" # c\n"), { a: "x # y", b: "p # q" }));
t("'' escape in single quotes", () => assert.deepEqual(y("a: 'it''s'\n"), { a: "it's" }));
t("flow sequence with a quoted comma", () => assert.deepEqual(y("a: [x, 'y, z', \"w\"]\n"), { a: ["x", "y, z", "w"] }));
t("empty flow sequence", () => assert.deepEqual(y("a: []\n"), { a: [] }));
t("empty value is null", () => assert.deepEqual(y("a:\nb: 1\n"), { a: null, b: 1 }));
t("sequence of maps with extra indent", () => assert.deepEqual(y("items:\n    - a: 1\n      b: 2\n    - a: 3\n"), { items: [{ a: 1, b: 2 }, { a: 3 }] }));
t("nested sequence", () => assert.deepEqual(y("a:\n  -\n    - 1\n    - 2\n"), { a: [[1, 2]] }));
t("plain scalar with a quote mid-value: ' #' still starts a comment", () => assert.deepEqual(y("note: say \"hi # there\"\n"), { note: "say \"hi" }));
t("tab indentation is rejected", () => yamlError("a:\n\t- 1\n", /tab indentation/));
t("block scalar is rejected", () => yamlError("a: |\n  x\n", /block scalar/));
t("multiple documents are rejected", () => yamlError("---\na: 1\n", /multiple documents/));
t("flow mapping is rejected", () => yamlError("a: {b: 1}\n", /flow mapping/));
t("JSON-invalid escape is a located YamlError, not a SyntaxError", () => yamlError("a: \"x\\e\"\n", /deps\.yaml:1: unsupported escape/));
t("integer beyond 2^53 is rejected", () => yamlError("a: 9007199254740993\n", /integer out of range/));
t("__proto__ is kept as an own key", () => { const d = parseYaml("__proto__: 1\n"); assert.equal(Object.hasOwn(d, "__proto__"), true); assert.equal(Object.getPrototypeOf(d), null); });
t("duplicate key is rejected", () => yamlError("a: 1\na: 2\n", /duplicate key/));

// ---- validator ----
const relPaths = { $ref: "#/$defs/relPaths" };
const v = (schema, value) => validate(schema, value, "", SCHEMA);
t("uniqueItems", () => assert.match(v(relPaths, ["a", "a"]).join(), /unique/));
t("relPath rejects a leading /", () => assert.match(v(relPaths, ["/abs"]).join(), /does not match/));
t("relPath rejects whitespace", () => assert.match(v(relPaths, ["a b"]).join(), /does not match/));
t("minItems", () => assert.match(v({ type: "array", minItems: 1 }, []).join(), /at least 1/));
t("wrong type", () => assert.match(v({ type: "integer" }, "3").join(), /must be integer \(got string\)/));
t("additionalProperties as a sub-schema validates the extras", () => assert.match(v({ type: "object", properties: {}, additionalProperties: { type: "integer" } }, { x: "s" }).join(), /\/x: must be integer/));
t("additionalProperties: true allows extras", () => assert.deepEqual(v({ type: "object", additionalProperties: true }, { x: 1 }), []));
t("const compares structurally", () => assert.deepEqual(v({ const: [1, { a: 2 }] }, [1, { a: 2 }]), []));
t("enum compares structurally", () => assert.match(v({ enum: [[1]] }, [2]).join(), /must be one of/));
t("not", () => assert.match(v({ not: { required: ["x"] } }, { x: 1 }).join(), /must not match/));
t("anyOf", () => assert.deepEqual(v({ anyOf: [{ type: "string" }, { type: "integer" }] }, 3), []));
t("unsupported keyword is a tool error", () => assert.throws(() => v({ oneOf: [] }, 1), /not supported/));

// ---- schema drift: every keyword the schema uses must be one the validator implements ----
t("the schema uses only supported keywords", () => {
  const ANNOTATIONS = new Set(["$schema", "$id", "$defs", "title", "description"]);
  const seen = new Set();
  const walk = (s, nameMap = false) => {
    if (Array.isArray(s)) return s.forEach((x) => walk(x));
    if (!s || typeof s !== "object") return;
    for (const [k, x] of Object.entries(s)) {
      if (nameMap) { walk(x); continue; }
      if (!ANNOTATIONS.has(k)) seen.add(k);
      if (k === "properties" || k === "$defs") walk(x, true);
      else if (typeof x === "object") walk(x);
    }
  };
  walk(SCHEMA);
  const missing = [...seen].filter((k) => !SUPPORTED_KEYWORDS.has(k));
  assert.deepEqual(missing, []);
});
t("deps.yaml passes its schema", () => {
  const doc = parseYaml(fs.readFileSync(path.join(HERE, "..", "..", "deps.yaml"), "utf8"));
  assert.deepEqual(validate(SCHEMA, doc), []);
});

// ---- fan-out split (tier-0 building blocks vs non-tier-0 domain dependencies) ----
const tempDirs = [];
function mkRepo(depsYaml, projects) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "check-deps-unit-"));
  tempDirs.push(dir);
  fs.writeFileSync(path.join(dir, "deps.yaml"), depsYaml);
  for (const [rel, refs] of Object.entries(projects)) {
    const abs = path.join(dir, rel);
    fs.mkdirSync(path.dirname(abs), { recursive: true });
    const items = refs.map((r) => `    <ProjectReference Include="${r}" />`).join("\n");
    fs.writeFileSync(abs, `<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n${items}\n  </ItemGroup>\n</Project>\n`);
  }
  return dir;
}

t("schema: tier0FanOut is optional and must be >= 1; DEPS-FANOUT-004 exception validates without excuses", () => {
  const base = {
    version: 1,
    limits: { projectFanOut: 4, thirdPartyFanOut: 6, exceptionMaxDays: 183 },
    packages: [{ id: "Kernel", kind: "package", tier: 0, projectPrefix: "Aw.Kernel", src: "src/Aw.Kernel", note: "k" }],
    edges: [],
    exceptions: [],
  };
  assert.deepEqual(validate(SCHEMA, base), []);
  assert.deepEqual(validate(SCHEMA, { ...base, limits: { ...base.limits, tier0FanOut: 6 } }), []);
  assert.match(validate(SCHEMA, { ...base, limits: { ...base.limits, tier0FanOut: 0 } }).join(), /tier0FanOut/);
  const validExc = { rule: "DEPS-FANOUT-004", subject: "Kernel", reason: "migration", recorded: "2026-10-10", expires: "2026-12-01" };
  assert.deepEqual(validate(SCHEMA, { ...base, exceptions: [validExc] }), []);
  assert.match(validate(SCHEMA, { ...base, exceptions: [{ ...validExc, excuses: { from: "Kernel", to: "Kernel", kind: "cli" } }] }).join(), /DEPS-CYCLE-001/);
});

t("CheckDeps_Tier0RefsExcludedFromDomainBudget", () => {
  const yaml = [
    "version: 1",
    "limits:",
    "  projectFanOut: 4",
    "  tier0FanOut: 6",
    "  thirdPartyFanOut: 6",
    "  exceptionMaxDays: 183",
    "packages:",
    "  - id: Kernel",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.Kernel",
    "    src: src/Aw.Kernel",
    "    note: kernel",
    "  - id: KernelData",
    "    kind: package",
    "    tier: 0",
    "    sublevel: 1",
    "    projectPrefix: Aw.Kernel.Data",
    "    src: src/Aw.Kernel.Data",
    "    note: data",
    "  - id: Redaction",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.Redaction",
    "    src: src/Redaction",
    "    note: redaction",
    "  - id: Embeddings",
    "    kind: package",
    "    tier: 0",
    "    sublevel: 1",
    "    projectPrefix: Aw.Embeddings",
    "    src: src/Embeddings",
    "    note: embeddings",
    "  - id: CodeIndex",
    "    kind: package",
    "    tier: 1",
    "    projectPrefix: Aw.CodeIndex",
    "    src: src/CodeIndex",
    "    note: code index",
    "edges:",
    "  - from: CodeIndex",
    "    to: Kernel",
    "    kind: project",
    "    status: current",
    "    note: k",
    "  - from: CodeIndex",
    "    to: KernelData",
    "    kind: project",
    "    status: current",
    "    note: kd",
    "  - from: CodeIndex",
    "    to: Redaction",
    "    kind: project",
    "    status: current",
    "    note: r",
    "  - from: CodeIndex",
    "    to: Embeddings",
    "    kind: project",
    "    status: current",
    "    note: e",
    "exceptions: []",
    "",
  ].join("\n");
  const dir = mkRepo(yaml, {
    "src/Aw.Kernel/Aw.Kernel.csproj": [],
    "src/Aw.Kernel.Data/Aw.Kernel.Data.csproj": [],
    "src/Redaction/Aw.Redaction.csproj": [],
    "src/Embeddings/Aw.Embeddings.csproj": [],
    "src/CodeIndex/Aw.CodeIndex.Core/Aw.CodeIndex.Core.csproj": ["../../Aw.Kernel/Aw.Kernel.csproj"],
    "src/CodeIndex/Aw.CodeIndex.Infrastructure/Aw.CodeIndex.Infrastructure.csproj": [
      "../Aw.CodeIndex.Core/Aw.CodeIndex.Core.csproj",
      "../../Aw.Kernel/Aw.Kernel.csproj",
      "../../Aw.Kernel.Data/Aw.Kernel.Data.csproj",
      "../../Redaction/Aw.Redaction.csproj",
      "../../Embeddings/Aw.Embeddings.csproj",
    ],
  });
  const res = check(dir, "2026-10-10");
  assert.deepEqual(res.fails, []);
});

t("CheckDeps_DomainFanOutStillEnforcedAtFour", () => {
  const pkgs = ["D1", "D2", "D3", "D4"].map((id) =>
    `  - id: ${id}\n    kind: package\n    tier: 1\n    projectPrefix: Aw.${id}\n    src: src/${id}\n    note: ${id}`,
  );
  const edges = ["D1", "D2", "D3", "D4"].map((id) =>
    `  - from: App\n    to: ${id}\n    kind: project\n    status: current\n    note: ${id}`,
  );
  const yaml = [
    "version: 1",
    "limits:",
    "  projectFanOut: 4",
    "  tier0FanOut: 6",
    "  thirdPartyFanOut: 6",
    "  exceptionMaxDays: 183",
    "packages:",
    "  - id: Kernel",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.Kernel",
    "    src: src/Aw.Kernel",
    "    note: kernel",
    ...pkgs,
    "  - id: App",
    "    kind: package",
    "    tier: 2",
    "    projectPrefix: Aw.App",
    "    src: src/App",
    "    note: app",
    "edges:",
    "  - from: App",
    "    to: Kernel",
    "    kind: project",
    "    status: current",
    "    note: k",
    ...edges,
    "exceptions: []",
    "",
  ].join("\n");
  const dir = mkRepo(yaml, {
    "src/Aw.Kernel/Aw.Kernel.csproj": [],
    "src/D1/Aw.D1.Core/Aw.D1.Core.csproj": [],
    "src/D2/Aw.D2.Core/Aw.D2.Core.csproj": [],
    "src/D3/Aw.D3.Core/Aw.D3.Core.csproj": [],
    "src/D4/Aw.D4.Core/Aw.D4.Core.csproj": [],
    "src/App/Aw.App.Core/Aw.App.Core.csproj": ["../../Aw.Kernel/Aw.Kernel.csproj"],
    "src/App/Aw.App.Features/Aw.App.Features.csproj": [
      "../Aw.App.Core/Aw.App.Core.csproj",
      "../../Aw.Kernel/Aw.Kernel.csproj",
      "../../D1/Aw.D1.Core/Aw.D1.Core.csproj",
      "../../D2/Aw.D2.Core/Aw.D2.Core.csproj",
      "../../D3/Aw.D3.Core/Aw.D3.Core.csproj",
      "../../D4/Aw.D4.Core/Aw.D4.Core.csproj",
    ],
  });
  const res = check(dir, "2026-10-10");
  assert.equal(res.fails.length, 1);
  assert.equal(res.fails[0].rule, "DEPS-FANOUT-002");
  assert.equal(
    res.fails[0].measured,
    "Aw.App.Features references 5 non-tier-0 in-repo projects (Aw.App.Core, Aw.D1.Core, Aw.D2.Core, Aw.D3.Core, Aw.D4.Core)",
  );
  assert.match(res.fails[0].fix, /split Aw\.App\.Features, or record a DEPS-FANOUT-002 exception for App/);
});

t("CheckDeps_Tier0FanOutEnforcedAndExceptionValidated", () => {
  const t0 = ["T0A", "T0B", "T0C", "T0D", "T0E", "T0F", "T0G"];
  const makeYaml = (exceptionsBlock) => [
    "version: 1",
    "limits:",
    "  projectFanOut: 4",
    "  tier0FanOut: 6",
    "  thirdPartyFanOut: 6",
    "  exceptionMaxDays: 183",
    "packages:",
    ...t0.map((id) => `  - id: ${id}\n    kind: package\n    tier: 0\n    projectPrefix: Aw.${id}\n    src: src/${id}\n    note: ${id}`),
    "  - id: CodeIndex",
    "    kind: package",
    "    tier: 1",
    "    projectPrefix: Aw.CodeIndex",
    "    src: src/CodeIndex",
    "    note: code index",
    "edges:",
    ...t0.map((id) => `  - from: CodeIndex\n    to: ${id}\n    kind: project\n    status: current\n    note: ${id}`),
    exceptionsBlock,
    "",
  ].join("\n");
  const projects = Object.fromEntries([
    ...t0.map((id) => [`src/${id}/Aw.${id}.csproj`, []]),
    ["src/CodeIndex/Aw.CodeIndex.Core/Aw.CodeIndex.Core.csproj", ["../../T0A/Aw.T0A.csproj"]],
    [
      "src/CodeIndex/Aw.CodeIndex.Infrastructure/Aw.CodeIndex.Infrastructure.csproj",
      ["../Aw.CodeIndex.Core/Aw.CodeIndex.Core.csproj", ...t0.map((id) => `../../${id}/Aw.${id}.csproj`)],
    ],
  ]);

  const unexcepted = mkRepo(makeYaml("exceptions: []"), projects);
  const resFail = check(unexcepted, "2026-10-10");
  assert.equal(resFail.fails.length, 1);
  assert.equal(resFail.fails[0].rule, "DEPS-FANOUT-004");
  assert.equal(
    resFail.fails[0].measured,
    "Aw.CodeIndex.Infrastructure references 7 tier-0 projects (Aw.T0A, Aw.T0B, Aw.T0C, Aw.T0D, Aw.T0E, Aw.T0F, Aw.T0G)",
  );
  assert.match(resFail.fails[0].limit, /^6 tier-0 projects per project \(limits\.tier0FanOut/);
  assert.match(resFail.fails[0].fix, /drop unused tier-0 refs from Aw\.CodeIndex\.Infrastructure, or record a dated DEPS-FANOUT-004 exception for CodeIndex in deps\.yaml/);

  const excYaml = makeYaml([
    "exceptions:",
    "  - rule: DEPS-FANOUT-004",
    "    subject: CodeIndex",
    "    reason: temporary tier-0 fan-out during migration",
    "    recorded: 2026-10-10",
    "    expires: 2026-12-01",
  ].join("\n"));
  assert.deepEqual(validate(SCHEMA, parseYaml(excYaml)), []);
  const exceptedRepo = mkRepo(excYaml, projects);
  const resPass = check(exceptedRepo, "2026-10-10");
  assert.deepEqual(resPass.fails, []);
  assert.ok(resPass.info.some((line) => line.includes("exception DEPS-FANOUT-004 CodeIndex (expires 2026-12-01)")));
});

t("tier0FanOut omitted falls back to limits.projectFanOut", () => {
  const yaml = [
    "version: 1",
    "limits:",
    "  projectFanOut: 2",
    "  thirdPartyFanOut: 6",
    "  exceptionMaxDays: 183",
    "packages:",
    "  - id: T0A",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.T0A",
    "    src: src/T0A",
    "    note: a",
    "  - id: T0B",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.T0B",
    "    src: src/T0B",
    "    note: b",
    "  - id: T0C",
    "    kind: package",
    "    tier: 0",
    "    projectPrefix: Aw.T0C",
    "    src: src/T0C",
    "    note: c",
    "  - id: App",
    "    kind: package",
    "    tier: 1",
    "    projectPrefix: Aw.App",
    "    src: src/App",
    "    note: app",
    "edges:",
    "  - from: App",
    "    to: T0A",
    "    kind: project",
    "    status: current",
    "    note: a",
    "  - from: App",
    "    to: T0B",
    "    kind: project",
    "    status: current",
    "    note: b",
    "  - from: App",
    "    to: T0C",
    "    kind: project",
    "    status: current",
    "    note: c",
    "exceptions: []",
    "",
  ].join("\n");
  const dir = mkRepo(yaml, {
    "src/T0A/Aw.T0A.csproj": [],
    "src/T0B/Aw.T0B.csproj": [],
    "src/T0C/Aw.T0C.csproj": [],
    "src/App/Aw.App.Infrastructure/Aw.App.Infrastructure.csproj": [
      "../../T0A/Aw.T0A.csproj",
      "../../T0B/Aw.T0B.csproj",
      "../../T0C/Aw.T0C.csproj",
    ],
  });
  const res = check(dir, "2026-10-10");
  assert.equal(res.fails.length, 1);
  assert.equal(res.fails[0].rule, "DEPS-FANOUT-004");
  assert.match(res.fails[0].limit, /^2 tier-0 projects per project \(limits\.tier0FanOut, defaulting to limits\.projectFanOut/);
});

for (const d of tempDirs) fs.rmSync(d, { recursive: true, force: true });

if (failures.length) { console.log(failures.map((f) => `FAIL ${f}`).join("\n")); console.log(`${passed} passed, ${failures.length} failed`); process.exitCode = 1; }
else console.log(`${passed} passed`);
