import { roleOf, ROLES } from "./layout.mjs";

const niceMax = (v) => { if (!(v > 0)) return 0; const e = 10 ** Math.floor(Math.log10(Math.max(v, 1e-9))); for (const m of [1, 2, 2.5, 5, 10]) if (m * e >= v) return m * e; return 10 * e; };
const fmt = (v) => (Number.isInteger(v) ? String(v) : String(Math.round(v * 100) / 100));
const cycle = (i) => ROLES[i % 4]; // blue, violet, green, red; grey is for context

/** Y axis with gridlines and right-aligned tick labels at the left of x0. */
function yAxis(S, x0, y0, plotW, plotH, max, unit) {
  const ticks = 4;
  for (let i = 0; i <= ticks; i++) {
    const v = (max / ticks) * i, py = y0 + plotH - (plotH * i) / ticks;
    S.line({ pts: [[x0, py], [x0 + plotW, py]], role: "grey", dash: i === 0 ? "solid" : "dotted" });
    S.text({ x: x0 - 12, y: py - 16, text: fmt(v) + (i === ticks && unit ? ` ${unit}` : ""), role: "grey", align: "end" });
  }
}

export function renderBarChart(spec, S) {
  const y = S.header(spec), plotH = 300, n = spec.bars.length;
  const slot = Math.max(...spec.bars.map((b) => Math.max(S.tw(b.label), S.tw(fmt(b.value)))), 60) + 28;
  const x0 = 96, plotW = slot * n, max = niceMax(Math.max(...spec.bars.map((b) => b.value))) || 1;
  yAxis(S, x0, y + 28, plotW, plotH, max, spec.unit);
  const base = y + 28 + plotH;
  spec.bars.forEach((b, i) => {
    const h = Math.max(2, (b.value / max) * plotH), bw = Math.round(slot * 0.55), bx = x0 + i * slot + (slot - bw) / 2;
    S.box({ x: bx, y: base - h, w: bw, h, role: roleOf(b.role, "blue"), fill: "semi", minW: false });
    S.text({ x: bx + bw / 2, y: base - h - 30, text: fmt(b.value), role: "text", align: "middle" });
    S.text({ x: x0 + i * slot + slot / 2, y: base + 10, text: b.label, role: "grey", align: "middle" });
  });
}

export function renderLineChart(spec, S) {
  const y = S.header(spec), plotH = 300, n = spec.x.length;
  const step = Math.max(...spec.x.map((l) => S.tw(l) + 24), 72);
  const x0 = 96, plotW = step * (n - 1), top = y + 40;
  const all = spec.series.flatMap((s) => s.values).concat(spec.threshold ? [spec.threshold.value] : []);
  const max = niceMax(Math.max(...all)) || 1;
  yAxis(S, x0, top, plotW, plotH, max, spec.unit);
  const py = (v) => top + plotH - (v / max) * plotH;
  const px = (i) => x0 + i * step;
  spec.x.forEach((l, i) => S.text({ x: px(i), y: top + plotH + 10, text: l, role: "grey", align: "middle" }));
  // legend row above the plot
  let lx = x0;
  spec.series.forEach((s, si) => {
    const role = roleOf(s.role, cycle(si));
    S.line({ pts: [[lx, top - 22], [lx + 28, top - 22]], role, size: "m" });
    S.text({ x: lx + 36, y: top - 36, text: s.name, role });
    lx += 36 + S.tw(s.name) + 40;
  });
  if (spec.threshold) {
    const ty = py(spec.threshold.value);
    S.line({ pts: [[x0, ty], [x0 + plotW, ty]], role: "red", dash: "dashed" });
    S.text({ x: x0 + plotW + 16, y: ty - 16, text: spec.threshold.label, role: "red" });
  }
  const ends = [];
  spec.series.forEach((s, si) => {
    const role = roleOf(s.role, cycle(si));
    S.line({ pts: s.values.map((v, i) => [px(i), py(v)]), role, size: "m" });
    s.values.forEach((v, i) => S.box({ x: px(i) - 6, y: py(v) - 6, w: 12, h: 12, role, fill: "solid", geo: "ellipse", minW: false }));
    ends.push({ y: py(s.values[n - 1]), text: `${fmt(s.values[n - 1])}${spec.unit ? " " + spec.unit : ""}`, role });
  });
  // end-of-line value labels, pushed apart when their lines end close together; kept clear of the threshold label
  ends.sort((a, b) => a.y - b.y);
  const tY = spec.threshold ? py(spec.threshold.value) : null;
  let last = -Infinity;
  for (const e of ends) {
    let ly = Math.max(e.y - 16, last + 28);
    if (tY !== null && Math.abs(ly - (tY - 16)) < 28) ly = tY - 16 + 28;
    last = ly;
    S.text({ x: x0 + plotW + 16, y: ly, text: e.text, role: e.role });
  }
}

export function renderPieChart(spec, S) {
  const y = S.header(spec), R = 150, cx = R + 10, cy = y + R + 10, total = spec.slices.reduce((a, s) => a + s.value, 0);
  let a0 = -Math.PI / 2;
  spec.slices.forEach((s, i) => {
    const a1 = a0 + (s.value / total) * Math.PI * 2, steps = Math.max(6, Math.ceil(((a1 - a0) / (Math.PI * 2)) * 72));
    const pts = [[cx, cy]];
    for (let k = 0; k <= steps; k++) { const a = a0 + ((a1 - a0) * k) / steps; pts.push([cx + R * Math.cos(a), cy + R * Math.sin(a)]); }
    S.poly({ pts, role: roleOf(s.role, cycle(i)), fill: "semi", closed: true });
    a0 = a1;
  });
  const lx = cx + R + 70;
  spec.slices.forEach((s, i) => {
    const role = roleOf(s.role, cycle(i)), ly = cy - R + 20 + i * 44, pct = Math.round((s.value / total) * 1000) / 10;
    S.box({ x: lx, y: ly + 2, w: 24, h: 24, role, fill: "semi", minW: false });
    S.text({ x: lx + 36, y: ly, text: `${s.label}   ${pct}%`, role: "text" });
  });
}
