// Shared scene builder for the .diagram.json renderers. A renderer lays a spec out in plain numbers (a Scene of boxes, texts,
// lines, polygons and bound arrows); `execCode` turns the Scene into the code draw_diagrams.mjs sends to the tldraw app, which
// draws it, reads back growY and helpers.getLints(), and exports the SVG. No renderer touches tldraw itself.
//
// Text is sized by `measure`, a conservative width estimate of tldraw's sans font (size s: 24 px lines, size m: 32 px).
// `Scene.k` widens every estimate: draw_diagrams.mjs retries once with k = 1.2 when tldraw reports growY or a lint.

export const FONT = { s: { line: 24, ch: 9.9 }, m: { line: 32, ch: 13.2 }, l: { line: 44, ch: 17 } };
const NARROW = new Set("il.,;:'|!jtfI()[]/ ".split(""));
const WIDE = new Set("MWmw@%".split(""));

/** Estimated text width in px of the longest line, at tldraw size `size`. */
export function textWidth(text, size = "s", k = 1) {
  const f = FONT[size];
  let best = 0;
  for (const line of String(text).split("\n")) {
    let w = 0;
    for (const c of line) w += NARROW.has(c) ? f.ch * 0.62 : WIDE.has(c) ? f.ch * 1.6 : /[A-Z0-9]/.test(c) ? f.ch * 1.25 : f.ch;
    best = Math.max(best, w);
  }
  return Math.ceil(best * k);
}
export const lineCount = (text) => String(text).split("\n").length;

export const ROLES = ["blue", "violet", "green", "red", "grey"];
export const roleOf = (r, d = "grey") => (ROLES.includes(r) ? r : d);

export class Scene {
  constructor(k = 1) { this.k = k; this.items = []; this.n = 0; this.minX = Infinity; this.minY = Infinity; this.maxX = -Infinity; this.maxY = -Infinity; }
  tw(text, size = "s") { return textWidth(text, size, this.k); }
  th(text, size = "s") { return lineCount(text) * FONT[size].line; }
  _bound(x, y, w, h) { this.minX = Math.min(this.minX, x); this.minY = Math.min(this.minY, y); this.maxX = Math.max(this.maxX, x + w); this.maxY = Math.max(this.maxY, y + h); }
  _id(p) { return `${p}${++this.n}`; }
  /** A labeled box. With a label inside, tldraw pads the text by 16 px on every side, so the box is at least text + 32 high and
   *  text + 36 wide. `label: "text"` draws the words as a separate text shape (no padding) for compact rows and small pins. */
  box({ x, y, w, h, text = "", role = "grey", fill = "semi", align = "middle", vAlign = "middle", size = "s", geo = "rectangle", dash = "solid", id, minW = true, label = "inside" }) {
    const textMode = label === "text" && text;
    if (text && !textMode) {
      if (minW) w = Math.max(w, this.tw(text, size) + 36);
      h = Math.max(h, this.th(text, size) + 32);
    }
    const it = { k: "box", id: id ?? this._id("b"), x, y, w, h, text: textMode ? "" : text, role, fill, align, vAlign, size, geo, dash };
    this.items.push(it); this._bound(x, y, w, h);
    if (textMode) {
      const ty = y + (h - (this.th(text, size) + 8)) / 2 + 3;
      if (align === "start") this.text({ x: x + 12, y: ty, text, size, role: role === "grey" ? "text" : role });
      else this.text({ x: x + w / 2, y: ty, text, size, role: role === "grey" ? "text" : role, align: "middle" });
    }
    return it;
  }
  /** Free text. `x` is the left edge, the center or the right edge by `align`. */
  text({ x, y, text, role = "text", size = "s", align = "start", w, id }) {
    const tw = this.tw(text, size) + 14;
    const width = Math.max(w ?? 0, tw);
    const left = align === "middle" ? x - width / 2 : align === "end" ? x - width : x;
    const h = this.th(text, size) + 8;
    const it = { k: "text", id: id ?? this._id("t"), x: left, y, w: width, h, text, role, size, align };
    this.items.push(it); this._bound(left, y, width, h); return it;
  }
  /** An open polyline (a `line` shape), points in page px. */
  line({ pts, role = "grey", dash = "solid", size = "s", id }) {
    const it = { k: "line", id: id ?? this._id("l"), pts, role, dash, size };
    this.items.push(it);
    const xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]);
    this._bound(Math.min(...xs), Math.min(...ys), Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)); return it;
  }
  /** A closed filled polygon or an open stroke (a `draw` shape). tldraw smooths a draw path, so straight edges get a point every
   *  8 px, which keeps them straight and the corners sharp. */
  poly({ pts, role = "grey", fill = "semi", closed = true, size = "s", id }) {
    const dense = [];
    const ring = closed ? [...pts, pts[0]] : pts;
    for (let i = 0; i < ring.length - 1; i++) {
      const [x0, y0] = ring[i], [x1, y1] = ring[i + 1], n = Math.max(1, Math.ceil(Math.hypot(x1 - x0, y1 - y0) / 8));
      for (let k = 0; k < n; k++) dense.push([x0 + ((x1 - x0) * k) / n, y0 + ((y1 - y0) * k) / n]);
    }
    dense.push(ring[ring.length - 1]);
    pts = dense;
    const it = { k: "poly", id: id ?? this._id("p"), pts, role, fill, closed, size };
    this.items.push(it);
    const xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]);
    this._bound(Math.min(...xs), Math.min(...ys), Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)); return it;
  }
  /** A bound arrow between two boxes by id. */
  arrow({ from, to, text = "", role = "grey", dash = "solid", bend = 0 }) {
    this.items.push({ k: "arrow", id: this._id("a"), from, to, text, role, dash, bend });
  }
  /** Title and subtitle at the top left; returns the y where content starts. */
  header(spec) {
    this.text({ x: 0, y: 0, text: spec.title, size: "m", role: "text" });
    let y = 44;
    if (spec.subtitle) { this.text({ x: 0, y, text: spec.subtitle, role: "grey" }); y += 32; }
    return y + 28;
  }
  /** Center a box row: positions for n items of widths ws with gap g starting so the row is centered on cx. */
  static rowX(ws, g, cx) { const total = ws.reduce((a, b) => a + b, 0) + g * (ws.length - 1); let x = cx - total / 2; return ws.map((w) => { const r = x; x += w + g; return r; }); }
}

