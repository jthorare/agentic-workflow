import { roleOf } from "./layout.mjs";

/** calendar: slot columns, one row per event; a window is a dashed band, a cron a tick per slot, markers are vertical lines. */
export function renderCalendar(spec, S) {
  let y = S.header(spec);
  const n = spec.slots.length;
  const cw = Math.max(Math.max(...spec.slots.map((l) => S.tw(l) + 28)), Math.min(130, Math.floor(1040 / n)));
  const x0 = 0, rowH = 72, hdrH = 56;
  spec.slots.forEach((l, i) => S.box({ x: x0 + i * cw + 3, y, w: cw - 6, h: hdrH, text: l, role: "grey", fill: "semi", minW: false }));
  const top = y + hdrH + 12, bottom = top + spec.events.length * rowH + 8;
  for (let i = 0; i <= n; i++) S.line({ pts: [[x0 + i * cw, y + hdrH], [x0 + i * cw, bottom]], role: "grey", dash: "dotted" });
  spec.events.forEach((e, r) => {
    const end = e.end ?? e.start + 1, ry = top + r * rowH, bx = x0 + e.start * cw + 4, bw = (end - e.start) * cw - 8, role = roleOf(e.role);
    const fits = S.tw(e.label) + 36 <= bw;
    if (e.kind === "cron") {
      for (let s = e.start; s < end; s++) S.box({ x: x0 + s * cw + cw / 2 - 9, y: ry + 19, w: 18, h: 18, role, fill: "solid", geo: "ellipse", minW: false });
      const lx = x0 + end * cw + 12;
      S.text({ x: lx, y: ry + 12, text: e.label, role });
    } else {
      S.box({ x: bx, y: ry, w: bw, h: 56, text: fits ? e.label : "", role, fill: e.kind === "window" ? "pattern" : "semi", dash: e.kind === "window" ? "dashed" : "solid", minW: false });
      if (!fits) S.text({ x: x0 + end * cw + 8, y: ry + 12, text: e.label, role });
    }
  });
  (spec.markers ?? []).forEach((m) => {
    const mx = x0 + m.at * cw + cw / 2, role = roleOf(m.role, "red");
    S.line({ pts: [[mx, y + hdrH], [mx, bottom + 4]], role, dash: "dashed", size: "m" });
    S.text({ x: mx, y: bottom + 10, text: m.label, role, align: "middle" });
  });
}
