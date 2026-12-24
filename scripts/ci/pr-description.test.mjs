import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";

import {
  checkPrDescription,
  countSentences,
  mediaHowTo,
} from "./pr-description.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, "../..");
const TEMPLATE = readFileSync(
  resolve(ROOT, ".github/pull_request_template.md"),
  "utf8",
);
const CLI = resolve(HERE, "check-pr-description.mjs");

const CONFORMING = `## What
Staff search on the hospital Day view is a search field with results under it.

## Why
Design asked for the field without a caret.

## How
The design-system \`Search\` takes its results as children, e.g. a list of people.

## Media

| Before | After |
| --- | --- |
| ![Before: closed](https://example.test/a.png) | ![After: closed](https://example.test/b.png) |

### Affected pages
- \`/schedule?range=day\`

## Links

Fixes FRN-8126
Follow-up: FRN-8216

<details>
<summary>Agent Notes</summary>

### Changes
- \`Search.tsx\`: renders children in a popover.

#### Not proven
- Disabled state.

### Tests
- \`search.unit.test.tsx\` passes.

</details>
`;

describe("checkPrDescription", () => {
  it("accepts a description in the template layout", () => {
    assert.deepEqual(checkPrDescription({ body: CONFORMING }), []);
  });

  it("accepts the layout without Links or Agent Notes", () => {
    const body = `## What\nA.\n\n## Why\nB.\n\n## How\nC.\n\n## Media\nN/A: backend only.\n`;
    assert.deepEqual(checkPrDescription({ body }), []);
  });

  it("rejects the unfilled template, naming each empty section", () => {
    assert.deepEqual(checkPrDescription({ body: TEMPLATE }), [
      `"## What" is empty.`,
      `"## Why" is empty.`,
      `"## How" is empty.`,
      `"## Media" is empty. ${mediaHowTo()}`,
    ]);
  });

  it("tells the author how to add a diagram when ## Media is empty or missing", () => {
    const empty = `## What\nA.\n\n## Why\nB.\n\n## How\nC.\n\n## Media\n`;
    const missing = `## What\nA.\n\n## Why\nB.\n\n## How\nC.\n`;
    for (const body of [empty, missing]) {
      const [problem] = checkPrDescription({ body, prNumber: 4242 });
      assert.match(problem, /\/attach-diagram-to-pr/);
      assert.match(problem, /gh pr edit 4242 --attach \.\/diagram\.png/);
      assert.match(problem, /re-runs on description edit/);
      assert.match(problem, /retry the job/);
      assert.match(problem, /N\/A: <why there is nothing visible>/);
    }
    assert.match(
      checkPrDescription({ body: missing, prNumber: 4242 })[0],
      /^"## Media" is missing\. /,
    );
    assert.match(
      checkPrDescription({ body: empty })[0],
      /gh pr edit <n> --attach/,
    );
  });

  it("accepts a diagram as the only Media, with or without an N/A line", () => {
    const diagram = "![How it works](https://example.test/diagram.png)";
    for (const media of [diagram, `N/A: backend only.\n\n${diagram}`]) {
      const body = `## What\nA.\n\n## Why\nB.\n\n## How\nC.\n\n## Media\n\n${media}\n`;
      assert.deepEqual(checkPrDescription({ body }), []);
    }
  });

  it("accepts the template once its sections are filled", () => {
    const filled = TEMPLATE.replace(
      "<!-- What changed, as the user or the system sees it. -->",
      "A.",
    )
      .replace("<!-- The problem or request behind it. -->", "B.")
      .replace("<!-- The approach, in one sentence. -->", "C.")
      .replace(/## Media\n\n<!--[\s\S]*?-->/, "## Media\n\nN/A: CI only.");
    assert.deepEqual(checkPrDescription({ body: filled }), []);
  });

  it("rejects a summary longer than four sentences", () => {
    const body = CONFORMING.replace(
      "Design asked for the field without a caret.",
      "Design asked for it. It had a caret. Nobody liked it.",
    );
    assert.deepEqual(checkPrDescription({ body }), [
      "What, Why and How hold 5 sentences; keep them to 4 in total and move the detail into Agent Notes.",
    ]);
  });

  it("rejects Linear keys and links in the summary", () => {
    const body = CONFORMING.replace(
      "Design asked for the field without a caret.",
      "See https://linear.app/vitalize/issue/FRN-8126.",
    ).replace("e.g. a list of people.", "as FND-12 asked.");
    assert.deepEqual(checkPrDescription({ body }), [
      `"## Why" links a Linear issue. Put issue links under "## Links".`,
      `"## How" links a Linear issue. Put issue links under "## Links".`,
    ]);
  });

  it("does not read UTF-8 or a CVE id as a Linear issue", () => {
    const body = CONFORMING.replace(
      "Design asked for the field without a caret.",
      "UTF-8 names broke it, unlike CVE-2026-1.",
    );
    assert.deepEqual(checkPrDescription({ body }), []);
  });

  it("sends implementation sections from older PRs into Agent Notes", () => {
    const body = CONFORMING.replace(
      "## Links",
      "## Root cause\nX.\n\n## Links",
    );
    assert.deepEqual(checkPrDescription({ body }), [
      `"## Root cause" is not a summary section. Move it into Agent Notes as a "###" subsection (Changes, Root cause, Decisions, Tests, Evidence, Rollout, Follow-ups).`,
    ]);
  });

  it("names the section an old heading became", () => {
    const body = CONFORMING.replace("## Media", "## Screenshots");
    assert.deepEqual(checkPrDescription({ body }), [
      `"## Screenshots" is now "## Media".`,
    ]);
  });

  it("rejects missing and out-of-order sections", () => {
    const body = `## Why\nB.\n\n## What\nA.\n\n## Media\nN/A: none.\n`;
    assert.deepEqual(checkPrDescription({ body }), [
      `"## How" is missing.`,
      "Sections are out of order: found Why, What, Media, expected What, Why, Media.",
    ]);
  });

  it("rejects text before ## What", () => {
    const body = `Fixes FRN-1\n\n${CONFORMING}`;
    assert.deepEqual(checkPrDescription({ body }), [
      `The description must start with "## What".`,
    ]);
  });

  it("rejects a subsection under the summary", () => {
    const body = CONFORMING.replace("## Why", "### Detail\nMore.\n\n## Why");
    assert.deepEqual(checkPrDescription({ body }), [
      `"### Detail" sits in "## What". Subsections belong in "## Media", "## Links" or Agent Notes.`,
    ]);
  });

  it("rejects an Agent Notes subsection outside the standard list", () => {
    const body = CONFORMING.replace("### Changes", "### Reused");
    assert.deepEqual(checkPrDescription({ body }), [
      `"### Reused" is not an Agent Notes subsection. Use one of: Changes, Root cause, Decisions, Tests, Evidence, Rollout, Follow-ups.`,
    ]);
  });

  it("rejects a ## heading inside Agent Notes", () => {
    const body = CONFORMING.replace("### Changes", "## Changes");
    assert.deepEqual(checkPrDescription({ body }), [
      `"## Changes" is inside Agent Notes; use a "###" subsection there.`,
    ]);
  });

  it("rejects Agent Notes placed above the summary", () => {
    const body = `<details>\n<summary>Agent Notes</summary>\n\n### Tests\nOk.\n</details>\n\n## What\nA.\n\n## Why\nB.\n\n## How\nC.\n\n## Media\nN/A: none.\n`;
    assert.deepEqual(checkPrDescription({ body }), [
      `The "Agent Notes" block must come after "## Media" (and "## Links"), below the summary.`,
    ]);
  });

  it("reads a details tag quoted in inline code as text", () => {
    const body = CONFORMING.replace(
      "renders children in a popover.",
      "renders children in a popover, like `<details><summary>Agent Notes</summary>`.",
    );
    assert.deepEqual(checkPrDescription({ body }), []);
  });

  it("ignores headings inside fenced code", () => {
    const body = CONFORMING.replace(
      "### Tests",
      "### Tests\n```\n## not a heading\n```",
    );
    assert.deepEqual(checkPrDescription({ body }), []);
  });
});

describe("countSentences", () => {
  it("counts terminated sentences, list items and paragraphs", () => {
    assert.equal(countSentences("One. Two! Three?"), 3);
    assert.equal(countSentences("- one\n- two"), 2);
    assert.equal(countSentences("One\n\nTwo"), 2);
  });

  it("does not end a sentence at code, links, versions or abbreviations", () => {
    assert.equal(
      countSentences(
        "Bumps `a.b()` to 1.2.3, e.g. see [the docs.](https://x.test/a.b) now.",
      ),
      1,
    );
  });
});

describe("check-pr-description CLI", () => {
  it("passes on a conforming --body-file and fails on an invalid one", () => {
    const dir = mkdtempSync(join(tmpdir(), "pr-desc-test-"));
    try {
      const okFile = join(dir, "ok.md");
      const badFile = join(dir, "bad.md");
      writeFileSync(okFile, CONFORMING, "utf8");
      writeFileSync(badFile, "## Summary\nOld heading.\n", "utf8");

      const ok = spawnSync(process.execPath, [CLI, "--body-file", okFile], {
        encoding: "utf8",
      });
      assert.equal(ok.status, 0, ok.stderr);

      const bad = spawnSync(
        process.execPath,
        [CLI, "--body-file", badFile, "--pr", "99"],
        { encoding: "utf8" },
      );
      assert.equal(bad.status, 1);
      assert.match(bad.stderr, /"## Summary" is now "## What"/);
      assert.match(bad.stderr, /gh pr edit 99 --attach/);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  });

  it("skips exempt bots, graphite-base branches, and non-PR events", () => {
    const dir = mkdtempSync(join(tmpdir(), "pr-desc-evt-"));
    try {
      const botEvt = join(dir, "bot.json");
      writeFileSync(
        botEvt,
        JSON.stringify({
          pull_request: {
            number: 12,
            body: "automated bump",
            user: { login: "dependabot[bot]" },
            head: { ref: "dependabot/nuget/foo" },
          },
        }),
      );
      const botRun = spawnSync(process.execPath, [CLI], {
        encoding: "utf8",
        env: {
          ...process.env,
          GITHUB_EVENT_NAME: "pull_request",
          GITHUB_EVENT_PATH: botEvt,
          AW_PR_DESCRIPTION_OFFLINE: "1",
        },
      });
      assert.equal(botRun.status, 0, botRun.stderr);
      assert.match(botRun.stdout, /skipping/);

      const graphiteEvt = join(dir, "graphite.json");
      writeFileSync(
        graphiteEvt,
        JSON.stringify({
          pull_request: {
            number: 13,
            body: "empty",
            user: { login: "jthorare" },
            head: { ref: "graphite-base/13" },
          },
        }),
      );
      const graphiteRun = spawnSync(process.execPath, [CLI], {
        encoding: "utf8",
        env: {
          ...process.env,
          GITHUB_EVENT_NAME: "pull_request",
          GITHUB_EVENT_PATH: graphiteEvt,
          AW_PR_DESCRIPTION_OFFLINE: "1",
        },
      });
      assert.equal(graphiteRun.status, 0, graphiteRun.stderr);
      assert.match(graphiteRun.stdout, /Graphite base branch/);

      const pushRun = spawnSync(process.execPath, [CLI], {
        encoding: "utf8",
        env: {
          ...process.env,
          GITHUB_EVENT_NAME: "push",
        },
      });
      assert.equal(pushRun.status, 0, pushRun.stderr);
      assert.match(pushRun.stdout, /no-op/);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  });
});

describe("the team line (docs/teams/protocol.md section 2)", () => {
  const MUST_START = `The description must start with "## What".`;
  const FOOTER =
    "\n🤖 Generated with [Claude Code](https://claude.com/claude-code)\n\nhttps://claude.ai/code/session_abc\n";
  const problems = (before) =>
    checkPrDescription({ body: before + CONFORMING + FOOTER });

  for (const before of [
    "Team: linux | news\n\n",
    "Team: mac | question | for work\n",
    "Team: work | goal  \n\n\n",
    "Team: linux | question | for mac, work\n\n",
    "Team: mac | news | for linux, work\n\n",
    "Team: linux | news\r\n\r\n",
  ]) {
    it(`allows ${JSON.stringify(before)} before ## What`, () => {
      assert.deepEqual(problems(before), []);
    });
  }

  for (const before of [
    "Team: linux | news\nTeam: linux | news\n\n",
    "Team: linux | news\nSome words.\n\n",
    "Some words.\nTeam: linux | news\n\n",
    "Team: ios | news\n\n",
    "Team: linux\n\n",
    "Team: linux | news and more words\n\n",
    "Team: linux | news | for nobody\n\n",
    "Team: linux | news | for mac,\n\n",
    "Team: linux | news | for mac, nobody\n\n",
    "Team: linux | news | extra\n\n",
    "  Team: linux | news\n\n",
  ]) {
    it(`rejects ${JSON.stringify(before)} before ## What`, () => {
      assert.deepEqual(problems(before), [MUST_START]);
    });
  }

  // docs/teams/news.sh reads only line 1, so a Team line further down wakes nobody.
  for (const before of [
    "\nTeam: linux | news\n\n",
    "\n\nTeam: work | goal\n\n",
    "<!-- a comment -->\nTeam: linux | news\n\n",
  ]) {
    it(`asks for line 1 for ${JSON.stringify(before)}`, () => {
      assert.deepEqual(problems(before), [
        `The "Team:" line must be the very first line of the description.`,
      ]);
    });
  }
});
