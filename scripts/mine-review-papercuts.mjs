#!/usr/bin/env node
// Node 20+. --ignore-file accepts a JSON object mapping signature hashes to ISO decision dates.
// --json is the default. Review text never goes into the shared ROI log.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { appendFileSync, constants, lstatSync, mkdirSync, readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";

const day = 86400000;
const now = Date.now();

function reviewsDir() {
  // A scheduled command starts in the target checkout without the skill preamble.
  const helper = fileURLToPath(new URL("../skills/_shared/repo-slug.sh", import.meta.url));
  const base = process.env.AW_DIR || execFileSync("bash", [
    "-c", 'source "$1" && printf %s "$AW_DIR"', "mine", helper,
  ], { encoding: "utf8" });
  return join(base, "reviews");
}

function positive(value, flag) {
  if (!/^[1-9]\d*$/.test(value) || !Number.isSafeInteger(Number(value))) {
    throw new Error(`--${flag} requires a positive integer`);
  }
  return Number(value);
}

function clean(value) {
  return typeof value === "string"
    ? value.replace(/[\p{Cc}\p{Cf}<>]/gu, " ").replace(/\s+/gu, " ").trim()
    : "";
}

function safePath(path) {
  return typeof path === "string" && path.length <= 200 && clean(path) === path &&
    !/^[a-z]:|\\/i.test(path) && path.split("/").every(part => part && part !== "." && part !== "..");
}

function archive(dir) {
  try {
    return readdirSync(dir).filter(name => name.endsWith(".json") &&
      !/-(deps|duplicates|verifier|lens-.*)\.json$/.test(name)).sort();
  } catch (error) {
    if (error.code === "ENOENT") return [];
    throw error;
  }
}

function readReview(file, since) {
  try {
    const stat = lstatSync(file);
    if (!stat.isFile()) return;
    const review = JSON.parse(readFileSync(file, { encoding: "utf8", flag: constants.O_RDONLY | constants.O_NOFOLLOW }));
    if (!Array.isArray(review?.reviewers)) return;
    if (review.reviewed_at != null && typeof review.reviewed_at !== "string") return;
    const at = review.reviewed_at == null ? stat.mtimeMs : Date.parse(review.reviewed_at);
    if (at >= since && at <= now) return review;
  } catch (error) {
    if (!(error instanceof SyntaxError) && !["ENOENT", "ELOOP"].includes(error.code)) throw error;
  }
}

function cooldown(file) {
  if (!file) return new Set();
  const dates = JSON.parse(readFileSync(file, "utf8"));
  if (!dates || typeof dates !== "object" || Array.isArray(dates)) throw new Error("Expected a decision date map");
  return new Set(Object.keys(dates).filter(hash => {
    const at = Date.parse(dates[hash]);
    return at > now - 30 * day && at <= now;
  }));
}

function mine(dir, days, minCount, ignored) {
  const groups = new Map();
  let scannedFiles = 0;
  for (const name of archive(dir)) {
    const review = readReview(join(dir, name), now - days * day);
    if (!review) continue;
    scannedFiles++;
    for (const reviewer of review.reviewers) {
      const agent = clean(reviewer?.agent);
      if (!agent || !Array.isArray(reviewer.issues)) continue;
      for (const issue of reviewer.issues) {
        const lens = clean(issue?.lens_id);
        const summary = clean(issue?.summary);
        if (!lens || !summary) continue;
        const key = JSON.stringify([agent, lens, summary.toLowerCase()]);
        const signatureHash = createHash("sha256").update(key).digest("hex");
        if (ignored.has(signatureHash)) continue;
        if (!groups.has(signatureHash)) {
          groups.set(signatureHash, {
            signatureHash, agent: agent.slice(0, 64), lens_id: lens.slice(0, 100),
            sampleSummary: summary.slice(0, 200).replace(/[\uD800-\uDBFF]$/, ""),
            samplePaths: [], count: 0,
          });
        }
        const group = groups.get(signatureHash);
        group.count++;
        if (group.samplePaths.length < 3 && safePath(issue.path) && !group.samplePaths.includes(issue.path)) {
          group.samplePaths.push(issue.path);
        }
      }
    }
  }
  const ranked = [...groups.values()].filter(group => group.count >= minCount)
    .sort((a, b) => b.count - a.count || a.signatureHash.localeCompare(b.signatureHash));
  const topCandidate = ranked[0] ?? null;
  return {
    scannedFiles, candidateCount: ranked.length, topSignatureHash: topCandidate?.signatureHash ?? null,
    topSignature: topCandidate?.sampleSummary ?? null, topCandidate, candidates: ranked.slice(0, 10),
  };
}

function main() {
  const { values } = parseArgs({ options: {
    dir: { type: "string" }, days: { type: "string", default: "30" },
    "min-count": { type: "string", default: "3" }, "ignore-file": { type: "string" },
    "roi-log": { type: "string" }, json: { type: "boolean" },
  } });
  const result = mine(values.dir || reviewsDir(), positive(values.days, "days"),
    positive(values["min-count"], "min-count"), cooldown(values["ignore-file"]));
  if (values["roi-log"]) {
    const log = values["roi-log"];
    mkdirSync(dirname(log), { recursive: true });
    const { scannedFiles, candidateCount, candidates } = result;
    const metric = { at: new Date(now).toISOString(), tool: "mine-review-papercuts", scannedFiles,
      candidateCount, topTenHits: candidates.reduce((sum, item) => sum + item.count, 0) };
    appendFileSync(log, JSON.stringify(metric) + "\n", {
      flag: constants.O_WRONLY | constants.O_CREAT | constants.O_APPEND | constants.O_NOFOLLOW,
    });
  }
  console.log(JSON.stringify(result));
}

try {
  main();
} catch (error) {
  console.error("mine-review-papercuts:", error.message);
  process.exitCode = 1;
}
