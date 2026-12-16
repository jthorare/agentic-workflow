// Legibility checks for /system-design pages, on the page's HTML text (no browser). verify_page.mjs runs them on every page.
// The reading flow is everything outside <details> and <dialog>: a PR deep dive or a deep-ref appendix may stay dense.
//   paragraph   a <p> in the reading flow over 80 words
//   code        a <p> of 12+ words where more than 25% of the words sit inside <code>
//   table       a table in the reading flow with more than 6 columns
//   visuals     a deck (.stagebox .slide): fewer than 1 slide holding a visual per 4 slides. The shareable TDD (<body
//               class="share">, build_share.py): fewer than 1 visual per 4 sections. Any other page (tdd.html, persona
//               pages): fewer than 1 visual per 2 sections. An <h2> in the reading flow is one section.
// A visual: img, svg, figure, canvas, video, picture, or an element with class shot, visual, lifecycle, sim, stage,
// stage-frame, mock or dag. Nested visuals count once.
export const LIMITS = { paragraphWords: 80, codeShare: 0.25, codeMinWords: 12, tableCols: 6, slidesPerVisual: 4, shareSectionsPerVisual: 4, sectionsPerVisual: 2 };

const VOID = new Set("area base br col embed hr img input link meta param source track wbr".split(" "));
const RAW = new Set(["script", "style", "template", "textarea", "title"]);
const CLOSES_P = new Set(("address article aside blockquote details dialog div dl fieldset figcaption figure footer form h1 h2 h3 h4 h5 h6 " +
  "header hr main nav ol p pre section table ul").split(" "));
