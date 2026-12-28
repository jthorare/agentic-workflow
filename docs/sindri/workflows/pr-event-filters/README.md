# PR event filters

Each JSON file contains the operations applied with Sindri's `workflow_apply_ops` to revision 1. Sindri validated each resulting revision and activated revision 2. Reading back all three workflows confirmed the active filters. The regression tests read these same files offline.

| Workflow | Trigger node | Revision 2 |
| --- | --- | --- |
| event-pr-review-comment | comment | Validated and active |
| event-pr-conflict | conflict | Validated and active |
| event-pr-ci-failed | checks | Active, but its filter never matched (#5974) |

Each workflow keeps its existing checkout mapping to `agentic-workflow`. The filters admit PRs by `jthorare` in `jthorare/agentic-workflow` before placement.

The checks trigger also requires `conclusion == "red"`. A `github.pr.checks` event says `red` or `green` for the whole head. GitHub's own words for one check run, such as `failure`, never appear in it.
Revision 2 of `event-pr-ci-failed` asked for `failure`.

The file for `event-pr-ci-failed` also adds a [`board_card_wake`](../../../workflows/blocks/board_card_wake.md) step between the trigger and the fix (#5979).
A red pull request then wakes the agent of its card. A new agent starts only when the card has none, and a pull request without a card starts nobody.
Apply the file with `--base 2`, and only with a Sindri build that has the step.

The file for `event-pr-conflict` adds the same step, with `event: conflict`, between the trigger and the fix (#6003). Apply it with `--base 2` too, and only with a build that has the setting.

The file for `event-pr-review-comment` also lets only the owner's own comments start a run (`commenter`), because the repository is public.
It adds the same step with `event: comment` and removes the step that started an agent to answer: a comment only wakes the card's own agent. Apply it with `--base` set to the current revision, and only with a build that has the setting.

The comment trigger also skips a pull request that was closed or merged when the poll read the comment (`prState`, #5825).
That clause is in the file but not yet live: once this build is installed, apply it with `--base` set to the current revision.

`event-pr-conflict-limit.ops.json` lets two conflict runs work at once and queues the rest (#6050). It is not applied yet. It needs a build that reads `maxRuns`. Once that build is installed, apply it with `--base` set to the current revision.

## Equivalent CLI commands

Use these commands only for a copy still at revision 1. Run them from this directory, setting `slug` to the workflow name from the table. Check validation before activation.

```sh
slug=event-pr-review-comment
sindri wf edit "$slug" --base 1 --ops-file "$slug.ops.json" &&
  sindri wf validate --slug "$slug" --revision 2 &&
  sindri wf activate "$slug" --revision 2 &&
  sindri wf show "$slug" --json
```
