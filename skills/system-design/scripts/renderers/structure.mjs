import { roleOf } from "./layout.mjs";

/** before-after-split: two panels with a bound arrow between their titles. */
export function renderBeforeAfter(spec, S) {
  const y0 = S.header(spec), sides = [spec.before, spec.after];
  const pw = Math.ceil(Math.max(...sides.flatMap((s) => s.items.flatMap((i) => [S.tw(i.label), S.tw(i.detail ?? "")])), ...sides.map((s) => S.tw(s.title)), 220)) + 56;
  const rowH = 100, n = Math.max(...sides.map((s) => s.items.length)), ph = 82 + n * rowH + 12, gap = 96;
  const heads = [];
  sides.forEach((s, si) => {
    const x = si * (pw + gap), role = si === 0 ? "grey" : "blue";
    S.box({ x, y: y0, w: pw, h: ph, role, fill: "none", minW: false });
    heads.push(S.box({ x: x + 16, y: y0 + 14, w: pw - 32, h: 56, text: s.title, role, fill: "semi", minW: false }));
    s.items.forEach((it, i) => S.box({ x: x + 24, y: y0 + 82 + i * rowH, w: pw - 48, h: 84, text: it.detail ? `${it.label}\n${it.detail}` : it.label, role: roleOf(it.role, role), fill: "semi", minW: false }));
  });
  S.arrow({ from: heads[0].id, to: heads[1].id, role: "blue" });
}

/** layered-stack: full-width bands, top layer first, each with its name and part chips. */
export function renderLayeredStack(spec, S) {
  const y0 = S.header(spec), nameW = Math.max(...spec.layers.map((l) => S.tw(l.name))) + 40;
  const chipW = Math.max(...spec.layers.flatMap((l) => l.items.map((i) => S.tw(i) + 36)), 120), maxN = Math.max(...spec.layers.map((l) => l.items.length));
  const W = nameW + 32 + maxN * (chipW + 14) + 14, bandH = 84;
  const prev = [];
  spec.layers.forEach((l, i) => {
    const y = y0 + i * (bandH + 16), role = roleOf(l.role, "blue");
    S.box({ x: 0, y, w: W, h: bandH, role, fill: "none", minW: false });
    const name = S.box({ x: 12, y: y + 12, w: nameW, h: bandH - 24, text: l.name, role, fill: "semi", minW: false });
    l.items.forEach((it, k) => S.box({ x: nameW + 32 + k * (chipW + 14), y: y + 14, w: chipW, h: bandH - 28, text: it, role: "grey", fill: "semi", minW: false }));
    prev.push(name);
  });
  for (let i = 1; i < prev.length; i++) S.arrow({ from: prev[i - 1].id, to: prev[i].id, role: "grey" });
}

/** concentric-rings: nested discs, innermost ring first in the spec. Each outer ring carries its label and items at the top of its band. */
export function renderRings(spec, S) {
  const y0 = S.header(spec), n = spec.rings.length, band = 88;
  const core = spec.rings[0], coreText = `${core.label}\n${core.items.join(", ")}`;
  const r0 = Math.max(104, Math.ceil(S.tw(coreText) / 2) + 36);
  const rad = (k) => r0 + k * band, R = rad(n - 1), cx = R + 8, cy = y0 + R + 8;
  for (let k = n - 1; k >= 0; k--) S.box({ x: cx - rad(k), y: cy - rad(k), w: rad(k) * 2, h: rad(k) * 2, role: roleOf(spec.rings[k].role, k === 0 ? "red" : "blue"), fill: "semi", geo: "ellipse", minW: false });
  S.text({ x: cx, y: cy - S.th(coreText) / 2 - 4, text: coreText, role: "text", align: "middle" });
  for (let k = 1; k < n; k++) {
    const ring = spec.rings[k], t = `${ring.label}\n${ring.items.join(", ")}`;
    S.text({ x: cx, y: cy - rad(k) + 14, text: t, role: "text", align: "middle" });
  }
}

/** funnel: centered bars shrinking with value; the stage label inside, value and note beside. */
export function renderFunnel(spec, S) {
  const y0 = S.header(spec), max = Math.max(...spec.stages.map((s) => s.value)) || 1;
  const W = Math.max(Math.max(...spec.stages.map((s) => S.tw(s.label) + 48)) / 0.28, 720), rowH = 76, cx = W / 2;
  spec.stages.forEach((s, i) => {
    const w = Math.max(S.tw(s.label) + 48, (s.value / max) * W), y = y0 + i * rowH;
    S.box({ x: cx - w / 2, y, w, h: 60, text: s.label, role: i === spec.stages.length - 1 ? "green" : "blue", fill: "semi", minW: false });
    const prev = i === 0 ? 0 : spec.stages[i - 1].value;
    const pct = i === 0 || prev === 0 ? "" : `  ${Math.round((s.value / prev) * 100)}% of previous`;
    S.text({ x: cx + w / 2 + 20, y: y + 18, text: `${s.value}${pct}${s.note ? `  (${s.note})` : ""}`, role: "text" });
  });
}

/** anatomy-callout: one artifact card of mono-ish lines, numbered pins on its right with bound arrows to the pinned lines. */
export function renderAnatomy(spec, S) {
  const y0 = S.header(spec), lineH = 48;
  const cw = Math.max(...spec.artifact.lines.map((l) => S.tw(l)), S.tw(spec.artifact.title)) + 56, ch = 64 + spec.artifact.lines.length * lineH + 12;
  S.box({ x: 0, y: y0, w: cw, h: ch, role: "grey", fill: "none", minW: false });
  S.text({ x: 20, y: y0 + 14, text: spec.artifact.title, role: "grey" });
  const lines = spec.artifact.lines.map((l, i) => S.box({ x: 16, y: y0 + 56 + i * lineH, w: cw - 32, h: lineH - 8, text: l, role: "grey", fill: "semi", align: "start", minW: false, label: "text" }));
  const px = cw + 150;
  spec.callouts.forEach((c, i) => {
    const role = roleOf(c.role, "blue"), py = y0 + 40 + i * 104;
    const body = c.text ? `${c.label}\n${c.text}` : c.label;
    const pin = S.box({ x: px, y: py, w: 40, h: 40, text: String(i + 1), role, fill: "solid", geo: "ellipse", minW: false, label: "text" });
    S.box({ x: px + 56, y: py - 10, w: Math.max(S.tw(body) + 36, 260), h: 56, text: body, role, fill: "semi", align: "start", minW: false });
    S.arrow({ from: pin.id, to: lines[c.line].id, role });
  });
}
