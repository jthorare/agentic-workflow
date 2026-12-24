import { Scene } from "./layout.mjs";
import { renderCalendar } from "./calendar.mjs";
import { renderQueue } from "./queue.mjs";
import { renderBarChart, renderLineChart, renderPieChart } from "./charts.mjs";
import { renderQuadrant, renderHeatmap } from "./matrix.mjs";
import { renderSwimlane, renderSequenceRail } from "./timeline.mjs";
import { renderBeforeAfter, renderLayeredStack, renderRings, renderFunnel, renderAnatomy } from "./structure.mjs";
import { renderEr } from "./er.mjs";

export const RENDERERS = {
  calendar: renderCalendar,
  queue: renderQueue,
  "bar-chart": renderBarChart,
  "line-chart": renderLineChart,
  "pie-chart": renderPieChart,
  quadrant: renderQuadrant,
  "swimlane-timeline": renderSwimlane,
  "sequence-rail": renderSequenceRail,
  "before-after-split": renderBeforeAfter,
  "layered-stack": renderLayeredStack,
  "er-schema": renderEr,
  "concentric-rings": renderRings,
  funnel: renderFunnel,
  "heatmap-matrix": renderHeatmap,
  "anatomy-callout": renderAnatomy,
};

/** Lay a validated spec out as a Scene. `k` widens every text estimate (the retry after a growY or lint). */
export function buildScene(spec, k = 1) {
  const render = RENDERERS[spec.format];
  if (!render) throw new Error(`no renderer for format ${spec.format}`);
  const S = new Scene(k);
  render(spec, S);
  return S;
}
