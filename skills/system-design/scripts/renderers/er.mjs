// er-schema, DBChart grade: table cards (status-colored header, zebra rows, name and type columns, constraint pills in fixed
// columns, a diff bar on added, changed and removed rows), dashed domain frames, and foreign-key wires that leave the row they
// belong to and enter the row they point at. Wires are orthogonal, routed around every table by a grid search, and end in
// crow's-foot, bar and circle markers. Wires are `line` shapes, so tldraw lints nothing about them; the router keeps them out of
// table rectangles (a plain elbow is the last resort when no grid route exists), so a wire does not run over table text.
import { roleOf } from "./layout.mjs";

const ROW = 48, HDR = 56, PILL_W = 68, PILL_H = 38, PAD = 16, G = 10, CLEAR = 40;
const PILLS = ["PK", "FK", "UK", "NN", "IDX"];
const STATUS_ROLE = { new: "green", changed: "violet", existing: "blue" };
const CHANGE_ROLE = { added: "green", changed: "violet", removed: "red" };

function layerOf(tables, refs) {
  const depth = new Map(tables.map((t) => [t.name, 0]));
  const parents = new Map(tables.map((t) => [t.name, []]));
  for (const r of refs) { const c = r.from.split(".")[0], p = r.to.split(".")[0]; if (c !== p) parents.get(c)?.push(p); }
  for (let pass = 0; pass < tables.length; pass++) {
    let moved = false;
    for (const t of tables) for (const p of parents.get(t.name)) if (depth.get(t.name) < depth.get(p) + 1 && depth.get(p) < tables.length) { depth.set(t.name, depth.get(p) + 1); moved = true; }
    if (!moved) break;
  }
  return depth;
}

