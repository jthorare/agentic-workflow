#!/usr/bin/env bash
# skills/system-design/scripts/draw_diagrams.mjs against a stub tldraw server: the dark export asks tldraw for darkMode and
# swaps the palette it reports for Sindri's by role, light leaves the SVG as tldraw wrote it, a bad theme exits 2; a diagram
# over the 12-node cap exits 3 before tldraw is called (--check needs no app), --max-nodes raises the cap, --only skips the
# others, and labels, edge text, [*] and subgraph names are not nodes.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$DIR/../../skills/system-design/scripts/draw_diagrams.mjs"
TMP="$(mktemp -d)"
SERVER_PID=""
cleanup() { [ -z "$SERVER_PID" ] || kill "$SERVER_PID" 2>/dev/null || true; find "$TMP" -delete 2>/dev/null || true; }
trap cleanup EXIT
fail() { echo "FAIL: $1"; exit 1; }
command -v node >/dev/null || { echo "SUITE SKIPPED: node missing"; exit 0; }

mkdir -p "$TMP/spec"
printf 'flowchart TB\n  A[new] --> B[old]\n' >"$TMP/spec/plan.mmd"
echo '[["new", "blue"]]' | sed 's/^/{"plan": /; s/$/}/' >"$TMP/spec/colors.json"

# The stub app: /api/search finds no doc, /api/docs/create returns an id, /exec records the code it was sent and answers
# with an SVG drawn in "tldraw's dark colors" (#4465e9 stroke and #282e49 fill for blue, #9fa0a8 and #25262b for grey).
cat >"$TMP/stub.mjs" <<'JS'
import http from "node:http";
import fs from "node:fs";
const [dir] = process.argv.slice(2);
const srv = http.createServer((req, res) => {
  let body = "";
  req.on("data", (c) => (body += c));
  req.on("end", () => {
    const send = (o) => { res.setHeader("content-type", "application/json"); res.end(JSON.stringify(o)); };
    if (req.url === "/api/search") return send({ success: true, result: [] });
    if (req.url === "/api/docs/create") return send({ success: true, id: "doc1" });
    if (req.url.endsWith("/exec")) {
      const code = JSON.parse(body).code;
      fs.writeFileSync(`${dir}/exec-code.txt`, code);
      const n = Number(fs.existsSync(`${dir}/exec-count`) ? fs.readFileSync(`${dir}/exec-count`, "utf8") : 0) + 1;
      fs.writeFileSync(`${dir}/exec-count`, String(n));
      fs.appendFileSync(`${dir}/exec-all.txt`, code + "\n=====\n");
      const mode = fs.existsSync(`${dir}/exec-mode`) ? fs.readFileSync(`${dir}/exec-mode`, "utf8").trim() : "clean";
      const bad = mode === "always" || (mode === "once" && n % 2 === 1);
      const growY = bad ? [{ id: "shape:b1", growY: 4 }] : [];
      const lints = bad ? [{ type: "growY-on-shape", shapeIds: ["b1"], message: "overflow" }] : [];
      const svg = '<svg><rect fill="#282e49" stroke="#4465e9"/><text fill="#4465e9">new</text><rect fill="#25262b" stroke="#9fa0a8"/></svg>';
      return send({ success: true, result: { shapes: 2, growY, lints, svg, found: { blue: { solid: "#4465e9", semi: "#282e49" }, grey: { solid: "#9fa0a8", semi: "#25262b" } } } });
    }
    res.statusCode = 404; send({ success: false });
  });
});
srv.listen(0, "127.0.0.1", () => {
  fs.writeFileSync(`${dir}/server.json`, JSON.stringify({ port: srv.address().port, token: "t" }));
});
JS
node "$TMP/stub.mjs" "$TMP" &
SERVER_PID=$!
for _ in $(seq 1 50); do [ -s "$TMP/server.json" ] && break; sleep 0.1; done
[ -s "$TMP/server.json" ] || fail "stub server did not start"
export TLDRAW_SERVER_JSON="$TMP/server.json"
draw() { node "$SCRIPT" --spec "$TMP/spec" --out "$1" "${@:2}"; }

