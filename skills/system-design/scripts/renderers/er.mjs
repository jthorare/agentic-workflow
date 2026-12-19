// er-schema: a basic grid of tables, one box per row, bound arrows from each foreign-key row to the primary-key row it points
// at. PR 3 replaces this with the DBChart-grade renderer (pills, crow's-foot ends, domain frames).
export function renderEr(spec, S) {
  const y0 = S.header(spec), rowH = 40, hdrH = 56, perRow = 3, gapX = 140, gapY = 70;
  const label = (c) => `${c.name}   ${c.type}${c.constraints?.length ? "   " + c.constraints.join(" ") : ""}`;
  const tw = (t) => Math.max(S.tw(t.name) + 40, ...t.columns.map((c) => S.tw(label(c)) + 36), 200);
  const heights = spec.tables.map((t) => hdrH + t.columns.length * rowH);
  const rows = [];
  for (let i = 0; i < spec.tables.length; i += perRow) rows.push(spec.tables.slice(i, i + perRow));
  const rowBoxes = {};
  let y = y0, ti = 0;
  for (const group of rows) {
    const widths = group.map(tw);
    let x = 0, rowTall = 0;
    group.forEach((t, k) => {
      const role = t.status === "new" ? "green" : t.status === "changed" ? "violet" : "blue";
      S.box({ x, y, w: widths[k], h: hdrH, text: t.name, role, fill: "solid", minW: false });
      t.columns.forEach((c, ci) => {
        const b = S.box({ x, y: y + hdrH + ci * rowH, w: widths[k], h: rowH, text: label(c), role: "grey", fill: ci % 2 ? "semi" : "none", align: "start", minW: false, label: "text" });
        rowBoxes[`${t.name}.${c.name}`] = b.id;
      });
      rowTall = Math.max(rowTall, heights[ti]);
      x += widths[k] + gapX; ti++;
    });
    y += rowTall + gapY;
  }
  (spec.refs ?? []).forEach((r) => S.arrow({ from: rowBoxes[r.from], to: rowBoxes[r.to], text: r.cardinality, role: "blue" }));
}