/** The code draw_diagrams.mjs runs inside the tldraw doc on a cleared page: draws the scene and leaves `growY` and `lints` defined. */
export function execCode(scene) {
  const data = JSON.stringify(scene.items);
  return `
    const { createShapeId, toRichText, compressLegacySegments } = await import('tldraw');
    const ITEMS = ${data};
    const col = (r) => ({ blue: 'blue', violet: 'violet', green: 'green', red: 'red', grey: 'grey', text: 'black' })[r] ?? 'grey';
    const sid = {};
    const idx = (n) => 'a' + String.fromCharCode(97 + Math.floor(n / 26)) + String.fromCharCode(97 + (n % 26));
    for (const it of ITEMS) {
      if (it.k === 'arrow') continue;
      const id = createShapeId(it.id); sid[it.id] = id;
      if (it.k === 'box') {
        editor.createShape({ id, type: 'geo', x: it.x, y: it.y, props: { geo: it.geo, w: it.w, h: it.h, size: it.size, font: 'sans', color: col(it.role), fill: it.fill, dash: it.dash, align: it.align, verticalAlign: it.vAlign === 'middle' ? 'middle' : it.vAlign, richText: toRichText(it.text) } });
      } else if (it.k === 'text') {
        editor.createShape({ id, type: 'text', x: it.x, y: it.y, props: { size: it.size, font: 'sans', color: col(it.role), textAlign: it.align, w: it.w, autoSize: false, richText: toRichText(it.text) } });
      } else if (it.k === 'line') {
        const [x0, y0] = it.pts[0]; const points = {};
        it.pts.forEach((p, i) => { points[idx(i)] = { id: idx(i), index: idx(i), x: p[0] - x0, y: p[1] - y0 }; });
        editor.createShape({ id, type: 'line', x: x0, y: y0, props: { points, color: col(it.role), dash: it.dash, size: it.size, spline: 'line' } });
      } else if (it.k === 'poly') {
        const mx = Math.min(...it.pts.map((p) => p[0])), my = Math.min(...it.pts.map((p) => p[1]));
        const pts = it.pts.map((p) => ({ x: p[0] - mx, y: p[1] - my, z: 0.5 }));
        editor.createShape({ id, type: 'draw', x: mx, y: my, props: { segments: compressLegacySegments([{ type: 'free', points: pts }]), isComplete: true, isClosed: it.closed, color: col(it.role), fill: it.closed ? it.fill : 'none', size: it.size, dash: 'solid' } });
      }
    }
    for (const it of ITEMS) {
      if (it.k !== 'arrow') continue;
      const aid = helpers.createArrowBetweenShapes(sid[it.from], sid[it.to], { bend: it.bend, richText: it.text ? toRichText(it.text) : undefined });
      editor.updateShapes([{ id: aid, type: 'arrow', props: { color: col(it.role), dash: it.dash, font: 'sans', size: 's' } }]);
    }
    const growY = [];
    for (const id of editor.getCurrentPageShapeIds()) { const sh = editor.getShape(id); if (sh.type === 'geo' && sh.props.growY > 0) growY.push({ id: sh.id, growY: sh.props.growY }); }
    const { lints } = helpers.getLints();
  `;
}
