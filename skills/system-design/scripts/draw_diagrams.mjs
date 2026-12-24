#!/usr/bin/env node
// mermaid -> tldraw offline -> project styling -> lint -> save -> one SVG per diagram.
// One tldraw page per diagram. Re-runnable: each page is cleared and redrawn.
//
// Usage: node draw_diagrams.mjs --spec <dir> --out <dir> [--name <doc-name>] [--only <key>] [--theme dark|light] [--max-nodes N]
//        node draw_diagrams.mjs --spec <dir> --check [--only <key>] [--max-nodes N]     the node cap only; no tldraw needed
//   <dir>/<key>.mmd      mermaid source (flowchart TB|LR, stateDiagram-v2): branching control flow and state machines only
//   <dir>/<key>.diagram.json   one of the 15 formats of skills/_shared/diagram-formats.md (calendar, queue, bar-chart, ...), laid out by
//                        renderers/ and drawn straight into tldraw. Checked against schemas/diagram-spec.schema.json first. A key may be
//                        a .mmd or a .diagram.json, never both.
//   <dir>/colors.json    optional { "<key>": [["substring of node text", "blue"], ...] }; first match wins, default grey
//   --out                where <name>.tldraw (created via POST /api/docs/create) and <key>.svg land
//   --theme              dark (default) or light. dark exports the SVG with tldraw's darkMode export option, then swaps tldraw's
//                        dark palette for Sindri's by role (SINDRI below); the saved .tldraw doc itself stays theme-neutral.
//   --name               tldraw doc name (default: basename of --out). Always your OWN doc; never another session's.
//   --max-nodes          the node cap per diagram (default 12). A diagram over it is not drawn: split it into focused diagrams
//                        (system overview, worked data flow, state lifecycle, PR order as pr-dag.mmd) so each stays legible at
//                        1280 px without zooming. Raise the cap only for a diagram that must show every node.
// Needs the tldraw offline app running (not for --check). Exit: 0 drawn (or --check passed), 1 app not running, API error, or a
// .diagram.json that still has growY or lint findings after one retry with wider text (nothing exported for it), 2 bad arguments,
// no diagrams, a key in both formats, or an invalid .diagram.json (schema, reference, or a renderer that cannot lay it out; --check needs no tldraw), 3 a diagram over
// the node cap (nothing drawn).
// Colors are tldraw's names. Role mapping: blue = primary/new, violet = secondary/flagged, green = outcome, red = alert, grey = existing/context.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { buildScene } from "./renderers/index.mjs";
import { execCode } from "./renderers/layout.mjs";

const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > -1 ? process.argv[i + 1] : d; };
const SPEC = arg("spec"), OUT = arg("out"), ONLY = arg("only"), THEME = arg("theme", "dark");
const CHECK = process.argv.includes("--check"), MAX_NODES = Number(arg("max-nodes", "12"));
if (THEME !== "dark" && THEME !== "light") { console.error("--theme is dark or light"); process.exit(2); }
if (!Number.isInteger(MAX_NODES) || MAX_NODES < 1) { console.error("--max-nodes is a whole number of 1 or more"); process.exit(2); }
if (!SPEC || (!OUT && !CHECK)) {
  console.error("usage: draw_diagrams.mjs --spec <dir> --out <dir> [--name n] [--only key] [--theme dark|light] [--max-nodes N] | --spec <dir> --check");
  process.exit(2);
}
const DARK = THEME === "dark";
// Nodes in one mermaid diagram: flowchart node ids (a shape's label is not a node) or stateDiagram states ([*] is not one).
function countNodes(src) {
  const lines = src.split("\n").map((l) => l.replace(/%%.*$/, "").trim()).filter(Boolean);
  const state = /^stateDiagram/.test(lines[0] ?? "");
  const ids = new Set();
  const add = (t) => { const m = /^([A-Za-z_][\w.-]*)$/.exec(t.trim()); if (m && !["end", "direction"].includes(m[1])) ids.add(m[1]); };
  for (let l of lines.slice(1)) {
    if (/^(subgraph\b|end$|classDef\b|class\b|style\b|linkStyle\b|click\b|direction\b|note\b|accTitle|accDescr|title\b)/.test(l)) continue;
    l = l.replace(/"[^"]*"/g, '""');
    if (state) {
      const named = /^state\s+""\s+as\s+(\S+)/.exec(l) ?? /^state\s+([^\s{]+)/.exec(l);
      if (named) { add(named[1]); continue; }
      l = l.replace(/\s*:.*$/, "");
      for (const part of l.split(/\s*-->\s*/)) if (!/\[\*\]/.test(part)) add(part);
      continue;
    }
    l = l.replace(/\|[^|]*\|/g, " ").replace(/:::[\w-]+/g, "");
    for (let prev; prev !== l;) { prev = l; l = l.replace(/[[({][^[\](){}]*[\])}]/g, ""); }
    l = l.replace(/(\w)>[^\]]*\]/g, "$1");
    l = l.replace(/\s(--|==|-\.)\s[^>]*?(-->|==>|\.->|---)/g, " --> ");
    for (const part of l.split(/\s*(?:<?[-=.]{2,}[>ox]?|&)\s*/)) add(part);
  }
  return ids.size;
}