export function renderEr(spec, S) {
  const y0 = S.header(spec), refs = spec.refs ?? [];
  const info = new Map();
  for (const t of spec.tables) {
    const used = PILLS.filter((p) => t.columns.some((c) => (c.constraints ?? []).includes(p)));
    const nameW = Math.max(...t.columns.map((c) => S.tw(c.name))) + 28, typeW = Math.max(...t.columns.map((c) => S.tw(c.type))) + 28;
    const status = t.status ?? "existing", tag = status === "existing" ? "" : status.toUpperCase();
    const w = Math.max(PAD + 8 + nameW + typeW + used.length * PILL_W + PAD, S.tw(t.name, "s") + (tag ? S.tw(tag) + 28 : 0) + 56, 260);
    info.set(t.name, { t, used, nameW, typeW, w, h: HDR + t.columns.length * ROW, status, tag });
  }
  // clusters: one per named group, the rest together without a frame
  // a group lists its tables in `groups`, or a table names its group in `group`; a table belongs to the first group that names it
  const byName = new Map((spec.groups ?? []).map((g) => [g.name, { name: g.name, tables: [...g.tables] }]));
  for (const t of spec.tables) if (t.group) (byName.get(t.group) ?? byName.set(t.group, { name: t.group, tables: [] }).get(t.group)).tables.push(t.name);
  const seen = new Set();
  const named = [...byName.values()].map((g) => ({ name: g.name, tables: g.tables.filter((n) => info.has(n) && !seen.has(n) && seen.add(n)) }));
  const rest = spec.tables.map((t) => t.name).filter((n) => !seen.has(n));
  const clusters = [...named, ...(rest.length ? [{ name: null, tables: rest }] : [])].filter((c) => c.tables.length);
  const depth = layerOf(spec.tables, refs);
  const FRAME_PAD = 28, FRAME_HEAD = 48, COL_GAP = 200, ROW_GAP = 64, CLUSTER_GAP = 150, MAX_W = 2400;
  // place each cluster's tables: a column per layer, tables stacked in it
  const rects = new Map(), frames = [];
  let cx = 0, cy = y0, rowTall = 0;
  for (const cl of clusters) {
    const layers = new Map();
    for (const n of cl.tables) { const d = depth.get(n); (layers.get(d) ?? layers.set(d, []).get(d)).push(n); }
    const keys = [...layers.keys()].sort((a, b) => a - b);
    const top = cl.name ? FRAME_HEAD : 0, padX = cl.name ? FRAME_PAD : 0;
    let x = padX, clusterH = 0;
    const local = [];
    for (const k of keys) {
      const colTables = layers.get(k), colW = Math.max(...colTables.map((n) => info.get(n).w));
      let y = top;
      for (const n of colTables) { local.push([n, x, y]); y += info.get(n).h + ROW_GAP; }
      clusterH = Math.max(clusterH, y - ROW_GAP);
      x += colW + COL_GAP;
    }
    const clusterW = x - COL_GAP + padX, fullH = clusterH + (cl.name ? FRAME_PAD : 0);
    if (cx > 0 && cx + clusterW > MAX_W) { cx = 0; cy += rowTall + CLUSTER_GAP; rowTall = 0; }
    for (const [n, lx, ly] of local) rects.set(n, { x: cx + lx, y: cy + ly, w: info.get(n).w, h: info.get(n).h });
    if (cl.name) frames.push({ name: cl.name, x: cx, y: cy, w: clusterW, h: fullH });
    cx += clusterW + CLUSTER_GAP; rowTall = Math.max(rowTall, fullH);
  }
  for (const f of frames) {
    S.box({ x: f.x, y: f.y, w: f.w, h: f.h, role: "grey", fill: "none", dash: "dashed", minW: false });
    S.text({ x: f.x + 20, y: f.y + 8, text: f.name, role: "grey" });
  }
  // table cards
  const rows = {};
  for (const t of spec.tables) {
    const r = rects.get(t.name), i = info.get(t.name), role = STATUS_ROLE[i.status] ?? "blue";
    S.box({ x: r.x, y: r.y, w: r.w, h: HDR, role, fill: "solid", minW: false });
    S.text({ x: r.x + PAD + 8, y: r.y + (HDR - 32) / 2 + 3, text: t.name, role: "text" });
    if (i.tag) S.text({ x: r.x + r.w - 16, y: r.y + (HDR - 32) / 2 + 3, text: i.tag, role: "text", align: "end" });
    t.columns.forEach((c, ci) => {
      const ry = r.y + HDR + ci * ROW, change = c.change ? CHANGE_ROLE[c.change] : null;
      S.box({ x: r.x, y: ry, w: r.w, h: ROW, role: change ?? "grey", fill: change ? "semi" : ci % 2 ? "semi" : "none", minW: false });
      if (change) S.box({ x: r.x, y: ry, w: 6, h: ROW, role: change, fill: "solid", minW: false });
      const tx = r.x + PAD + 8;
      S.text({ x: tx, y: ry + (ROW - 32) / 2 + 3, text: c.name, role: c.change === "removed" ? "red" : "text" });
      S.text({ x: tx + i.nameW, y: ry + (ROW - 32) / 2 + 3, text: c.type, role: "grey" });
      const px = r.x + r.w - PAD - i.used.length * PILL_W;
      i.used.forEach((p, k) => {
        if (!(c.constraints ?? []).includes(p)) return;
        const role = p === "PK" ? "violet" : p === "FK" ? "blue" : p === "UK" ? "green" : p === "NN" ? "grey" : "grey";
        S.box({ x: px + k * PILL_W + 2, y: ry + (ROW - PILL_H) / 2, w: PILL_W - 8, h: PILL_H, role, fill: "semi", minW: false });
        S.text({ x: px + k * PILL_W + 2 + (PILL_W - 8) / 2, y: ry + (ROW - PILL_H) / 2 + 3, text: p, role: role === "grey" ? "grey" : role, align: "middle" });
      });
      rows[`${t.name}.${c.name}`] = { x: r.x, y: ry, w: r.w, h: ROW };
    });
  }
  // wires
  // a frame's title is an obstacle too: no wire runs through its text
  const titles = frames.map((f) => ({ x: f.x + 8, y: f.y, w: S.tw(f.name) + 24, h: 44 }));
  const router = makeRouter([...rects.values(), ...titles], Object.values(rows));
  const markers = [], wires = [];
  for (const r of refs) {
    const a = rows[r.from], b = rows[r.to];
    if (!a || !b) throw new Error(`ref ${r.from} -> ${r.to} names a table or column that is not in tables`);
    const wire = router.route(a, b);
    wires.push({ ref: r, pts: wire.pts });
    S.line({ pts: wire.pts, role: "blue", size: "s" });
    const [fromEnd, toEnd] = ends(r.cardinality);
    markers.push([wire.pts[0], wire.dirA, fromEnd], [wire.pts[wire.pts.length - 1], wire.dirB, toEnd]);
  }
  for (const [pt, dir, kind] of markers) marker(S, pt, dir, kind);
  const drawn = markers.map(([pt, , kind], k) => ({ ref: refs[k >> 1], end: k % 2 ? "to" : "from", kind, pt }));
  // legend
  const bottom = Math.max(...[...rects.values()].map((r) => r.y + r.h), ...frames.map((f) => f.y + f.h)) + 70;
  let lx = 0;
  [["one", "exactly one"], ["zero-one", "zero or one"], ["many", "many"]].forEach(([kind, label]) => {
    S.line({ pts: [[lx, bottom], [lx + 70, bottom]], role: "blue" });
    marker(S, [lx, bottom], 1, kind);
    S.text({ x: lx + 86, y: bottom - 16, text: label, role: "grey" });
    lx += 86 + S.tw(label) + 56;
  });
  return { rects: Object.fromEntries(rects), rows, wires, markers: drawn }; // for the layout test
}