test_dark_is_the_default_and_swaps_the_palette() {
  draw "$TMP/dark" >/dev/null || fail "dark draw failed"
  has -F -e 'const DARK = true;' "$TMP/exec-code.txt" || fail "export should ask tldraw for darkMode"
  has -F -e '#828fff' "$TMP/dark/plan.svg" || fail "blue stroke should be Sindri's primary-hover"
  has -F -e '#1d2036' "$TMP/dark/plan.svg" || fail "blue fill should be Sindri's primary-soft"
  has -F -e '#8a8f98' "$TMP/dark/plan.svg" || fail "grey stroke should be Sindri's ink-subtle"
  ! has -F -e '#4465e9' "$TMP/dark/plan.svg" || fail "tldraw's blue should be gone"
  ! has -F -e '#9fa0a8' "$TMP/dark/plan.svg" || fail "tldraw's grey should be gone"
  echo "PASS: test_dark_is_the_default_and_swaps_the_palette"
}

test_light_leaves_tldraw_colors() {
  draw "$TMP/light" --theme light >/dev/null || fail "light draw failed"
  has -F -e 'const DARK = false;' "$TMP/exec-code.txt" || fail "light export should not ask for darkMode"
  has -F -e '#4465e9' "$TMP/light/plan.svg" || fail "light should keep the colors tldraw wrote"
  echo "PASS: test_light_leaves_tldraw_colors"
}

test_bad_theme_exits_2() {
  local rc=0
  draw "$TMP/x" --theme sepia >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "a bad --theme should exit 2, got $rc"
  echo "PASS: test_bad_theme_exits_2"
}

test_node_cap() {
  local spec="$TMP/cap" rc out
  mkdir -p "$spec"
  # 7 nodes, with every syntax the counter must not take for a node: labels, shapes, edge text, ::: classes, a subgraph.
  printf 'flowchart TB\n  A[new thing] --> B(old)\n  B -- "yes" --> C{choice?}\n  C -->|no| D[(db)]\n  C & D --> E((end))\n  subgraph S [group]\n    F:::hot --> G>flag]\n  end\n  classDef hot fill:#f00\n' >"$spec/small.mmd"
  # 4 states: [*] is not one, a quoted name counts once.
  printf 'stateDiagram-v2\n  [*] --> Draft\n  Draft --> Review : submit\n  Review --> Done\n  state "Long name" as Archived\n  Done --> Archived\n  Archived --> [*]\n' >"$spec/life.mmd"
  node "$SCRIPT" --spec "$spec" --check --max-nodes 7 >/dev/null || fail "7 flowchart nodes and 4 states should pass a cap of 7"
  rc=0; node "$SCRIPT" --spec "$spec" --check --max-nodes 6 >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 3 ] || fail "7 nodes over a cap of 6 should exit 3, got $rc"
  { echo 'flowchart LR'; for i in $(seq 1 12); do echo "  N$i[node $i] --> N$((i + 1))"; done; } >"$spec/big.mmd"
  rc=0; out="$(node "$SCRIPT" --spec "$spec" --check 2>&1)" || rc=$?
  [ "$rc" -eq 3 ] || fail "13 nodes over the default cap of 12 should exit 3, got $rc"
  printf '%s' "$out" | has -F -e 'big: 13 nodes, the cap is 12; split it' || fail "the refusal should name the diagram and its count: $out"
  node "$SCRIPT" --spec "$spec" --check --only small >/dev/null || fail "--only should check only that diagram"
  node "$SCRIPT" --spec "$spec" --check --max-nodes 13 >/dev/null || fail "--max-nodes 13 should let 13 nodes through"
  rc=0; node "$SCRIPT" --spec "$spec" --out "$TMP/capped" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 3 ] && [ ! -e "$TMP/capped/big.svg" ] || fail "a draw over the cap should exit 3 and draw nothing, got $rc"
  rc=0; node "$SCRIPT" --spec "$spec" --check --max-nodes 0 >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "--max-nodes 0 should exit 2, got $rc"
  echo "PASS: test_node_cap"
}

