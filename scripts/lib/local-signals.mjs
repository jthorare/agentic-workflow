// Helpers shared by the collectors that read local Sindri, review and git records
// (collect-empirical-friction.mjs, collect-longitudinal-trends.mjs).
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

export const MAX_TEXT_LEN = 200;

const AUX_REVIEW_SUFFIXES = [
  "-deps.json",
  "-duplicates.json",
  "-dispositions.json",
  "-worklist.json",
  "-triage.json",
  "-verifier.json",
  "-meta.json",
  "-metadata.json",
  "-duplicates-post.json",
  "-address-duplicates.json",
  "-fix-duplicates.json",
  ".pr.json",
  ".plan.json",
  ".post.json",
  ".response.json",
  ".post-comments.json",
  ".post-threads.json",
  ".address-comments.json",
  ".address-threads.json",
  ".threads-all.json",
  ".architecture.json",
];

const ERROR_CODE_RE = /\b(?:SND|GRAPH)-[A-Z0-9-]+\b/g;

const EMAIL_RE = /\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b/g;
const TOKEN_PATTERNS = [
  /(?<![A-Za-z0-9])(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9_]{8,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])github_pat_[A-Za-z0-9_]{12,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])sk-(?:proj-|ant-|live-|test-)?[A-Za-z0-9_-]{8,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])Bearer\s+[A-Za-z0-9._~+/=-]{6,}/gi,
  /(?<![A-Za-z0-9])AKIA[0-9A-Z]{12,}(?![A-Za-z0-9])/g,
  /(?<![A-Za-z0-9])xox[baprs]-[A-Za-z0-9-]{8,}(?![A-Za-z0-9])/g,
];

export function parsePositiveInt(raw, flag) {
  if (!/^[1-9]\d*$/.test(String(raw))) {
    throw new Error(`${flag} must be a positive integer, got '${raw}'`);
  }
  const n = Number.parseInt(raw, 10);
  if (!Number.isSafeInteger(n) || n <= 0) {
    throw new Error(`${flag} must be a positive integer, got '${raw}'`);
  }
  return n;
}