/** [marker at the FK (child) end, marker at the referenced (parent) end] */
function ends(card) {
  switch (card) {
    case "1:1": return ["one", "one"];
    case "0..1:N": return ["many", "zero-one"];
    case "M:N": return ["many", "many"];
    default: return ["many", "one"];
  }
}

/** A marker at the table edge point `e`; `dir` is -1 when the wire leaves to the left, 1 to the right. Drawn with `line` shapes. */
function marker(S, e, dir, kind) {
  const [x, y] = e, n = dir, role = "blue";
  const bar = (d) => S.line({ pts: [[x + n * d, y - 11], [x + n * d, y + 11]], role });
  if (kind === "one") { bar(10); bar(18); }
  else if (kind === "zero-one") { bar(10); S.box({ x: x + n * 26 - 6, y: y - 6, w: 12, h: 12, role, fill: "none", geo: "ellipse", minW: false }); }
  else { const ax = x + n * 20; S.line({ pts: [[ax, y], [x, y - 11]], role }); S.line({ pts: [[ax, y], [x, y]], role }); S.line({ pts: [[ax, y], [x, y + 11]], role }); }
}

/** Orthogonal wire router: A* on a G px grid around the table rectangles, bends and reused cells cost extra. */
function makeRouter(tables, rowList) {
  const pad = 140;
  const minX = Math.min(...tables.map((t) => t.x)) - pad, minY = Math.min(...tables.map((t) => t.y)) - pad;
  const maxX = Math.max(...tables.map((t) => t.x + t.w)) + pad, maxY = Math.max(...tables.map((t) => t.y + t.h)) + pad;
  const W = Math.ceil((maxX - minX) / G), H = Math.ceil((maxY - minY) / G);
  const blocked = new Uint8Array(W * H), used = new Uint8Array(W * H); // used: bit 1 = horizontal wire, bit 2 = vertical wire
  const cx = (i) => minX + i * G + G / 2, cy = (j) => minY + j * G + G / 2;
  const ix = (x) => Math.round((x - minX - G / 2) / G), iy = (y) => Math.round((y - minY - G / 2) / G);
  for (const t of tables) {
    const x0 = Math.floor((t.x - 20 - minX) / G), x1 = Math.ceil((t.x + t.w + 20 - minX) / G), y0 = Math.floor((t.y - 20 - minY) / G), y1 = Math.ceil((t.y + t.h + 20 - minY) / G);
    for (let j = Math.max(0, y0); j < Math.min(H, y1); j++) for (let i = Math.max(0, x0); i < Math.min(W, x1); i++) blocked[j * W + i] = 1;
  }
  // every row's stub corridors (edge to CLEAR out, both sides) are reserved: another wire pays to run through one
  const stub = new Uint8Array(W * H);
  const mark = (x0, x1, y) => { const j = Math.round((y - minY - G / 2) / G); for (let i = Math.round((Math.min(x0, x1) - minX - G / 2) / G); i <= Math.round((Math.max(x0, x1) - minX - G / 2) / G); i++) if (i >= 0 && i < W && j >= 0 && j < H) stub[j * W + i] = 1; };
  for (const r of rowList) { mark(r.x - CLEAR, r.x, r.y + r.h / 2); mark(r.x + r.w, r.x + r.w + CLEAR, r.y + r.h / 2); }
  // cells within 110 px of a card: a crossing there hides which marker belongs to which wire
  const nearCard = new Uint8Array(W * H);
  for (const t of tables) {
    const x0 = Math.floor((t.x - 110 - minX) / G), x1 = Math.ceil((t.x + t.w + 110 - minX) / G), y0 = Math.floor((t.y - 110 - minY) / G), y1 = Math.ceil((t.y + t.h + 110 - minY) / G);
    for (let j = Math.max(0, y0); j < Math.min(H, y1); j++) for (let i = Math.max(0, x0); i < Math.min(W, x1); i++) nearCard[j * W + i] = 1;
  }
  const DIRS = [[1, 0], [-1, 0], [0, 1], [0, -1]];
  function route(a, b) {
    // try the four side pairs, nearest edges first
    const aMid = a.y + a.h / 2, bMid = b.y + b.h / 2, options = [];
    for (const sa of [-1, 1]) for (const sb of [-1, 1]) options.push({ sa, sb, d: Math.abs((sa < 0 ? a.x : a.x + a.w) - (sb < 0 ? b.x : b.x + b.w)) + (sa === sb ? 160 : 0) });
    options.sort((p, q) => p.d - q.d);
    let best = null;
    for (const o of options) {
      const ea = [o.sa < 0 ? a.x : a.x + a.w, aMid], eb = [o.sb < 0 ? b.x : b.x + b.w, bMid];
      const sx = ix(ea[0] + o.sa * CLEAR), sy = iy(ea[1]), tx = ix(eb[0] + o.sb * CLEAR), ty = iy(eb[1]);
      const own = new Set(); for (let q = Math.min(ix(ea[0]), sx); q <= Math.max(ix(ea[0]), sx); q++) own.add(sy * W + q); for (let q = Math.min(ix(eb[0]), tx); q <= Math.max(ix(eb[0]), tx); q++) own.add(ty * W + q);
      const found = astar(sx, sy, o.sa > 0 ? 0 : 1, tx, ty, o.sb > 0 ? 1 : 0, own);
      // the side pair with the cheapest wire wins: a short pair that has to cross another wire loses to a longer clean one
      if (found && (!best || found.cost < best.cost)) best = { ...found, ea, eb, o };
    }
    if (best) return finish(compress(best.cells.map(([i, j]) => [cx(i), cy(j)])), best.ea, best.eb, best.o);
    const ea = [a.x + a.w, aMid], eb = [b.x, bMid]; // no grid route: a plain elbow through the gutter
    return { pts: [ea, [ea[0] + CLEAR, ea[1]], [ea[0] + CLEAR, eb[1]], eb], dirA: 1, dirB: -1 };
  }
  /** Corner points of the grid path -> the wire: its first run sits at the FK row's middle, its last run at the PK row's middle. */
  function finish(cells, ea, eb, o) {
    const p = cells.map((c) => [...c]), n = p.length - 1, y0 = cells[0][1], yN = cells[n][1];
    if (n >= 1 && cells[1][1] === y0) p[1][1] = ea[1];
    p[0][1] = ea[1];
    if (n >= 1 && cells[n - 1][1] === yN) p[n - 1][1] = eb[1];
    p[n][1] = eb[1];
    let pts = [ea, ...p, eb];
    const fixed = [pts[0]];
    for (let k = 1; k < pts.length; k++) { // a segment still diagonal gets an elbow
      const [px, py] = fixed[fixed.length - 1], [qx, qy] = pts[k];
      if (px !== qx && py !== qy) { const mx = Math.round((px + qx) / 2); fixed.push([mx, py], [mx, qy]); }
      fixed.push(pts[k]);
    }
    pts = compress(fixed.filter((q, k) => k === 0 || q[0] !== fixed[k - 1][0] || q[1] !== fixed[k - 1][1]));
    for (let k = 0; k < pts.length - 1; k++) {
      const [x0, y1] = pts[k], [x1, y2] = pts[k + 1];
      if (y1 === y2) { const j = iy(y1); for (let i = ix(Math.min(x0, x1)); i <= ix(Math.max(x0, x1)); i++) if (i >= 0 && i < W && j >= 0 && j < H) used[j * W + i] |= 1; }
      else { const i = ix(x0); for (let j = iy(Math.min(y1, y2)); j <= iy(Math.max(y1, y2)); j++) if (i >= 0 && i < W && j >= 0 && j < H) used[j * W + i] |= 2; }
    }
    return { pts, dirA: o.sa, dirB: o.sb };
  }
  function astar(sx, sy, sdir, tx, ty, tdir, own) {
    if (sx < 0 || sy < 0 || tx < 0 || ty < 0 || sx >= W || tx >= W || sy >= H || ty >= H) return null;
    const key = (i, j, d) => (j * W + i) * 4 + d, N = W * H * 4;
    const g = new Float64Array(N).fill(Infinity), from = new Int32Array(N).fill(-1), closed = new Uint8Array(N);
    const heap = [];
    const push = (f, k) => { heap.push([f, k]); let c = heap.length - 1; while (c > 0) { const p = (c - 1) >> 1; if (heap[p][0] <= heap[c][0]) break; [heap[p], heap[c]] = [heap[c], heap[p]]; c = p; } };
    const pop = () => { const top = heap[0], last = heap.pop(); if (heap.length) { heap[0] = last; let c = 0; for (;;) { const l = 2 * c + 1, r = l + 1; let m = c; if (l < heap.length && heap[l][0] < heap[m][0]) m = l; if (r < heap.length && heap[r][0] < heap[m][0]) m = r; if (m === c) break; [heap[m], heap[c]] = [heap[c], heap[m]]; c = m; } } return top; };
    const h = (i, j) => (Math.abs(i - tx) + Math.abs(j - ty)) * 10;
    const s0 = key(sx, sy, sdir); g[s0] = 0; push(h(sx, sy), s0);
    while (heap.length) {
      const [, k] = pop();
      if (closed[k]) continue; closed[k] = 1;
      const d = k % 4, cell = (k - d) / 4, i = cell % W, j = (cell - i) / W;
      if (i === tx && j === ty && d === tdir) { const out = []; for (let q = k; q !== -1; q = from[q]) { const dd = q % 4, c = (q - dd) / 4; out.push([c % W, Math.floor(c / W)]); } return { cells: out.reverse(), cost: g[k] }; }
      for (let nd = 0; nd < 4; nd++) {
        if (nd === (d ^ 1)) continue; // no U-turn (dirs 0/1 and 2/3 are opposite pairs)
        const ni = i + DIRS[nd][0], nj = j + DIRS[nd][1];
        if (ni < 0 || nj < 0 || ni >= W || nj >= H) continue;
        const c = nj * W + ni;
        if (blocked[c] && !(ni === tx && nj === ty) && !(ni === sx && nj === sy)) continue;
        let cost = 10 + (nd !== d ? 40 : 0) + (stub[c] && !own.has(c) ? 500 : 0);
        const u = used[c];
        if (u) cost += (nd < 2 ? (u & 1 ? 500 : (u & 2 ? 260 + (nearCard[c] ? 1500 : 0) : 0)) : (u & 2 ? 500 : (u & 1 ? 260 + (nearCard[c] ? 1500 : 0) : 0)));
        const at = (cell) => (cell >= 0 && cell < W * H ? used[cell] : 0);
        const side = nd < 2 ? ((at(c - W) & 1 ? 90 : 0) + (at(c + W) & 1 ? 90 : 0)) : ((at(c - 1) & 2 ? 90 : 0) + (at(c + 1) & 2 ? 90 : 0));
        const look = (m, n) => { for (let q = 1; q <= 5; q++) if (at(c + n * q) & m) return 250; return 0; };
        const ahead = nd < 2 ? look(1, DIRS[nd][0]) : look(2, DIRS[nd][1] * W); // end to end with another wire reads as one wire
        cost += side + ahead; // a wire right beside another reads as one wire
        const nk = key(ni, nj, nd), ng = g[k] + cost;
        if (ng < g[nk]) { g[nk] = ng; from[nk] = k; push(ng + h(ni, nj), nk); }
      }
    }
    return null;
  }
  const compress = (pts) => pts.filter((p, k) => k === 0 || k === pts.length - 1 || !((pts[k - 1][0] === p[0] && p[0] === pts[k + 1][0]) || (pts[k - 1][1] === p[1] && p[1] === pts[k + 1][1])));
  return { route };
}
