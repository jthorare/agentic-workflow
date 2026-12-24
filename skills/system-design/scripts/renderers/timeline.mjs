import { roleOf } from "./layout.mjs";

/** swimlane-timeline: one stripe per actor, one column per tick, bars spanning ticks. */
export function renderSwimlane(spec, S) {
  const y0 = S.header(spec), nameW = Math.max(...spec.lanes.map((l) => S.tw(l.name))) + 36, n = spec.ticks.length;
  const need = spec.lanes.flatMap((l) => l.bars.map((b) => (S.tw(b.label) + 40) / (b.end - b.start)));
  const cw = Math.ceil(Math.max(...need, ...spec.ticks.map((t) => S.tw(t) + 24), 90)), laneH = 76, x0 = nameW + 16;
  spec.ticks.forEach((t, i) => S.text({ x: x0 + i * cw + cw / 2, y: y0, text: t, role: "grey", align: "middle" }));
  const top = y0 + 40;
  for (let i = 0; i <= n; i++) S.line({ pts: [[x0 + i * cw, top], [x0 + i * cw, top + spec.lanes.length * laneH]], role: "grey", dash: "dotted" });
  spec.lanes.forEach((lane, li) => {
    const ly = top + li * laneH;
    S.line({ pts: [[0, ly + laneH], [x0 + n * cw, ly + laneH]], role: "grey", dash: "dotted" });
    S.text({ x: nameW, y: ly + 24, text: lane.name, role: "text", align: "end" });
    lane.bars.forEach((b) => S.box({ x: x0 + b.start * cw + 4, y: ly + 8, w: (b.end - b.start) * cw - 8, h: laneH - 16, text: b.label, role: roleOf(b.role, "blue"), fill: "semi", minW: false }));
  });
}

/** sequence-rail: actor boxes, dashed lifelines, one dot per message end and a bound arrow between the dots. */
export function renderSequenceRail(spec, S) {
  const y0 = S.header(spec), n = spec.actors.length;
  const gap = Math.ceil(Math.max(...spec.messages.map((m) => S.tw(m.label) + 56), ...spec.actors.map((a) => S.tw(a) + 56), 150));
  const ax = (i) => 20 + gap / 2 + i * gap, rowH = 66, top = y0 + 64 + 24;
  const bottom = top + spec.messages.length * rowH + 16;
  (spec.windows ?? []).forEach((w) => {
    const wy = top + w.from * rowH - 12, wh = (w.to - w.from + 1) * rowH - 8, wx = ax(0) - gap / 2 + 8, ww = gap * n - 16;
    S.box({ x: wx, y: wy, w: ww, h: wh, role: "violet", fill: "none", dash: "dashed", minW: false });
    S.text({ x: wx + ww + 14, y: wy + wh / 2 - 16, text: w.label, role: "violet" });
  });
  spec.actors.forEach((a, i) => {
    S.box({ x: ax(i) - (S.tw(a) + 36) / 2, y: y0, w: S.tw(a) + 36, h: 56, text: a, role: "grey", fill: "semi", minW: false });
    S.line({ pts: [[ax(i), y0 + 56], [ax(i), bottom]], role: "grey", dash: "dashed" });
  });
  spec.messages.forEach((m, i) => {
    const y = top + i * rowH + 18, fi = spec.actors.indexOf(m.from), ti = spec.actors.indexOf(m.to), role = roleOf(m.role, "grey");
    const a = S.box({ x: ax(fi) - 6 + (fi === ti ? 0 : 0), y: y - 6, w: 12, h: 12, role, fill: "solid", geo: "ellipse", minW: false });
    const b = S.box({ x: ax(ti) - 6, y: y - 6 + (fi === ti ? 30 : 0), w: 12, h: 12, role, fill: "solid", geo: "ellipse", minW: false });
    S.arrow({ from: a.id, to: b.id, role, dash: m.dashed ? "dashed" : "solid", bend: fi === ti ? 60 : 0 });
    // the label sits above the arrow as its own text: tldraw wraps an arrow label at a short fixed width
    S.text({ x: fi === ti ? ax(fi) + 70 : (ax(fi) + ax(ti)) / 2, y: y - 36 + (fi === ti ? 24 : 0), text: m.label, role: "text", align: "middle" });
  });
}
