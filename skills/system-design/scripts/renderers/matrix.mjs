import { roleOf } from "./layout.mjs";

/** quadrant: a 2x2 field with four labeled corners, axis ends and plotted dots. */
export function renderQuadrant(spec, S) {
  const y0 = S.header(spec), W = 900, H = 520, x0 = 120, top = y0 + 8;
  const qw = W / 2, qh = H / 2;
  spec.quadrants.forEach((q, i) => {
    const qx = x0 + (i % 2) * qw, qy = top + Math.floor(i / 2) * qh;
    S.box({ x: qx, y: qy, w: qw, h: qh, role: i === 1 ? "blue" : "grey", fill: "none", dash: "solid", minW: false });
    S.text({ x: qx + 16, y: qy + 12, text: q, role: i === 1 ? "blue" : "grey", size: "s" });
  });
  S.text({ x: x0, y: top + H + 12, text: spec.xAxis.low, role: "grey" });
  S.text({ x: x0 + W, y: top + H + 12, text: spec.xAxis.high, role: "grey", align: "end" });
  S.text({ x: x0 + W / 2, y: top + H + 12, text: `${spec.xAxis.label} \u2192`, role: "text", align: "middle" });
  S.text({ x: x0 - 16, y: top + H - 30, text: spec.yAxis.low, role: "grey", align: "end" });
  S.text({ x: x0 - 16, y: top + 4, text: spec.yAxis.high, role: "grey", align: "end" });
  S.text({ x: x0 - 16, y: top + H / 2 - 16, text: `${spec.yAxis.label} \u2191`, role: "text", align: "end" });
  const placed = [];
  spec.items.forEach((it) => {
    const px = x0 + 24 + it.x * (W - 48), py = top + 24 + (1 - it.y) * (H - 48), role = roleOf(it.role, "blue");
    const tw = S.tw(it.label), right = px + 12 + tw + 14 < x0 + W - 8;
    const lx = right ? px + 14 : px - 14 - tw - 14;
    let ly = py - 16;
    for (const p of placed) if (Math.abs(p.ly - ly) < 28 && lx < p.rx + 8 && lx + tw + 14 > p.lx - 8) ly = p.ly + 30;
    placed.push({ lx, rx: lx + tw + 14, ly });
    S.box({ x: px - 9, y: py - 9, w: 18, h: 18, role, fill: "solid", geo: "ellipse", minW: false });
    S.text({ x: lx, y: ly, text: it.label, role: "text" });
  });
}

/** heatmap-matrix: row x column cells filled by intensity (the fill style steps with the value), a legend at the bottom. */
export function renderHeatmap(spec, S) {
  const y0 = S.header(spec), rowW = Math.max(...spec.rows.map((r) => S.tw(r))) + 28;
  const cw = Math.max(...spec.columns.map((c) => S.tw(c) + 32), 96), ch = 64;
  spec.columns.forEach((c, j) => S.text({ x: rowW + 12 + j * cw + cw / 2, y: y0, text: c, role: "grey", align: "middle" }));
  const top = y0 + 36;
  const level = (v) => (v >= 0.75 ? ["green", "solid"] : v >= 0.5 ? ["green", "semi"] : v >= 0.25 ? ["violet", "semi"] : ["red", "semi"]);
  spec.rows.forEach((r, i) => {
    S.text({ x: rowW, y: top + i * ch + 18, text: r, role: "text", align: "end" });
    spec.cells[i].forEach((v, j) => {
      const [role, fill] = level(v);
      S.box({ x: rowW + 12 + j * cw + 3, y: top + i * ch + 3, w: cw - 6, h: ch - 6, text: `${Math.round(v * 100)}%`, role, fill, minW: false });
    });
  });
  const ly = top + spec.rows.length * ch + 24;
  if (spec.legend) S.text({ x: rowW + 12, y: ly, text: spec.legend.low, role: "grey" });
  [["red", "semi"], ["violet", "semi"], ["green", "semi"], ["green", "solid"]].forEach(([role, fill], k) => {
    S.box({ x: rowW + 12 + (spec.legend ? S.tw(spec.legend.low) + 28 : 0) + k * 44, y: ly + 2, w: 40, h: 20, role, fill, minW: false });
  });
  if (spec.legend) S.text({ x: rowW + 12 + S.tw(spec.legend.low) + 28 + 4 * 44 + 8, y: ly, text: spec.legend.high, role: "grey" });
}
