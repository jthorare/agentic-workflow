<!--
The reviewer reads What, Why and How first: 3-4 sentences in total, plain language,
no Linear links or issue keys (those go under Links). Everything else goes in the
collapsed Agent Notes block. CI checks this layout: scripts/ci/pr-description.mjs
A team's PR starts with one line, as its very first line, above this comment:
Team: <linux|mac|work> | <kind>, with an optional | for <team>[, <team>]
(docs/teams/protocol.md section 2). Nothing else goes above What.
-->

## What

<!-- What changed, as the user or the system sees it. -->

## Why

<!-- The problem or request behind it. -->

## How

<!-- The approach, in one sentence. -->

## Media

<!--
A diagram that explains the change, made by running /attach-diagram-to-pr once the PR
exists. Skip it for docs-only, trivial and dependency-bump PRs.

A visible change: before and after, same viewport and same data, or a short video, beside the diagram.

| Before | After |
| --- | --- |
| ![Before: <state>](<url>) | ![After: <state>](<url>) |

Nothing to show and no diagram: one line, N/A: <why there is nothing visible to record>.
-->

## Links

<!-- One per line: Fixes #123, Fixes FRN-123, Part of #456, Depends on #789, Follow-up: #101. Delete this section if there are none. -->

<details>
<summary>Agent Notes</summary>

<!--
Optional. Use only these ### subsections, in this order, and drop the empty ones:
Changes, Root cause, Decisions, Tests, Evidence, Rollout, Follow-ups.
-->

### Changes

### Tests

</details>