// Sindri's colors per role (Tokens.axaml; skills/system-design/assets/sindri-tokens.json): `solid` is the stroke and the label,
// `semi` the node fill. blue = primary, violet = flagged, green = outcome, red = alert, grey = context. Label colors are the
// lighter Sindri variants (primary-hover for blue) so text keeps its contrast on the dark page.
const SINDRI = {
  blue: { solid: "#828fff", semi: "#1d2036" },
  violet: { solid: "#a78bfa", semi: "#170f2a" },
  green: { solid: "#27a644", semi: "#06180b" },
  red: { solid: "#eb5757", semi: "#220d0e" },
  grey: { solid: "#8a8f98", semi: "#141516" },
};
// tldraw's own dark palette cannot be named in the shape props (only its color names), so the real hex of each role is read
// back from the app: one shape per used color is exported alone with darkMode, and its stroke and fill are the pair to swap.
const mix = (a, b, t) => "#" + [1, 3, 5].map((i) => Math.round(parseInt(a.slice(i, i + 2), 16) * (1 - t) + parseInt(b.slice(i, i + 2), 16) * t).toString(16).padStart(2, "0")).join("");
function remapPalette(svg, found) {
  let out = svg;
  const hex = (h) => (h ?? "").toLowerCase();
  const rgb = (h) => (/^#[0-9a-f]{6}$/i.test(h ?? "") ? `rgb(${parseInt(h.slice(1, 3), 16)}, ${parseInt(h.slice(3, 5), 16)}, ${parseInt(h.slice(5, 7), 16)})` : null);
  // tldraw's dark `semi` fill is one hex for every color, so a shape's role is only known from its stroke: each export writes
  // `<path fill=SEMI/>` and then `<path ... stroke=SOLID/>` inside one <g>. Rewrite those fills by stroke first.
  const byStroke = new Map(Object.entries(found).filter(([r, v]) => SINDRI[r] && v.solid).map(([r, v]) => [hex(v.solid), r]));
  const semis = new Set(Object.values(found).map((v) => hex(v.semi)).filter(Boolean));
  out = out.replace(/<path fill="(#[0-9a-fA-F]{6})"([^>]*)\/>(<path [^>]*?stroke="(#[0-9a-fA-F]{6})")/g, (m, fill, rest, tail, stroke) => {
    const role = byStroke.get(hex(stroke));
    if (!role) return m;
    if (semis.has(hex(fill))) return `<path fill="${SINDRI[role].semi}"${rest}/>${tail}`;
    if (hex(found[role].fill) === hex(fill)) return `<path fill="${mix(SINDRI[role].solid, "#010102", 0.55)}"${rest}/>${tail}`; // a solid fill: the role color at 45% over the canvas
    return m;
  });
  for (const [role, { solid, semi }] of Object.entries(found)) {
    const to = SINDRI[role];
    if (!to) continue;
    if (solid) {
      out = out.replaceAll(new RegExp(solid, "gi"), to.solid);
      const from = rgb(solid);
      if (from) out = out.replaceAll(from, rgb(to.solid)); // text colors are written as rgb()
    }
    // a semi fill shared by every role stays for shapes the pairing did not reach: the neutral grey one
    if (semi && (role === "grey" || semis.size > 1)) out = out.replaceAll(new RegExp(semi, "gi"), to.semi);
  }
  return out;
}
async function call(method, p, body) {
  const { port, token } = JSON.parse(fs.readFileSync(SJ, "utf8")); // re-read: token is per launch
  const res = await fetch(`http://localhost:${port}${p}`, {
    method,
    headers: { authorization: `Bearer ${token}`, "content-type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const json = await res.json();
  if (!res.ok || json.success === false) throw new Error(`${p}: ${JSON.stringify(json).slice(0, 600)}`);
  return json;
}

const files = fs.readdirSync(SPEC);
const diagrams = Object.fromEntries(files.filter((f) => f.endsWith(".mmd")).map((f) => [f.slice(0, -4), fs.readFileSync(path.join(SPEC, f), "utf8")]));
const specFiles = files.filter((f) => f.endsWith(".diagram.json")).sort();
const specs = {};
if (specFiles.length) {
  // skills/system-design/scripts/ -> the toolkit root that holds schemas/ and scripts/check-diagram-specs.mjs
  const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../..");
  const { makeValidator, specFindings } = await import(path.join(ROOT, "scripts/check-diagram-specs.mjs"));
  const v = makeValidator(ROOT);
  let invalid = 0;
  for (const f of specFiles) {
    const key = f.slice(0, -".diagram.json".length);
    if (key in diagrams) { console.error(`${key}: both ${key}.mmd and ${f} exist; keep one`); invalid++; continue; }
    let spec;
    try { spec = JSON.parse(fs.readFileSync(path.join(SPEC, f), "utf8")); } catch (e) { console.error(`${f}: / is not JSON: ${e.message}`); invalid++; continue; }
    const found = specFindings(v, spec);
    for (const m of found) console.error(`${f}: ${m}`);
    if (found.length) invalid++; else specs[key] = spec;
  }
  if (invalid) process.exit(2);
}
if (!Object.keys(diagrams).length && !Object.keys(specs).length) { console.error(`no .mmd or .diagram.json files in ${SPEC}`); process.exit(2); }
const over = Object.entries(diagrams).filter(([k]) => !ONLY || k === ONLY).map(([k, src]) => [k, countNodes(src)]).filter(([, n]) => n > MAX_NODES);
for (const [k, n] of over)
  console.error(`${k}: ${n} nodes, the cap is ${MAX_NODES}; split it into focused diagrams (overview, data flow, lifecycle, pr-dag)`);
if (over.length) process.exit(3);
if (CHECK) {
  for (const [key, spec] of Object.entries(specs)) {
    try { buildScene(spec); } catch (e) { console.error(`${key}.diagram.json: the ${spec.format} renderer cannot lay this spec out: ${e.message}`); process.exit(2); }
  }
  console.log(`ok: ${Object.keys(diagrams).length} mermaid diagram(s) have at most ${MAX_NODES} nodes; ${Object.keys(specs).length} format spec(s) valid`);
  process.exit(0);
}
const NAME = arg("name", path.basename(path.resolve(OUT)));
// Where the running app writes its port and token. Override with TLDRAW_SERVER_JSON.
const SJ = process.env.TLDRAW_SERVER_JSON ?? (process.platform === "darwin"
  ? `${process.env.HOME}/Library/Application Support/tldraw/server.json`
  : `${process.env.XDG_CONFIG_HOME ?? `${process.env.HOME}/.config`}/tldraw/server.json`);
if (!fs.existsSync(SJ)) { console.error(`tldraw offline is not running (no ${SJ}); start the app or set TLDRAW_SERVER_JSON`); process.exit(1); }


const colorsPath = path.join(SPEC, "colors.json");
const COLOR_RULES = fs.existsSync(colorsPath) ? JSON.parse(fs.readFileSync(colorsPath, "utf8")) : {};
fs.mkdirSync(OUT, { recursive: true });

const docs = (await call("POST", "/api/search", { code: `return await api.getDocs({ name: ${JSON.stringify(NAME)} })` })).result;
let docId = docs?.[0]?.id;
if (!docId) {
  const created = await call("POST", "/api/docs/create", { name: NAME, directory: path.resolve(OUT) });
  docId = created.id ?? created.result?.id;
}
console.log("doc", docId);

for (const [key, src] of Object.entries(diagrams)) {
  if (ONLY && key !== ONLY) continue;
  const code = `
    let page = editor.getPages().find(p => p.name === ${JSON.stringify(key)});
    if (!page) { editor.createPage({ name: ${JSON.stringify(key)} }); page = editor.getPages().find(p => p.name === ${JSON.stringify(key)}); }
    editor.setCurrentPage(page.id);
    const old = [...editor.getCurrentPageShapeIds()];
    if (old.length) editor.deleteShapes(old);
    await helpers.mermaid(${JSON.stringify(src)});
    const COLORS = ${JSON.stringify(COLOR_RULES[key] ?? [])};
    const plain = (sh) => sh.props.richText ? helpers.richTextToPlainText(sh.props.richText) : (sh.props.name ?? "");
    const updates = [];
    for (const id of editor.getCurrentPageShapeIds()) {
      const sh = editor.getShape(id);
      if (sh.type === "geo") {
        const hit = COLORS.find(([needle]) => plain(sh).includes(needle));
        updates.push({ id, type: "geo", props: { font: "sans", size: "m", dash: "solid", fill: "semi", color: hit ? hit[1] : "grey" } });
      } else if (sh.type === "arrow") {
        updates.push({ id, type: "arrow", props: { font: "sans", size: "m", color: "grey" } });
      } else if (sh.type === "text") {
        updates.push({ id, type: "text", props: { font: "sans" } });
      }
    }
    editor.updateShapes(updates);
    const { lints } = helpers.getLints();
    const ids = [...editor.getCurrentPageShapeIds()];
    const DARK = ${DARK};
    const svg = await editor.getSvgString(ids, { background: false, padding: 24, darkMode: DARK });
    // dark: read back tldraw's dark hex for each role in use (stroke = first stroke, fill = first fill that differs from it)
    const found = {};
    if (DARK) {
      const used = new Set(["grey"]);
      for (const id of ids) { const sh = editor.getShape(id); if (sh.type === "geo") used.add(sh.props.color); }
      for (const role of used) {
        const probe = ids.find((id) => { const sh = editor.getShape(id); return sh.type === "geo" && sh.props.color === role; });
        if (!probe) continue;
        const one = (await editor.getSvgString([probe], { background: false, padding: 0, darkMode: true }))?.svg ?? "";
        const solid = (one.match(/stroke="(#[0-9a-fA-F]{6})"/) ?? [])[1];
        const semi = [...one.matchAll(/fill="(#[0-9a-fA-F]{6})"/g)].map((m) => m[1]).find((h) => h.toLowerCase() !== (solid ?? "").toLowerCase());
        found[role] = { solid, semi };
      }
    }
    await helpers.saveDoc();
    return { shapes: ids.length, lints, svg: svg?.svg, found };
  `;
  const { shapes, lints, svg: raw, found } = (await call("POST", `/api/doc/${docId}/exec`, { code })).result;
  let svg = raw;
  if (DARK) {
    const mapped = Object.values(found ?? {}).filter((p) => p.solid).length;
    if (!mapped) console.error(`${key}: could not read tldraw's dark palette; kept its own dark colors`);
    else svg = remapPalette(raw, found);
  }
  fs.writeFileSync(path.join(OUT, `${key}.svg`), svg);
  console.log(key, "shapes", shapes, "lints", JSON.stringify(lints).slice(0, 300), "svg bytes", svg.length);
}

// .diagram.json: lay out in Node, draw in tldraw, read back growY and lints. A miss retries once with text estimates 20% wider.
const darkFor = (spec) => (process.argv.includes("--theme") ? THEME : spec.theme ?? THEME) === "dark";
async function drawSpec(key, spec) {
  const dark = darkFor(spec);
  try { buildScene(spec); } catch (e) { console.error(`${key}.diagram.json: the ${spec.format} renderer cannot lay this spec out: ${e.message}`); process.exit(2); }
  const run = async (k) => {
    const scene = buildScene(spec, k);
    const code = `
      let page = editor.getPages().find(p => p.name === ${JSON.stringify(key)});
      if (!page) { editor.createPage({ name: ${JSON.stringify(key)} }); page = editor.getPages().find(p => p.name === ${JSON.stringify(key)}); }
      editor.setCurrentPage(page.id);
      const old = [...editor.getCurrentPageShapeIds()];
      if (old.length) editor.deleteShapes(old);
      ${execCode(scene)}
      const ids = [...editor.getCurrentPageShapeIds()];
      const DARK = ${dark};
      const svg = await editor.getSvgString(ids, { background: false, padding: 24, darkMode: DARK });
      // tldraw's dark hex per role: one probe shape per role, exported alone, deleted again
      const found = {};
      if (DARK) {
        const { createShapeId } = await import('tldraw');
        for (const role of ['blue', 'violet', 'green', 'red', 'grey']) {
          const pid = createShapeId('probe-' + role);
          editor.createShape({ id: pid, type: 'geo', x: -9000, y: -9000, props: { geo: 'rectangle', w: 40, h: 40, color: role, fill: 'semi', size: 's' } });
          const one = (await editor.getSvgString([pid], { background: false, padding: 0, darkMode: true }))?.svg ?? '';
          const solid = (one.match(/stroke="(#[0-9a-fA-F]{6})"/) ?? [])[1];
          const semi = [...one.matchAll(/fill="(#[0-9a-fA-F]{6})"/g)].map((m) => m[1]).find((h) => h.toLowerCase() !== (solid ?? '').toLowerCase());
          editor.updateShapes([{ id: pid, type: 'geo', props: { fill: 'solid' } }]);
          const two = (await editor.getSvgString([pid], { background: false, padding: 0, darkMode: true }))?.svg ?? '';
          const fill = [...two.matchAll(/fill="(#[0-9a-fA-F]{6})"/g)].map((m) => m[1]).find((h) => h.toLowerCase() !== (solid ?? '').toLowerCase());
          found[role] = { solid, semi, fill };
          editor.deleteShapes([pid]);
        }
      }
      await helpers.saveDoc();
      return { shapes: ids.length, growY, lints, svg: svg?.svg, found };
    `;
    return (await call("POST", `/api/doc/${docId}/exec`, { code })).result;
  };
  let out = await run(1);
  if (out.growY.length || out.lints.length) out = await run(1.2);
  if (out.growY.length || out.lints.length) {
    console.error(`${key}: ${out.growY.length} shape(s) with growY and ${out.lints.length} lint(s) after the retry; nothing exported`);
    console.error(JSON.stringify({ growY: out.growY.slice(0, 5), lints: out.lints.slice(0, 5) }));
    return false;
  }
  let svg = out.svg;
  if (dark) {
    if (!Object.values(out.found ?? {}).filter((p) => p.solid).length) console.error(`${key}: could not read tldraw's dark palette; kept its own dark colors`);
    else svg = remapPalette(svg, out.found);
  }
  fs.writeFileSync(path.join(OUT, `${key}.svg`), svg);
  console.log(key, spec.format, "shapes", out.shapes, "lints", JSON.stringify(out.lints), "growY", out.growY.length, "svg bytes", svg.length);
  return true;
}
let failed = 0;
for (const [key, spec] of Object.entries(specs)) {
  if (ONLY && key !== ONLY) continue;
  if (!(await drawSpec(key, spec))) failed++;
}
if (failed) process.exit(1);