test_er_wires() {
  # the er-schema layout without tldraw: every wire is orthogonal, starts and ends on the middle of its two rows' edges, and
  # crosses no table rectangle, so no wire runs over text
  node --input-type=module - "$DIR/../../tests/fixtures/diagram-specs/valid/er-schema.diagram.json" "$DIR/../../skills/system-design/scripts/renderers" <<'JS' || fail "er-schema wires broke an invariant"
import fs from "node:fs";
const { Scene } = await import(`${process.argv[3]}/layout.mjs`);
const { renderEr } = await import(`${process.argv[3]}/er.mjs`);
const spec = JSON.parse(fs.readFileSync(process.argv[2], "utf8"));
const out = renderEr(spec, new Scene(1));
const bad = [];
const inside = (x, y, r) => x > r.x && x < r.x + r.w && y > r.y && y < r.y + r.h;
if (out.wires.length !== spec.refs.length) bad.push(`${out.wires.length} wires for ${spec.refs.length} refs`);
for (const { ref, pts } of out.wires) {
  const a = out.rows[ref.from], b = out.rows[ref.to], name = `${ref.from}->${ref.to}`;
  for (let i = 0; i < pts.length - 1; i++) {
    const [x0, y0] = pts[i], [x1, y1] = pts[i + 1];
    if (x0 !== x1 && y0 !== y1) bad.push(`${name}: segment ${i} is diagonal`);
    for (let t = 0; t <= 1; t += 0.02) for (const [tn, r] of Object.entries(out.rects))
      if (inside(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, r)) { bad.push(`${name}: crosses table ${tn}`); t = 2; break; }
  }
  const [sx, sy] = pts[0], [ex, ey] = pts[pts.length - 1];
  if (sy !== a.y + a.h / 2 || (sx !== a.x && sx !== a.x + a.w)) bad.push(`${name}: does not start on the middle of ${ref.from}'s row edge`);
  if (ey !== b.y + b.h / 2 || (ex !== b.x && ex !== b.x + b.w)) bad.push(`${name}: does not end on the middle of ${ref.to}'s row edge`);
}
// each connector binds FK row -> PK row with exactly one marker at each end, of the kind its cardinality names
const KINDS = { "1:1": ["one", "one"], "1:N": ["many", "one"], "0..1:N": ["many", "zero-one"], "M:N": ["many", "many"] };
const onRow = (pt, r, side) => pt[1] === r.y + r.h / 2 && pt[0] === (side < 0 ? r.x : r.x + r.w);
const rowsAt = (pt) => Object.entries(out.rows).filter(([, r]) => pt[1] === r.y + r.h / 2 && (pt[0] === r.x || pt[0] === r.x + r.w)).map(([k]) => k);
for (const { ref, pts } of out.wires) {
  const name = `${ref.from}->${ref.to}`, mk = out.markers.filter((m) => m.ref === ref);
  if (mk.length !== 2) { bad.push(`${name}: ${mk.length} markers, want exactly 2`); continue; }
  const [f, t] = [mk.find((m) => m.end === "from"), mk.find((m) => m.end === "to")];
  if (!f || !t) { bad.push(`${name}: needs one marker per end`); continue; }
  if (f.pt !== pts[0] && (f.pt[0] !== pts[0][0] || f.pt[1] !== pts[0][1])) bad.push(`${name}: the FK marker is not at the wire's start`);
  const last = pts[pts.length - 1];
  if (t.pt[0] !== last[0] || t.pt[1] !== last[1]) bad.push(`${name}: the PK marker is not at the wire's end`);
  const want = KINDS[ref.cardinality ?? "1:N"];
  if (f.kind !== want[0] || t.kind !== want[1]) bad.push(`${name}: markers ${f.kind}/${t.kind}, want ${want.join("/")}`);
  if (!rowsAt(pts[0]).includes(ref.from)) bad.push(`${name}: the start is not on ${ref.from}`);
  if (!rowsAt(last).includes(ref.to)) bad.push(`${name}: the end is not on ${ref.to}`);
}
// wires neither share a segment nor cross within 110 px of a card
const segs = out.wires.flatMap(({ ref, pts }, w) => pts.slice(0, -1).map((p, i) => ({ w, name: `${ref.from}->${ref.to}`, a: p, b: pts[i + 1] })));
const near = (x, y) => Object.values(out.rects).some((r) => x > r.x - 70 && x < r.x + r.w + 70 && y > r.y - 70 && y < r.y + r.h + 70);
for (let i = 0; i < segs.length; i++) for (let j = i + 1; j < segs.length; j++) {
  const p = segs[i], q = segs[j]; if (p.w === q.w) continue;
  const ph = p.a[1] === p.b[1], qh = q.a[1] === q.b[1], pair = `${p.name} and ${q.name}`;
  const lo = (a, b) => [Math.min(a, b), Math.max(a, b)];
  if (ph === qh) {
    const k = ph ? 1 : 0, m = ph ? 0 : 1;
    if (p.a[k] === q.a[k]) { const [a0, a1] = lo(p.a[m], p.b[m]), [b0, b1] = lo(q.a[m], q.b[m]); if (Math.min(a1, b1) > Math.max(a0, b0)) bad.push(`${pair}: share a segment`); }
  } else {
    const h = ph ? p : q, v = ph ? q : p, [h0, h1] = lo(h.a[0], h.b[0]), [v0, v1] = lo(v.a[1], v.b[1]), x = v.a[0], y = h.a[1];
    if (x > h0 && x < h1 && y > v0 && y < v1 && near(x, y)) bad.push(`${pair}: cross beside a card at ${x},${y}`);
  }
}
// M:N puts a crow's foot at both ends
{ const sp = structuredClone(spec); sp.refs.push({ from: "payments.invoice_id", to: "invoices.id", cardinality: "M:N" });
  const o2 = renderEr(sp, new Scene(1)); const m = o2.markers.filter((x) => x.ref === sp.refs[sp.refs.length - 1]);
  if (m.length !== 2 || m.some((x) => x.kind !== "many")) bad.push("M:N should put a many marker at both ends"); }
// groups: a table's own `group` works without `groups`, and a table listed in two groups is drawn once
const grouped = (g) => { const sp = structuredClone(spec); if (g) sp.groups = g; else delete sp.groups; const S = new Scene(1); const o = renderEr(sp, S); return { o, frames: S.items.filter((i) => i.k === "box" && i.dash === "dashed").length }; };
if (grouped(null).frames !== 2) bad.push("tables[].group should give one frame per group");
const dup = grouped([{ name: "g", tables: ["customers"] }, { name: "h", tables: ["customers", "orders"] }]);
if (Object.keys(dup.o.rects).length !== spec.tables.length) bad.push("a table in two groups should still be one card");
const dangling = structuredClone(spec); dangling.refs[0].to = "zz.id";
try { renderEr(dangling, new Scene(1)); bad.push("a ref to a missing table should throw"); } catch (e) { if (!/zz\.id/.test(e.message)) bad.push(`the error should name the ref: ${e.message}`); }
if (bad.length) { console.error([...new Set(bad)].join("\n")); process.exit(1); }
JS
  echo "PASS: test_er_wires"
}

