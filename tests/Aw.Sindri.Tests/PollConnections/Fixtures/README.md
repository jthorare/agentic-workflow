# PR event filters

Sindri validated and activated revision 2 of all three workflows. Each file records the edit applied to revision 1 with `sindri wf edit <slug> --base 1 --ops-file <slug>.ops.json`. The tests read these files offline.

| Workflow | Trigger node | Revision 2 |
| --- | --- | --- |
| event-pr-review-comment | comment | Validated and active |
| event-pr-conflict | conflict | Validated and active |
| event-pr-ci-failed | checks | Validated and active |

Each workflow keeps its existing checkout mapping to `agentic-workflow`. The filters admit PRs by `jthorare` in `jthorare/agentic-workflow` before placement. The checks trigger also requires a failure.
