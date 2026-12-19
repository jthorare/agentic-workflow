#!/usr/bin/env node
// scripts/check-diagram-specs.mjs: the diagram format registry and the .diagram.json specs.
//
//   node scripts/check-diagram-specs.mjs [--root DIR]            registry self-check (no arguments)
//   node scripts/check-diagram-specs.mjs [--root DIR] <file|dir>...   validate specs
//
// Registry self-check:
// 1. schemas/diagram-spec.schema.json compiles under Ajv 8's Ajv2020.
// 2. The format ids of the schema enum, skills/_shared/diagram-formats.json and the table in diagram-formats.md are the same 15.
// 3. Every file in tests/fixtures/diagram-specs/ named by manifest.json has its expected verdict (a valid spec passes
//    schema and reference checks; an invalid one fails at least one), and no fixture is missing from the manifest.
// Spec mode checks each file (a directory means every *.diagram.json in it, not recursive): the schema, then the references
// the schema cannot say (an er-schema ref to a missing column, a message from an unknown actor, a series shorter than x).
// Exit codes: 0 ok, 1 the registry self-check found drift, 2 a spec is malformed or the tool failed (missing Ajv: run
// `npm ci --prefix scripts`). One line per finding: `<file>: <json path> <message>`.
// No tldraw app is needed.

import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));

let Ajv2020;
try {
  Ajv2020 = createRequire(path.join(HERE, "package.json"))("ajv/dist/2020").default;
} catch (e) {
  console.error(`check-diagram-specs: Ajv is not installed (${e.code ?? e.message}); run: npm ci --prefix scripts`);
  process.exit(2);
}

/** Compile the schema once. `root` is the toolkit or repo root that holds schemas/. */
export function makeValidator(root) {
  const schema = JSON.parse(fs.readFileSync(path.join(root, "schemas/diagram-spec.schema.json"), "utf8"));
  const ajv = new Ajv2020({ strict: false, allErrors: true });
  return { schema, validate: ajv.compile(schema) };
}

/** References and shapes the schema cannot express. Returns `["<json path> <message>", ...]`. */
export function semanticErrors(spec) {
  const out = [];
  const bad = (p, m) => out.push(`${p} ${m}`);
  switch (spec.format) {
    case "er-schema": {
      const cols = new Map((spec.tables ?? []).map((t) => [t.name, new Set(t.columns.map((c) => c.name))]));
      if (cols.size !== (spec.tables ?? []).length) bad("/tables", "has a duplicate table name");
      spec.tables.forEach((t, i) => { if (new Set(t.columns.map((c) => c.name)).size !== t.columns.length) bad(`/tables/${i}/columns`, `has a duplicate column name in "${t.name}"`); });
      const groupNames = new Set((spec.groups ?? []).map((g) => g.name));
      spec.tables.forEach((t, i) => { if (t.group && !groupNames.has(t.group)) bad(`/tables/${i}/group`, `names group "${t.group}" that is not in groups`); });
      (spec.refs ?? []).forEach((r, i) => {
        for (const side of ["from", "to"]) {
          const [t, c] = r[side].split(".");
          if (!cols.has(t)) bad(`/refs/${i}/${side}`, `names table "${t}" that is not in tables`);
          else if (!cols.get(t).has(c)) bad(`/refs/${i}/${side}`, `names column "${r[side]}" that does not exist`);
        }
      });
      (spec.groups ?? []).forEach((g, i) => g.tables.forEach((t) => { if (!cols.has(t)) bad(`/groups/${i}`, `names table "${t}" that is not in tables`); }));
      break;
    }
    case "sequence-rail":
      spec.messages.forEach((m, i) => {
        for (const side of ["from", "to"]) if (!spec.actors.includes(m[side])) bad(`/messages/${i}/${side}`, `names actor "${m[side]}" that is not in actors`);
      });
      (spec.windows ?? []).forEach((w, i) => {
        if (w.to < w.from || w.to >= spec.messages.length) bad(`/windows/${i}`, `spans messages ${w.from}..${w.to} outside 0..${spec.messages.length - 1}`);
      });
      break;
    case "calendar":
      spec.events.forEach((e, i) => {
        const end = e.end ?? e.start + 1;
        if (e.start >= spec.slots.length) bad(`/events/${i}/start`, `is slot ${e.start}, there are ${spec.slots.length} slots`);
        if (end <= e.start || end > spec.slots.length) bad(`/events/${i}/end`, `is ${end}, it must be after start and at most ${spec.slots.length}`);
      });
      (spec.markers ?? []).forEach((m, i) => { if (m.at >= spec.slots.length) bad(`/markers/${i}/at`, `is slot ${m.at}, there are ${spec.slots.length} slots`); });
      break;
    case "swimlane-timeline":
      spec.lanes.forEach((l, li) => l.bars.forEach((b, bi) => {
        if (b.end <= b.start || b.end > spec.ticks.length) bad(`/lanes/${li}/bars/${bi}`, `spans ticks ${b.start}..${b.end}, it must end after it starts and at most ${spec.ticks.length}`);
      }));
      break;
    case "line-chart":
      spec.series.forEach((s, i) => { if (s.values.length !== spec.x.length) bad(`/series/${i}/values`, `has ${s.values.length} values, x has ${spec.x.length}`); });
      break;
    case "heatmap-matrix":
      if (spec.cells.length !== spec.rows.length) bad("/cells", `has ${spec.cells.length} rows, rows has ${spec.rows.length}`);
      spec.cells.forEach((r, i) => { if (r.length !== spec.columns.length) bad(`/cells/${i}`, `has ${r.length} cells, columns has ${spec.columns.length}`); });
      break;
    case "anatomy-callout":
      spec.callouts.forEach((c, i) => { if (c.line >= spec.artifact.lines.length) bad(`/callouts/${i}/line`, `is line ${c.line}, the artifact has ${spec.artifact.lines.length} lines`); });
      break;
    case "funnel":
      spec.stages.forEach((s, i) => { if (i > 0 && s.value > spec.stages[i - 1].value) bad(`/stages/${i}/value`, `is larger than the stage before it`); });
      break;
    default:
  }
  return out;
}

