#!/usr/bin/env node
// Check a page's legibility (legibility.mjs: paragraph cap, code density, table width, visual ratio), then render it at 1280
// and 390 px; fail on broken images, horizontal scroll or (a deck) a slide whose content overflows; write full-page screenshots.
// Usage: node verify_page.mjs <page.html> <out-dir> [--playwright-root <dir containing node_modules/playwright>] [--warn-only]
//        node verify_page.mjs <page.html> --checks-only [--warn-only]     legibility only: no browser, no screenshots
// --warn-only prints the legibility findings and does not fail on them (a pure backend page, a text appendix); broken images,
// horizontal scroll and slide overflow still fail. Exit 0 clean, 1 a finding, 2 bad arguments.
// Open every screenshot afterwards. A passing metric is not a review.
import { createRequire } from "node:module";
import path from "node:path";
import fs from "node:fs";
import { checkLegibility } from "./legibility.mjs";

const args = process.argv.slice(2);
const flag = (name) => { const i = args.indexOf(name); if (i < 0) return false; args.splice(i, 1); return true; };
const ri = args.indexOf("--playwright-root");
const root = ri > -1 ? args.splice(ri, 2)[1] : process.cwd();
const warnOnly = flag("--warn-only"), checksOnly = flag("--checks-only");
const [page, outDir] = args;
const usage = "usage: verify_page.mjs <page.html> <out-dir> [--playwright-root dir] [--warn-only] | <page.html> --checks-only [--warn-only]";
if (!page || (!outDir && !checksOnly) || args.length > 2 || args.some((a) => a.startsWith("--"))) { console.error(usage); process.exit(2); }
if (!fs.existsSync(page)) { console.error(`${page}: no such file`); process.exit(2); }

let failed = false;
const { findings, stats } = checkLegibility(fs.readFileSync(page, "utf8"));
for (const f of findings) console.log(`legibility ${f.kind}: ${f.message}`);
const counted = stats.deck ? `${stats.slidesWithVisual}/${stats.slides} slides with a visual` : `${stats.visuals} visuals for ${stats.sections} sections`;
console.log(`legibility ${findings.length ? `${findings.length} finding(s)${warnOnly ? " (warn-only)" : ""}` : "ok"}:`,
  `${stats.paragraphs} paragraphs, longest ${stats.maxWords} words, ${counted}`);
if (findings.length && !warnOnly) failed = true;
if (checksOnly) process.exit(failed ? 1 : 0);

const { chromium } = createRequire(path.join(path.resolve(root), "x.js"))("playwright");
fs.mkdirSync(outDir, { recursive: true });
const browser = await chromium.launch();
for (const [label, width] of [["desktop", 1280], ["phone", 390]]) {
  const p = await browser.newPage({ viewport: { width, height: 900 } });
  await p.goto("file://" + path.resolve(page));
  await p.waitForLoadState("load");
  const r = await p.evaluate(() => ({
    images: document.images.length,
    broken: [...document.images].filter((i) => !i.complete || i.naturalWidth === 0).map((i) => i.alt || i.src.slice(0, 60)),
    scrollW: document.documentElement.scrollWidth,
    clientW: document.documentElement.clientWidth,
  }));
  const shot = path.join(outDir, `${path.basename(page, ".html")}-${label}.png`);
  await p.screenshot({ path: shot, fullPage: true });
  const hscroll = r.scrollW > r.clientW + 1;
  // A deck (build_share.py's deck.html): every 1280x720 slide must hold its content; overflow is cut off when presenting.
  const overflow = await p.evaluate(() => [...document.querySelectorAll(".stagebox .slide")].map((s, i) => {
    const was = s.classList.contains("on"); s.classList.add("on");
    const over = s.scrollHeight > s.clientHeight + 1 || s.scrollWidth > s.clientWidth + 1;
    if (!was) s.classList.remove("on");
    return over ? i + 1 : 0;
  }).filter(Boolean));
  if (r.broken.length || hscroll || overflow.length) failed = true;
  console.log(label, width, "images", r.images, "broken", r.broken.length, r.broken, "hscroll", hscroll, `(${r.scrollW}/${r.clientW})`,
    ...(overflow.length ? ["overflowing slides", overflow] : []), shot);
}
await browser.close();
process.exit(failed ? 1 : 0);
