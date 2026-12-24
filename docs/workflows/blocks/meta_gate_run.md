# `meta_gate_run`

Hands a pull request's local gate to the aw-meta team that gates the repo (`/meta`, D12). `check` runs `aw-meta merge-check <pr>`, `gate` runs `aw-meta gate-run <pr>` (it reruns flaky tests itself) and `merge` runs `aw-meta merge-run <pr>`. A repo that no team gates leaves by `no_team`, so the workflow goes on with the repo's usual GitHub checks.

| Config | Type | Meaning |
|---|---|---|
| `repo` | text | The profile repo's name. The step finds the team whose aw-meta config names that repo's folder. |
| `pr` | number | The pull request number, such as `42` or `"{{trigger.payload.pr}}"` (a reference that resolves to `"#42"` is accepted at run time). |
| `action` | text | `check`, `gate` or `merge`, written as a literal word. A reference is refused: a start must see a merge before it runs. |
| `team` | text, optional | The team to use when several teams gate the repo. Leave it out when one team does. |

| Output | Type | Meaning |
|---|---|---|
| `outcome` | string | `passed`, `failed` or `no_team`. It is also the branch the step leaves by. |
| `team` | string, optional | The team that answered. Missing for `no_team`. |
| `detail` | string | One line: what aw-meta decided, or why no team answered. |
| `checks` | array | One `{name, ok, detail}` per merge check, or per gate step with its log file as `detail`. |
| `sha` | string, optional | The commit main moved to after a merge. Missing otherwise. |

- `passed`: the merge checks hold, the gate passed, or the pull request merged or joined GitHub's merge queue.
- `failed`: a check failed, the gate was red or conflicted, or aw-meta refused the merge. A red gate is a branch, not a failed step.
- `no_team`: no team's config names the repo's folder, or aw-meta is not installed. Connect it to the step that runs the usual checks.
- The step fails when aw-meta can't answer: the repo is not in the profile, several teams gate it and `team` is not set, aw-meta exits 2 (the step names its `AW-META-` code), it runs too long, or its JSON can't be read.
- aw-meta runs without a shell, in the repo's folder, with `--team` and without the lane variables `AW_META_TEAM` and `AW_META_LANE`. The program is `AW_SINDRI_AW_META` when that is an absolute path, else `aw-meta` on the PATH.
- A gate may run 55 minutes, a merge 10 and a check 2. A gate that needs longer fails the step.
- Only you start a revision that is not active when it has a `merge` step. An active revision is one you activated, so its triggers and sessions may run it.
- A test run runs `check` for real. It records `gate` and `merge` as "would have" lines and leaves by `passed`.

```json
{
  "version": 1, "name": "Gate a pull request",
  "nodes": [
    { "id": "start", "type": "manual", "config": {} },
    { "id": "gate", "type": "meta_gate_run", "config": { "repo": "web", "pr": "{{trigger.payload.pr}}", "action": "gate" } },
    { "id": "green", "type": "notify", "config": { "title": "#{{trigger.payload.pr}}: {{gate.detail}}" } },
    { "id": "red", "type": "notify", "config": { "title": "#{{trigger.payload.pr}} is red: {{gate.detail}}" } }
  ],
  "edges": [
    { "from": "start", "to": "gate" },
    { "from": "gate", "output": "passed", "to": "green" },
    { "from": "gate", "output": "failed", "to": "red" }
  ]
}
```
