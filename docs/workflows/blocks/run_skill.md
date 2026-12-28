# `run_skill`

Runs one skill block (a `skills/<name>/block.yaml` Sindri loaded) as an agent session in a repo, and goes on by the outcome the skill's result names. The session's first prompt is the skill's invocation alone (`/review 42` for Claude Code and Antigravity, `$review 42` for Codex), as a recipe's skill Step gets it.

| Config | Type | Meaning |
|---|---|---|
| `skill` | text | The block id, kebab-case (`office-hours`, not `officeHours`). `sindri skills` lists the loaded ones. A reference is refused: the outcome edges are checked against this block. |
| `repo` | text | The repo name in the profile. The session works in its own worktree of it. |
| `inputs` | object, optional | One text per block input, keyed by input name. A required input must be set; an input with fixed values takes one of them. A value may read upstream outputs (`{{trigger.payload.number}}`). |
| `timeout` | text | Required. How long the session may run before the node fails: `30m`, `2h`, `1d`, at most `48h`. A literal: a reference is refused. |
| `agent` | text, optional | `claude-code`, `codex`, `antigravity` or `agy` (alias for `antigravity`). Default: the first of Antigravity, Claude Code, Codex that can start here and that the profile's `workflow.agent.use` allows. |
| `connections` | list, optional | The connections the session may use, as for `run_agent`. |
| `reportVersion` | number, optional | `1` reads the result's `report` object, for a run that ends with no pull request. |

| Output | Type | Meaning |
|---|---|---|
| each block output | string or null | The value the result file gave, keyed by the output's name in `block.yaml` (`{{review.findings}}`). Promised on the success outcome only. A block output wins over a standard field of the same name. |
| `outcome` | string | The outcome the block's map named (`pass`, `needsChanges`). |
| `status`, `branch`, `commit`, `sessionId`, `usage` | | As for `run_agent`. |

**Branches.** The node leaves by `out` whatever the outcome, and by the outcome's name. An edge `"output": "pass"` runs only when the skill said pass. An edge on a name the block doesn't map is `GRAPH-EDGE-002`.

**The result.** At each turn end the session settles (30 s, no tool running), and the engine reads the skill's result file (`$AW_RESULT_FILE`). A finished result ends the node with its outcome and outputs. A result whose verdict the block doesn't map, or a missing or bad output, fails the node with `SND-SKILL-003` or `SND-SKILL-004`. A question, or a turn that ends with no result, records `launch.owner-waiting` (its text redacted) and the session waits for you; the idle sweep leaves it alone and the node's `timeout` still ends it. A session that ends with no finished result fails the node.

**No pull request.** With `reportVersion: 1`, a `done` report ends the node with outcome `no_code` and takes no branch, so nothing after it runs; a board card stays where it is. `waiting`, `blocked` and `ready_local` reports are owner questions that carry the reason. A session that ends after asking fails `waiting: <question>`.

**Inputs from outside.** A text input that reads a reference is fenced as untrusted and handed over only as `<run dir>/<key>.json`: the seed names the file, never the text. A path input that reads a reference must be one absolute path with no control character.

**Pushes.** A session gets the GitHub hosts, `git push`/`gh pr`/`gh issue` permissions, and the push credential (`agent-app` or `profile-token` per `sandbox.credentials.github`) only when the skill block declares `pushes: true`, the owner sets `sandbox.repos.<repo>.allowPush: true` in the profile, and the run is not a trial or test run. Pushes are confined by the sandbox pre-push hook to the run's `wf/<slug>/<short run>/*` branch and scanned by `sindri scrub --pushed`.

**Token budget.** The session's tokens count toward the run's token budget, as a `run_agent` session's do. A `run_skill` node that would start once the run has used its budget fails with `SND-GRAPH-135` and starts no session ([token budget](../spec.md#token-budget)).

**Test runs.** `sindri wf test` starts no session unless `--with-agents`: the node hands on `(test) <output>` for each block output, takes `out` and the success outcome, and says `would have: run skill <id> in <repo> with <inputs>`.

**Checking.** `sindri wf validate <file> --skills <dir>` checks `run_skill` nodes against that skills folder; without `--skills` the folder is `AW_SINDRI_SKILLS_DIR` or the toolkit's `skills/`.

```json
{
  "version": 1, "name": "Review PRs", "concurrency": "unlimited",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "review", "type": "run_skill", "config": { "skill": "review", "repo": "web", "inputs": { "pr": "{{trigger.payload.number}}" }, "timeout": "2h" } },
    { "id": "tell", "type": "notify", "config": { "title": "Review says {{review.outcome}}" } }
  ],
  "edges": [ { "from": "start", "to": "review" }, { "from": "review", "to": "tell", "output": "needsChanges" } ]
}
```
