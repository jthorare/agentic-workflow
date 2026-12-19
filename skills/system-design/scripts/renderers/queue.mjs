import { roleOf } from "./layout.mjs";

/** queue: one lane per queue, filled slots for waiting items, dashed empty slots up to the WIP cap, a retry pill and a dead-letter lane. */
export function renderQueue(spec, S) {
  let y = S.header(spec);
  const slotH = 56, gap = 12, nameW = Math.max(...spec.lanes.map((l) => S.tw(l.name, "s")), spec.deadLetter ? S.tw(spec.deadLetter.name) : 0) + 24;
  const slotW = Math.max(...spec.lanes.flatMap((l) => l.items.map((i) => S.tw(i.label) + 36)), ...(spec.deadLetter?.items ?? []).map((l) => S.tw(l) + 36), 96);
  const sx = nameW + 28;
  const lastRight = [];
  const laneBoxes = [];
  spec.lanes.forEach((lane) => {
    S.text({ x: 0, y: y + 12, text: lane.name, role: "text", w: nameW });
    const slots = Math.max(lane.capacity ?? 0, lane.items.length);
    let lastId = null, lastX = sx;
    for (let i = 0; i < slots; i++) {
      const it = lane.items[i], x = sx + i * (slotW + gap);
      const b = S.box({ x, y, w: slotW, h: slotH, text: it ? it.label : "", role: it ? roleOf(it.role, "blue") : "grey", fill: it ? "semi" : "none", dash: it ? "solid" : "dashed", minW: false });
      if (it) { lastId = b.id; lastX = x; }
    }
    const depthX = sx + slots * (slotW + gap) + 4;
    S.text({ x: depthX, y: y + 12, text: lane.capacity ? `depth ${lane.items.length} of ${lane.capacity}` : `depth ${lane.items.length}`, role: lane.capacity && lane.items.length >= lane.capacity ? "red" : "grey" });
    laneBoxes.push({ y, right: depthX, lastId, lastX });
    y += slotH + 36;
  });
  if (spec.retry || spec.deadLetter) {
    const ry = y;
    let retryBox = null, dlBox = null;
    const srcLane = [...laneBoxes].reverse().find((l) => l.lastId);
    if (spec.retry) retryBox = S.box({ x: srcLane ? srcLane.lastX : sx, y: ry, w: 200, h: 56, text: spec.retry.label, role: "violet", fill: "semi", geo: "rectangle" });
    if (spec.deadLetter) {
      const dy = ry + (spec.retry ? 56 + 44 : 0);
      S.text({ x: 0, y: dy + 12, text: spec.deadLetter.name, role: "red", w: nameW });
      spec.deadLetter.items.forEach((l, i) => { const b = S.box({ x: (retryBox ? retryBox.x : sx) + i * (slotW + gap), y: dy, w: slotW, h: slotH, text: l, role: "red", fill: "semi", minW: false }); if (!dlBox) dlBox = b; });
      if (!dlBox) dlBox = S.box({ x: retryBox ? retryBox.x : sx, y: dy, w: slotW, h: slotH, text: "empty", role: "red", fill: "none", dash: "dashed" });
    }
    const src = [...laneBoxes].reverse().find((l) => l.lastId);
    if (retryBox && src) S.arrow({ from: src.lastId, to: retryBox.id, role: "violet", dash: "dashed" });
    if (retryBox && dlBox) S.arrow({ from: retryBox.id, to: dlBox.id, role: "red" });
    else if (dlBox && src) S.arrow({ from: src.lastId, to: dlBox.id, role: "red", dash: "dashed", bend: 40 });
  }
}