/** Findings for one parsed spec: schema errors first, references only when the schema passes. */
export function specFindings(v, spec) {
  if (!v.validate(spec)) return [...new Set(v.validate.errors.filter((e) => e.keyword !== "if").map((e) => `${e.instancePath || "/"} ${e.message}${e.params?.additionalProperty ? ` (${e.params.additionalProperty})` : ""}${e.params?.unevaluatedProperty ? ` (${e.params.unevaluatedProperty})` : ""}`))];
  return semanticErrors(spec);
}

function findingsForFile(v, file) {
  let spec;
  try { spec = JSON.parse(fs.readFileSync(file, "utf8")); } catch (e) { return [`/ is not JSON: ${e.message}`]; }
  return specFindings(v, spec);
}

function main() {
  const argv = process.argv.slice(2);
  const ri = argv.indexOf("--root");
  if (ri >= 0 && !argv[ri + 1]) { console.error("check-diagram-specs: --root needs a directory"); process.exit(2); }
  const ROOT = ri >= 0 ? path.resolve(argv[ri + 1]) : path.join(HERE, "..");
  const targets = argv.filter((a, i) => a !== "--root" && (ri < 0 || i !== ri + 1));
  let v;
  try { v = makeValidator(ROOT); } catch (e) { console.error(`check-diagram-specs: schema does not compile: ${e.message}`); process.exit(2); }

  if (targets.length) {
    const files = [];
    for (const t of targets) {
      if (!fs.existsSync(t)) { console.error(`${t}: no such file or directory`); process.exit(2); }
      if (fs.statSync(t).isDirectory()) fs.readdirSync(t).filter((f) => f.endsWith(".diagram.json")).sort().forEach((f) => files.push(path.join(t, f)));
      else files.push(t);
    }
    if (!files.length) { console.error(`no .diagram.json files in ${targets.join(", ")}`); process.exit(2); }
    let bad = 0;
    for (const f of files) for (const m of findingsForFile(v, f)) { console.error(`${f}: ${m}`); bad++; }
    if (bad) process.exit(2);
    console.log(`ok: ${files.length} spec${files.length === 1 ? "" : "s"} valid`);
    return;
  }

  const failures = [];
  let schemaIds = [], listed = new Set();
  try {
    const fail = (where, msg) => failures.push(`${where}: ${msg}`);
    const rel = (p) => path.join(ROOT, p);
    const ids = (a) => [...new Set(a)].sort();
    const same = (where, got, want, label) => {
      const miss = want.filter((x) => !got.includes(x)), extra = got.filter((x) => !want.includes(x));
      if (miss.length) fail(where, `${label} is missing ${miss.join(", ")}`);
      if (extra.length) fail(where, `${label} has extra ${extra.join(", ")}`);
    };
    schemaIds = v.schema.$defs.formatId.enum;
    if (schemaIds.length !== 15) fail("schemas/diagram-spec.schema.json", `formatId has ${schemaIds.length} ids, the registry has 15`);
    const reg = JSON.parse(fs.readFileSync(rel("skills/_shared/diagram-formats.json"), "utf8"));
    const jsonIds = reg.formats.map((f) => f.id);
    if (ids(jsonIds).length !== jsonIds.length) fail("skills/_shared/diagram-formats.json", "has a duplicate id");
    same("skills/_shared/diagram-formats.json", ids(jsonIds), ids(schemaIds), "ids");
    const mdText = fs.readFileSync(rel("skills/_shared/diagram-formats.md"), "utf8");
    const mdIds = [...mdText.matchAll(/^\| `([a-z-]+)` \|/gm)].map((m) => m[1]);
    same("skills/_shared/diagram-formats.md", ids(mdIds), ids(schemaIds), "table ids");
    if (!/^## No default flowchart$/m.test(mdText)) fail("skills/_shared/diagram-formats.md", 'no "## No default flowchart" section');
    // every schema branch exists for every id
    for (const id of schemaIds) if (!v.schema.allOf.some((b) => b.if?.properties?.format?.const === id)) fail("schemas/diagram-spec.schema.json", `no payload branch for ${id}`);

    const dir = rel("tests/fixtures/diagram-specs");
    const manifest = JSON.parse(fs.readFileSync(path.join(dir, "manifest.json"), "utf8"));
    listed = new Set();
    for (const [verdict, rows] of [["valid", manifest.valid ?? []], ["invalid", manifest.invalid ?? []]]) {
      for (const row of rows) {
        const file = typeof row === "string" ? row : row.file;
        listed.add(file);
        const p = path.join(dir, file);
        if (!fs.existsSync(p)) { fail(`tests/fixtures/diagram-specs/${file}`, "is in manifest.json but does not exist"); continue; }
        const found = findingsForFile(v, p);
        if (verdict === "valid" && found.length) fail(`tests/fixtures/diagram-specs/${file}`, `should be valid: ${found[0]}`);
        if (verdict === "invalid" && !found.length) fail(`tests/fixtures/diagram-specs/${file}`, `should be invalid (${row.reason ?? "no reason given"}) but passes`);
        if (verdict === "invalid" && !row.reason) fail("tests/fixtures/diagram-specs/manifest.json", `${file} has no reason`);
      }
    }
    for (const sub of ["valid", "invalid"]) for (const f of fs.readdirSync(path.join(dir, sub)))
      if (!listed.has(`${sub}/${f}`)) fail(`tests/fixtures/diagram-specs/${sub}/${f}`, "is not in manifest.json");
    const validFormats = (manifest.valid ?? []).filter((f) => fs.existsSync(path.join(dir, f))).map((f) => JSON.parse(fs.readFileSync(path.join(dir, f), "utf8")).format);
    same("tests/fixtures/diagram-specs/manifest.json", ids(validFormats), ids(schemaIds), "valid fixtures cover formats; they");


  } catch (e) { console.error(`check-diagram-specs: ${e.message}`); process.exit(2); }
  if (failures.length) { console.error(failures.join("\n")); process.exit(1); }
  console.log(`ok: ${schemaIds.length} formats agree across schema, JSON and markdown; ${listed.size} fixtures have their verdict`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