test_format_specs() {
  local fx="$DIR/../../tests/fixtures/diagram-specs" spec="$TMP/fmt" rc out
  mkdir -p "$spec"
  node "$SCRIPT" --spec "$fx/valid" --check >"$TMP/check.out" || fail "--check should pass the 15 valid specs"
  has -F -e '15 format spec(s) valid' "$TMP/check.out" || fail "--check should count the specs: $(cat "$TMP/check.out")"
  for f in "$fx"/invalid/*.diagram.json; do
    rm -rf "$spec"; mkdir -p "$spec"; cp "$f" "$spec/"
    rc=0; node "$SCRIPT" --spec "$spec" --check >/dev/null 2>&1 || rc=$?
    [ "$rc" -eq 2 ] || fail "$(basename "$f") should exit 2 under --check, got $rc"
    rc=0; node "$SCRIPT" --spec "$spec" --out "$TMP/bad" >/dev/null 2>&1 || rc=$?
    [ "$rc" -eq 2 ] || fail "$(basename "$f") should exit 2 on a draw, got $rc"
  done
  rm -rf "$spec"; mkdir -p "$spec"; cp "$fx/invalid/dangling-er-ref.diagram.json" "$spec/"
  out="$(node "$SCRIPT" --spec "$spec" --check 2>&1 || true)"
  printf '%s' "$out" | has -F -e 'a.nope' || fail "a dangling ref should be named: $out"
  # one key, two formats
  rm -rf "$spec"; mkdir -p "$spec"; cp "$fx/valid/funnel.diagram.json" "$spec/"; printf 'flowchart TB\n  A --> B\n' >"$spec/funnel.mmd"
  rc=0; out="$(node "$SCRIPT" --spec "$spec" --check 2>&1)" || rc=$?
  [ "$rc" -eq 2 ] && printf '%s' "$out" | has -F -e 'both funnel.mmd and funnel.diagram.json' || fail "a key in both formats should exit 2, got $rc: $out"
  # a spec dir of only .diagram.json files (no .mmd) is a valid spec dir; an empty dir is not
  rm -rf "$spec"; mkdir -p "$spec"
  rc=0; node "$SCRIPT" --spec "$spec" --check >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || fail "a dir with no diagrams should exit 2, got $rc"
  echo "PASS: test_format_specs"
}

test_format_render_dark_retry_and_refusal() {
  local fx="$DIR/../../tests/fixtures/diagram-specs" spec="$TMP/one" rc
  rm -rf "$spec" "$TMP/fr"; mkdir -p "$spec"; cp "$fx/valid/bar-chart.diagram.json" "$spec/"
  rm -f "$TMP/exec-count" "$TMP/exec-all.txt" "$TMP/exec-mode"
  node "$SCRIPT" --spec "$spec" --out "$TMP/fr" >/dev/null || fail "a clean render should exit 0"
  [ -s "$TMP/fr/bar-chart.svg" ] || fail "bar-chart.svg should be written"
  has -F -e 'const DARK = true;' "$TMP/exec-code.txt" || fail "a format spec is exported dark by default"
  has -F -e 'Build time by stage' "$TMP/exec-code.txt" || fail "the title should be drawn"
  has -F -e '#828fff' "$TMP/fr/bar-chart.svg" || fail "the dark remap should apply to format specs too"
  ! has -F -e '#4465e9' "$TMP/fr/bar-chart.svg" || fail "tldraw's blue should be gone"
  [ "$(cat "$TMP/exec-count")" -eq 1 ] || fail "a clean render is one exec call, got $(cat "$TMP/exec-count")"
  # growY on the first pass: one retry with wider text, then it is exported
  rm -rf "$TMP/fr" "$TMP/exec-count" "$TMP/exec-all.txt"; echo once >"$TMP/exec-mode"
  node "$SCRIPT" --spec "$spec" --out "$TMP/fr" >/dev/null || fail "a render clean after one retry should exit 0"
  [ "$(cat "$TMP/exec-count")" -eq 2 ] || fail "growY on the first pass should retry once, got $(cat "$TMP/exec-count") calls"
  [ -s "$TMP/fr/bar-chart.svg" ] || fail "the retried render should be exported"
  # growY every time: exit 1, nothing exported
  rm -rf "$TMP/fr" "$TMP/exec-count"; echo always >"$TMP/exec-mode"
  rc=0; node "$SCRIPT" --spec "$spec" --out "$TMP/fr" >/dev/null 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || fail "a spec that never lints clean should exit 1, got $rc"
  [ ! -e "$TMP/fr/bar-chart.svg" ] || fail "nothing should be exported after a failed retry"
  [ "$(cat "$TMP/exec-count")" -eq 2 ] || fail "it should stop after one retry"
  # light theme leaves tldraw's colors
  rm -rf "$TMP/fr"; echo clean >"$TMP/exec-mode"
  node "$SCRIPT" --spec "$spec" --out "$TMP/fr" --theme light >/dev/null || fail "light render failed"
  has -F -e '#4465e9' "$TMP/fr/bar-chart.svg" || fail "light keeps tldraw's colors"
  # every format builds a scene and draws without lints in the stub
  rm -rf "$TMP/all" "$TMP/exec-mode"; node "$SCRIPT" --spec "$fx/valid" --out "$TMP/all" >/dev/null || fail "all 15 valid specs should render"
  [ "$(find "$TMP/all" -name '*.svg' | wc -l | tr -d ' ')" -eq 15 ] || fail "15 SVGs expected"
  echo "PASS: test_format_render_dark_retry_and_refusal"
}

test_er_wires
test_dark_is_the_default_and_swaps_the_palette
test_format_specs
test_format_render_dark_retry_and_refusal
test_light_leaves_tldraw_colors
test_bad_theme_exits_2
test_node_cap
