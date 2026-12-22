#!/usr/bin/env node
/**
 * CI & CLI runner for the PR description layout gate (`scripts/ci/pr-description.mjs`).
 *
 * Modes:
 *   1. Local file check:
 *        node scripts/ci/check-pr-description.mjs --body-file path/to/body.md [--pr 123]
 *   2. GitHub Actions CI (`GITHUB_EVENT_NAME` + `GITHUB_EVENT_PATH`):
 *      - `pull_request` / `merge_group`: reads the live PR body from GitHub REST API
 *        (falling back to the event payload when offline or unauthenticated) so retrying
 *        a job checks the current description.
 *      - `push` / `workflow_dispatch`: no-op exit 0 so required aggregator jobs succeed.
 *      - Skips `EXEMPT_AUTHORS` bots and `graphite-base` branches.
 *
 * Exit codes: 0 conforms or skipped/no-op, 1 layout violations, 2 usage/runtime error.
 */

import { appendFileSync, readFileSync } from "node:fs";
import { EXEMPT_AUTHORS, checkPrDescription } from "./pr-description.mjs";

const TEMPLATE_PATH = ".github/pull_request_template.md";

function parseArgs(argv) {
  let bodyFile;
  let prNumber;
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === "--body-file") {
      bodyFile = argv[++i];
      if (!bodyFile) throw new Error("--body-file requires a path");
    } else if (arg === "--pr") {
      const raw = argv[++i];
      if (!raw || !/^\d+$/.test(raw)) {
        throw new Error(`--pr requires a positive integer, got "${raw ?? ""}"`);
      }
      prNumber = Number.parseInt(raw, 10);
    } else if (arg === "--help" || arg === "-h") {
      console.log(
        "Usage: node scripts/ci/check-pr-description.mjs [--body-file <path> [--pr <number>]]",
      );
      process.exit(0);
    } else {
      throw new Error(`Unknown argument: ${arg}`);
    }
  }
  return { bodyFile, prNumber };
}

function writeSummary(markdown) {
  const summaryPath = process.env.GITHUB_STEP_SUMMARY;
  if (summaryPath) {
    appendFileSync(summaryPath, `${markdown}\n`, "utf8");
  }
}

function reportProblems({ prNumber, problems, repo }) {
  const label = prNumber !== undefined ? `PR #${prNumber}` : "PR";
  const templateUrl = repo
    ? `https://github.com/${repo}/blob/main/${TEMPLATE_PATH}`
    : TEMPLATE_PATH;
  const lines = [
    `${label}'s description does not follow the PR template (${templateUrl}):`,
    ...problems.map((problem) => `  - ${problem}`),
  ];
  console.error(lines.join("\n"));
  if (process.env.GITHUB_ACTIONS === "true") {
    for (const problem of problems) {
      console.error(`::error title=PR description::${problem}`);
    }
    writeSummary(
      [
        `### PR description check failed`,
        ``,
        `${label}'s description does not follow the [PR template](${templateUrl}):`,
        ``,
        ...problems.map((problem) => `- ${problem}`),
        ``,
        `Edit the PR description and this check will re-run automatically.`,
      ].join("\n"),
    );
  }
}

function parseMergeGroupPrNumber(headRef) {
  if (typeof headRef !== "string") return undefined;
  const match = /\/pr-(\d+)-/.exec(headRef);
  return match ? Number.parseInt(match[1], 10) : undefined;
}

async function fetchLivePullRequest({ repo, prNumber, token }) {
  const apiBase = process.env.GITHUB_API_URL || "https://api.github.com";
  const headers = {
    Accept: "application/vnd.github+json",
    "User-Agent": "agentic-workflow-pr-description-check",
  };
  if (token) headers.Authorization = `Bearer ${token}`;

  const response = await fetch(`${apiBase}/repos/${repo}/pulls/${prNumber}`, {
    headers,
  });
  if (!response.ok) {
    throw new Error(
      `GitHub API GET /repos/${repo}/pulls/${prNumber} failed with HTTP ${response.status}`,
    );
  }
  const data = await response.json();
  return {
    number: data.number,
    body: data.body ?? "",
    authorLogin: data.user?.login ?? "",
    headRef: data.head?.ref ?? "",
  };
}