export function deriveRepoSlug(repoDir) {
  try {
    const url = execFileSync("git", ["-C", repoDir, "remote", "get-url", "origin"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (url) {
      const m = /[:/]([^/]+\/[^/]+?)(?:\.git)?$/.exec(url);
      if (m) return m[1].replace("/", "-");
    }
  } catch {
    // Non-git directory or no origin remote: fall back to basename.
  }
  return path.basename(repoDir) || "repo";
}

export function deriveRepoBasename(repoDir) {
  try {
    const common = execFileSync("git", ["-C", repoDir, "rev-parse", "--git-common-dir"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (common) {
      const resolvedCommon = path.resolve(repoDir, common);
      if (path.basename(resolvedCommon) === ".git") {
        const parentName = path.basename(path.dirname(resolvedCommon));
        if (parentName) return parentName;
      }
    }
  } catch {
    // Fall back to toplevel or repoDir basename.
  }
  try {
    const top = execFileSync("git", ["-C", repoDir, "rev-parse", "--show-toplevel"], {
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
    if (top) return path.basename(top);
  } catch {
    // Fall back to resolved repoDir basename.
  }
  return path.basename(repoDir) || "repo";
}

export function buildScrubber(opts) {
  const candidates = new Set();
  for (const p of [
    opts.repo,
    opts.reviewsDir,
    opts.stateDir,
    opts.sindriHome,
    process.cwd(),
    process.env.HOME,
    os.homedir(),
  ]) {
    if (!p || typeof p !== "string") continue;
    const trimmed = p.replace(/\/+$/, "");
    if (trimmed.length > 1) {
      candidates.add(trimmed);
      try {
        const real = fs.realpathSync(trimmed).replace(/\/+$/, "");
        if (real.length > 1) candidates.add(real);
      } catch {
        // Path may not exist on disk.
      }
    }
  }

  const hostPaths = [...candidates].sort((a, b) => b.length - a.length);

  return function scrubText(raw, maxLen = MAX_TEXT_LEN) {
    if (raw === null || raw === undefined) return "";
    let s = String(raw);

    for (const p of hostPaths) {
      if (s.includes(p)) {
        s = s.split(p).join("[path]");
      }
    }

    // Scrub remaining absolute user home prefixes even if they belong to another user/host.
    s = s.replace(/(?:\/Users|\/home)\/[A-Za-z0-9._-]+/g, "[path]");
    s = s.replace(EMAIL_RE, "[email]");
    for (const re of TOKEN_PATTERNS) {
      s = s.replace(re, "[redacted]");
    }

    // Strip XML tags and any leftover angle brackets so untrusted text cannot break prompt fences.
    s = s.replace(/<[^>]*>/g, " ").replace(/[<>]/g, "");

    // Normalize whitespace controls to spaces and drop all other ASCII control characters.
    s = s
      .replace(/[\r\n\t]+/g, " ")
      .replace(/[\u0000-\u001f\u007f]/g, "")
      .replace(/\s+/g, " ")
      .trim();

    if (s.length > maxLen) {
      s = s.slice(0, maxLen).trimEnd();
    }
    return s;
  };
}

export function isSymlinkOrUnreadable(filePath) {
  try {
    return fs.lstatSync(filePath).isSymbolicLink();
  } catch {
    return true;
  }
}

export function normalizeRepoPath(rawPath, repoDir) {
  if (typeof rawPath !== "string") return null;
  let p = rawPath.trim().replace(/\\/g, "/");
  if (!p || p.includes("\0") || /[\u0000-\u001f\u007f<>]/.test(p)) return null;
  if (p.startsWith("/") || /^[A-Za-z]:\//.test(p)) return null;
  while (p.startsWith("./")) p = p.slice(2);
  if (!p) return null;

  const segments = p.split("/");
  if (segments.some((seg) => !seg || seg === "." || seg === "..")) return null;
  const normalized = segments.join("/");
  if (EMAIL_RE.test(normalized)) {
    EMAIL_RE.lastIndex = 0;
    return null;
  }
  EMAIL_RE.lastIndex = 0;
  for (const re of TOKEN_PATTERNS) {
    const matched = re.test(normalized);
    re.lastIndex = 0;
    if (matched) return null;
  }

  const resolved = path.resolve(repoDir, normalized);
  const repoPrefix = repoDir.endsWith(path.sep) ? repoDir : repoDir + path.sep;
  if (resolved !== repoDir && !resolved.startsWith(repoPrefix)) return null;

  // Reject if any existing component along the path inside repoDir is a symlink.
  let cur = repoDir;
  for (const seg of segments) {
    cur = path.join(cur, seg);
    try {
      if (fs.lstatSync(cur).isSymbolicLink()) return null;
    } catch {
      // File or parent may have been deleted since an older commit; lexical validation already passed.
      break;
    }
  }

  return normalized;
}

export function areaOfPath(relPath) {
  const parts = relPath.split("/");
  if (parts.length <= 1) return "(root)";
  if (parts.length === 2) return parts[0];
  return `${parts[0]}/${parts[1]}`;
}

export function shaPrefix(input) {
  return createHash("sha256").update(input).digest("hex").slice(0, 12);
}

export function extractErrorCodes(errorText) {
  if (typeof errorText !== "string" || !errorText) return [];
  const matches = errorText.match(ERROR_CODE_RE);
  if (!matches) return [];
  return [...new Set(matches)].sort();
}

export function isAuxiliaryReviewFile(name) {
  if (!name.endsWith(".json")) return true;
  for (const suffix of AUX_REVIEW_SUFFIXES) {
    if (name.endsWith(suffix)) return true;
  }
  if (/-lens-[^/]+\.json$/.test(name) || /-result-[^/]+\.json$/.test(name)) {
    return true;
  }
  return false;
}

// A failed or timed-out run. Takes the lower-case status and the raw error text.
export function isFailedRun(status, rawError) {
  return (
    status === "failed" ||
    status === "timeout" ||
    status === "timed_out" ||
    status === "timed-out" ||
    status === "error" ||
    (status === "cancelled" && /timeout|timed[_ -]?out/i.test(rawError))
  );
}

// The workflow's slug from a run key such as "build-gate@2:10".
export function workflowSlugOf(key, workflowId, scrubText) {
  const keyStr = typeof key === "string" ? key : "";
  const raw = keyStr.includes("@") ? keyStr.split("@")[0] : String(workflowId || keyStr || "workflow");
  return scrubText(raw, 80).replace(/[^A-Za-z0-9._:/-]/g, "-") || "workflow";
}

// The columns of view_workflow_runs that currentRevisions needs besides key, workflowId, revision and startedAt.
export const RUN_ORIGIN_COLUMNS = [
  "json_extract(row_json, '$.mode') AS mode",
  "CASE WHEN json_valid(json_extract(row_json, '$.trigger'))" +
    " THEN json_extract(json_extract(row_json, '$.trigger'), '$.kind') END AS triggerKind",
].join(", ");

// The revision of each workflow's last started run. Not the highest number: a rollback runs an older one again.
// A test run may use a draft and a rerun repeats an old revision, so they decide only when nothing else ran.
export function currentRevisions(rows, scrubText) {
  const latest = new Map();
  for (const row of rows) {
    const startedMs = Date.parse(row.startedAt) || 0;
    const decides = row.mode !== "test" && row.triggerKind !== "rerun";
    const slug = workflowSlugOf(row.key, row.workflowId, scrubText);
    const seen = latest.get(slug);
    const newer = !seen || (decides === seen.decides ? startedMs > seen.startedMs : decides);
    if (newer) latest.set(slug, { startedMs, decides, revision: row.revision });
  }
  return latest;
}

// Calls read(query) with a read-only query function over a private copy of a live WAL database. `.backup` takes
// no write lock and includes rows that are still in the WAL; a raw file copy would miss them.
export function withSqliteSnapshot(dbPath, read, { timeoutMs = 10_000 } = {}) {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), "aw-friction-db-"));
  // why: `-init /dev/null` keeps ~/.sqliterc out, and unlike `-noinit` SQLite 3.45 (Ubuntu 24.04) knows it
  const run = (args) => {
    try {
      return execFileSync("sqlite3", ["-batch", "-init", "/dev/null", ...args], {
        cwd: tmpDir,
        encoding: "utf8",
        maxBuffer: 64 * 1024 * 1024,
        stdio: ["ignore", "pipe", "pipe"],
        timeout: timeoutMs,
      });
    } catch (error) {
      if (error.code === "ENOENT") console.error("sqlite3 is missing: the workflow and launch data are skipped (install sqlite3)");
      throw error;
    }
  };
  try {
    run(["-readonly", "-cmd", ".timeout 2000", dbPath, ".backup snap.db"]);
    return read((sql) => {
      const out = run(["-json", "snap.db", `PRAGMA query_only = ON; ${sql}`]).trim();
      return out ? JSON.parse(out) : [];
    });
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true });
  }
}

// The review reports in reviewsDir since cutoffMs, as { doc, atMs } in file-name order. Null when the directory can't
// be read. Skips auxiliary files, symlinks and malformed JSON.
export function readReviews(reviewsDir, cutoffMs) {
  let realDir;
  let entries;
  try {
    const stat = fs.lstatSync(reviewsDir);
    if (!stat.isDirectory() || stat.isSymbolicLink()) return null;
    realDir = fs.realpathSync(reviewsDir);
    entries = fs.readdirSync(reviewsDir).sort();
  } catch {
    return null;
  }

  const reviews = [];
  for (const name of entries) {
    if (isAuxiliaryReviewFile(name)) continue;
    const fullPath = path.join(reviewsDir, name);
    try {
      const stat = fs.lstatSync(fullPath);
      if (!stat.isFile() || stat.isSymbolicLink()) continue;
      if (!fs.realpathSync(fullPath).startsWith(realDir + path.sep)) continue;
      const doc = JSON.parse(fs.readFileSync(fullPath, "utf8"));
      if (!doc || typeof doc !== "object" || !Array.isArray(doc.reviewers)) continue;
      const reviewedMs = typeof doc.reviewed_at === "string" ? Date.parse(doc.reviewed_at) : Number.NaN;
      const atMs = Number.isNaN(reviewedMs) ? stat.mtimeMs : reviewedMs;
      if (atMs >= cutoffMs) reviews.push({ doc, atMs });
    } catch {
      // A half-written or unreadable review is not evidence.
    }
  }
  return reviews;
}