const VISUAL_TAGS = new Set(["img", "svg", "figure", "canvas", "video", "picture"]);
const VISUAL_CLASSES = ["shot", "visual", "lifecycle", "sim", "stage", "stage-frame", "mock", "dag"];
const TOKEN = /<!--[\s\S]*?-->|<![^>]*>|<\/([a-zA-Z][\w-]*)\s*>|<([a-zA-Z][\w-]*)((?:[^>"']|"[^"]*"|'[^']*')*)>|([^<]+)|</g;

const words = (s) => s.replace(/&[a-z#0-9]+;/gi, " ").split(/\s+/).filter(Boolean);
const classesOf = (attrs) => new Set(((/\bclass\s*=\s*("([^"]*)"|'([^']*)')/i.exec(attrs) ?? [])[2] ?? "").split(/\s+/).filter(Boolean));

/** Check one page's HTML. Returns { findings: [{kind, message}], stats }. */
export function checkLegibility(html, limits = LIMITS) {
  const L = { ...LIMITS, ...limits };
  const findings = [];
  const stack = []; // { tag, exempt, visual, code, slide }
  let para = null; // { words: [], code: 0 }
  let table = null; // { rows: 0, cols: 0, cur: 0, depth }
  const isDeck = /class\s*=\s*["'][^"']*\bstagebox\b/.test(html);
  const isShare = /<body[^>]*\bclass\s*=\s*["'][^"']*\bshare\b/i.test(html);
  let sections = 0, visuals = 0, slides = 0, slidesWithVisual = 0, paragraphs = 0, maxWords = 0;
  let slide = null; // { visual: false }
  const top = () => stack[stack.length - 1];
  const exempt = () => !!top()?.exempt;

  const closePara = () => {
    if (!para) return;
    const n = para.words.length;
    paragraphs++;
    maxWords = Math.max(maxWords, n);
    const head = para.words.slice(0, 8).join(" ");
    if (n > L.paragraphWords)
      findings.push({ kind: "paragraph", message: `${n} words (cap ${L.paragraphWords}): "${head} ..." — cut it, split it or move it into <details class="deep-ref">` });
    if (n >= L.codeMinWords && para.code / n > L.codeShare)
      findings.push({ kind: "code", message: `${Math.round((100 * para.code) / n)}% of ${n} words in <code> (cap ${Math.round(L.codeShare * 100)}%): "${head} ..." — say it in words; the path:line list goes to the PR card or a deep-ref` });
    para = null;
  };
  const closeTable = () => {
    if (!table) return;
    if (table.cols > L.tableCols) findings.push({ kind: "table", message: `a table with ${table.cols} columns (cap ${L.tableCols}) — split it or move it into <details class="deep-ref">` });
    table = null;
  };
  const pop = (name) => {
    const i = stack.map((e) => e.tag).lastIndexOf(name);
    if (i < 0) return;
    while (stack.length > i) {
      const e = stack.pop();
      if (e.tag === "p") closePara();
      if (e.isTable) closeTable();
      if (e.isSlide) { if (slide?.visual) slidesWithVisual++; slide = null; }
    }
  };

  TOKEN.lastIndex = 0;
  for (let m; (m = TOKEN.exec(html));) {
    const [all, closing, opening, attrs = "", text] = m;
    if (text !== undefined || all === "<") {
      if (!para) continue;
      const w = words(text ?? all);
      para.words.push(...w);
      if (stack.some((e) => e.code)) para.code += w.length;
      continue;
    }
    if (closing) { pop(closing.toLowerCase()); continue; }
    if (!opening) continue;
    const tag = opening.toLowerCase();
    const cls = classesOf(attrs);
    if (RAW.has(tag)) {
      const end = html.toLowerCase().indexOf(`</${tag}`, TOKEN.lastIndex);
      TOKEN.lastIndex = end < 0 ? html.length : end;
      continue;
    }
    if (CLOSES_P.has(tag) && stack.some((e) => e.tag === "p")) pop("p");
    const inExempt = exempt() || tag === "details" || tag === "dialog" || cls.has("deep-ref") || cls.has("notes") || cls.has("notes-pane");
    const ancestorVisual = stack.some((e) => e.visual);
    const visual = VISUAL_TAGS.has(tag) || VISUAL_CLASSES.some((c) => cls.has(c));
    if (visual && !ancestorVisual && !inExempt) {
      visuals++;
      if (slide) slide.visual = true;
    }
    if (!inExempt && !isDeck && tag === "h2") sections++;
    if (!inExempt && tag === "p") { closePara(); para = { words: [], code: 0 }; }
    if (!inExempt && tag === "table" && !table) table = { cols: 0, cur: 0, rows: 0, depth: stack.length };
    if (table && tag === "tr") { table.cur = 0; table.rows++; }
    if (table && (tag === "td" || tag === "th")) {
      const span = Number((/\bcolspan\s*=\s*["']?(\d+)/i.exec(attrs) ?? [])[1] ?? 1);
      table.cur += span;
      table.cols = Math.max(table.cols, table.cur);
    }
    const isSlide = isDeck && cls.has("slide") && !slide;
    if (isSlide) { slides++; slide = { visual: false }; }
    const selfClosing = VOID.has(tag) || /\/\s*$/.test(attrs);
    if (selfClosing) continue;
    stack.push({ tag, exempt: inExempt, visual: visual || ancestorVisual, code: tag === "code", isTable: !!table && table.depth === stack.length && tag === "table", isSlide });
  }
  while (stack.length) pop(stack[stack.length - 1].tag);
  closePara();
  closeTable();

  if (isDeck) {
    const need = Math.ceil(slides / L.slidesPerVisual);
    if (slidesWithVisual < need)
      findings.push({ kind: "visuals", message: `${slidesWithVisual} of ${slides} slides hold a visual; need ${need} (1 per ${L.slidesPerVisual} slides) — add a diagram, mockup, screenshot or lifecycle` });
  } else {
    const per = isShare ? L.shareSectionsPerVisual : L.sectionsPerVisual;
    const need = Math.ceil(sections / per);
    if (visuals < need)
      findings.push({ kind: "visuals", message: `${visuals} visuals for ${sections} sections; need ${need} (1 per ${per} sections) — add a focused diagram, mockup or screenshot` });
  }
  return { findings, stats: { deck: isDeck, share: isShare, paragraphs, maxWords, sections, slides, slidesWithVisual, visuals } };
}