async function resolvePrFromGitHubEnv() {
  const eventName = process.env.GITHUB_EVENT_NAME ?? "";
  if (eventName !== "pull_request" && eventName !== "merge_group") {
    console.log(
      `no-op: event "${eventName || "none"}" is not a pull_request or merge_group`,
    );
    return null;
  }

  const eventPath = process.env.GITHUB_EVENT_PATH;
  if (!eventPath) {
    throw new Error(
      `GITHUB_EVENT_PATH is not set for ${eventName} — refusing to report success`,
    );
  }
  const payload = JSON.parse(readFileSync(eventPath, "utf8"));
  const repo =
    process.env.GITHUB_REPOSITORY || payload.repository?.full_name || "";
  const token = process.env.GITHUB_TOKEN || "";

  let prNumber =
    payload.pull_request?.number ??
    parseMergeGroupPrNumber(payload.merge_group?.head_ref);
  const fallbackPr = payload.pull_request
    ? {
        number: payload.pull_request.number,
        body: payload.pull_request.body ?? "",
        authorLogin: payload.pull_request.user?.login ?? "",
        headRef: payload.pull_request.head?.ref ?? "",
      }
    : null;

  if (prNumber === undefined) {
    throw new Error(
      `PR description check ran on ${eventName} without a pull request number — refusing to report success`,
    );
  }

  // Prefer live GitHub API read when a token and repo are present so retrying a job sees description edits.
  if (repo && token && process.env.AW_PR_DESCRIPTION_OFFLINE !== "1") {
    try {
      const live = await fetchLivePullRequest({ repo, prNumber, token });
      return { pr: live, repo };
    } catch (error) {
      if (fallbackPr) {
        console.warn(
          `Warning: live GitHub PR fetch failed (${error.message}); using event payload`,
        );
        return { pr: fallbackPr, repo };
      }
      throw error;
    }
  }

  if (fallbackPr) {
    return { pr: fallbackPr, repo };
  }
  if (repo && process.env.AW_PR_DESCRIPTION_OFFLINE !== "1") {
    const live = await fetchLivePullRequest({ repo, prNumber, token: "" });
    return { pr: live, repo };
  }
  throw new Error(
    `Could not load PR #${prNumber} body from event payload or GitHub API`,
  );
}

async function main() {
  let parsed;
  try {
    parsed = parseArgs(process.argv.slice(2));
  } catch (error) {
    console.error(`check-pr-description: ${error.message}`);
    process.exit(2);
  }

  if (parsed.bodyFile) {
    const body = readFileSync(parsed.bodyFile, "utf8");
    const problems = checkPrDescription({ body, prNumber: parsed.prNumber });
    if (problems.length === 0) {
      console.log("PR description follows the template.");
      process.exit(0);
    }
    reportProblems({ prNumber: parsed.prNumber, problems, repo: "" });
    process.exit(1);
  }

  let resolved;
  try {
    resolved = await resolvePrFromGitHubEnv();
  } catch (error) {
    console.error(`check-pr-description: ${error.message}`);
    process.exit(2);
  }

  if (resolved === null) {
    process.exit(0);
  }

  const { pr, repo } = resolved;
  if (pr.headRef.includes("graphite-base")) {
    console.log(`Graphite base branch "${pr.headRef}" — skipping.`);
    process.exit(0);
  }
  if (EXEMPT_AUTHORS.has(pr.authorLogin)) {
    console.log(
      `PR #${pr.number} is by ${pr.authorLogin}, whose descriptions are generated — skipping.`,
    );
    process.exit(0);
  }

  const problems = checkPrDescription({ body: pr.body, prNumber: pr.number });
  if (problems.length === 0) {
    console.log(`PR #${pr.number} description follows the template.`);
    process.exit(0);
  }

  reportProblems({ prNumber: pr.number, problems, repo });
  process.exit(1);
}

await main();
