# Sindri skill blocks — `block.yaml`, the result file and how a skill finishes

A repo skill becomes a **block** in Sindri when it has a `skills/<name>/block.yaml` beside its `SKILL.md`. Recipes then
use it as a Step, `step.skill.<id>`, and the session that runs it ends when the skill writes its result file. This page
is the author guide. The design and its reasons are in `docs/superpowers/specs/2026-11-05-sindri-skill-flows-design.md`
(§3); where this page summarizes, the spec wins. Release 1a ships three blocks, the bug chain: `bugFixOrchestrator`,
`review` and `addressReview`.

## The manifest

```yaml
# skills/review/block.yaml
schema: 1
blocks:
  - id: review                   # kebab-case, written out, unique across all manifests
    sentence: Reviews a pull request with domain reviewers and says pass or needs changes.
    inputs:  { pr: { type: text, label: Pull request (number or link), required: true } }
    args: ["{pr}"]               # joined with single spaces; { flag: --mode, input: mode } drops itself when mode is empty
    outputs: { findings: { type: path, from: review_file } }
    outcomes:
      from: verdict              # a key of the result; with no `from` the only outcome is `success`
      map: { PASS: pass, NEEDS_CHANGES: needsChanges }
      success: pass
    pushes: false                # true = a request for the repo's agent-app push grant, shown in the approval preview
    maxDuration: 2h              # m, h or d; the recipe state's timeout must be at least this (RCP-SKILL-001)
```

- **Inputs** are `text` or `path` (an absolute path the session can read). `values:` on a `text` input is a non-empty list
  of strings and makes the form a pick list.
- **Quote a label that has a comma.** A flow-map entry (`{ ... }`) splits at every comma, so
  `label: The bug (a Linear id, a link or the report)` turns into extra keys. Write `label: "The bug (a Linear id, a link or the report)"`.
- **Outputs** read the result JSON: a top-level key (`feature_dir`, `review_file`, `pr`) or one artifact by file name,
  `artifacts[resolution.md]` (the one path in `artifacts` that ends in `/resolution.md`). A path output must be absolute,
  exist and hold no newline. It must have no `..` step, and its real path (every symlink resolved) must lie in the launch's worktree, its run
  folder, `AW_DIR` or `<state>/bugfix/<slug>` (the four places a skill writes); a box with no sandbox checks none.
- **Fact keys** are derived, `fact:<block id in camelCase><Output capitalised>`: `fact:reviewFindings`,
  `fact:bugFixOrchestratorPr`. They must be unique across all manifests and at most 64 characters.
- **`pushes: true`** pins the skill folder's hash: editing any file in it needs a re-approval before the run finishes
  that block.

## The `aw-result` block

The SKILL.md's `## Result block` section holds exactly one fenced ` ```aw-result ` block: a JSON example of the result the
skill writes. Its top-level keys are the names an output's `from` (and `outcomes.from`) may use, and the file names in its
`artifacts` list are the names `artifacts[<name>]` may use. The example's `skill` is the skill's own name.

The skill writes the **same keys** to the result file as it prints in the block (a run that dropped `artifacts`, `summary`
or `branch` failed its outputs in the S-0 trial, SND-SKILL-004).

## Checking a manifest

`node scripts/check-skill-blocks.mjs` (and `bash scripts/tests/check-skill-blocks.test.sh`) checks every manifest:
schema (`schemas/skill-block.schema.json`), unique ids, every `{name}` slot and flag input in `args` is a declared input
and every required input appears, `success` is a mapped outcome, `values` sit on a `text` input, every output's `from`
names a key or artifact file of the `aw-result` example, and derived fact keys are unique and short enough.
`scripts/check-skill-requires.sh` also requires `AW_RESULT_FILE` and `waiting` in the Result block of every skill that has
a `block.yaml`. Exit 0 ok, 1 findings (one `file: reason` each), 2 when Ajv or `yaml` is missing (`npm ci --prefix scripts`).

## The author loop

1. Edit `skills/<name>/block.yaml` (and the Result block).
2. `node scripts/check-skill-blocks.mjs`.
3. Run `sindri skills` to see the block loaded (or the reason it did not). Serve reads a changed `block.yaml` or `SKILL.md` at
   its next use, with no restart. A manifest that stops loading, or is missing while its skill's folder stays,
   keeps the last block it made, and `sindri skills` and `sindri doctor` give the reason. Removing the skill's folder drops
   the block. A run in flight keeps the manifest it started with.
4. Repeat 1-3 until it's right.

`sindri skills [--json]` lists the loaded blocks, the path each came from and the reason for any that didn't load. The
skills folder is, in order: `--skills <dir>` on the in-process verbs, `AW_SINDRI_SKILLS_DIR`, the checkout's `skills/`
inside an agentic-workflow checkout, else `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills`.

## The session and the result file

Sindri launches the skill in an agent Step with `AW_RESULT=1`, `AW_RESULT_SKILL=<skill name>`, `AW_RESULT_FILE=<run dir>/.sindri-out/result-<launch>.json`
(a new name per launch) and `AW_DIR` set to the repo's state folder. The seed is only the skill's invocation in the target
agent's form (`/review 412` for Claude Code, the `$review` form for Codex). In a chain run the slash form stays; a trial
uses the path form above.

In the skill: when `AW_RESULT_SKILL` equals its own name it writes the result to `AW_RESULT_FILE` instead of
`$AW_DIR/results/<skill>-<ts>.json`, and a question goes in `"waiting": "<one line>"` (a non-empty string; `null` and `""`
mean no question), printed, turn ended, never AskUserQuestion. Unset, nothing changes
(`skills/_shared/output-contract.md`, "Under Sindri").

Sindri reads the file at each turn end, inside the Step's own watch. `waiting` is checked before the outcome map, so a
skill that also wrote an unmapped `status` is still a waiting row.

| What it finds | What happens | Code |
|---|---|---|
| No `waiting`, `skill` matching, verdict mapped, every output present | Completes: outputs to facts, verdict to outcome, each path output's sha256 on the run; the step's `workflow.transition` row carries the result file's own sha256 as `resultSha256` (next to `agent` and `model`) | - |
| `waiting` (a non-empty string) | Waiting on you; the row shows the question | - |
| No file, or one written before this launch started | Waiting on you: "stopped without a result" | - |
| The file is older than the last prompt (`UserPromptSubmit`) | Working, no row: a background subagent's notice is not a new turn needing you. The settle rule: a turn end counts after the marker has stood about 30 s with no tool running | - |
| Not valid JSON | Waiting on you, with the parse error on the row | SND-SKILL-001 |
| `skill` names another skill | Waiting on you, "the result came from <other>" | SND-SKILL-002 |
| A verdict missing from the map | `step.failed` | SND-SKILL-003 |
| A mapped output missing, or a path output that is relative, outside the launch's folders, missing on disk or holds a newline | `step.failed` | SND-SKILL-004 |
| (before launch) `requires.yaml` names a bin, MCP server, skill or agent the agent home lacks | `step.failed` before any session starts, naming each | SND-SKILL-005 |
| (at the start) a `pr` input that is not a PR number or a link to one | `step.failed` before launch | SND-SKILL-006 |
| (before launch) a link or `owner/repo#n` names a repository that isn't the checkout's `origin`, or `origin` can't be read | `step.failed` before any forge lookup or fetch, naming the PR's repository. A bare number is scoped to the checkout's `origin` | SND-SKILL-006 |
| (before launch) `git fetch` of the PR head fails | `step.failed`; the advice differs for a missing ref, denied access, "repository not found" and an unreachable origin | SND-SKILL-008 |
| (before launch) the node's `repo` isn't in the profile | `step.failed`: add the repo to the profile | SND-LAUNCH-004 |
| (before launch) the agent home's SKILL.md differs by sha from the loaded one's | `step.failed` before launch; fix: re-run `setup.sh`, or point `AW_SINDRI_SKILLS_DIR` at the folder the agent home links. A toolkit checkout that is behind fails every run until it is updated, on purpose | SND-SKILL-007 |

## Skill blocks in workflow graphs

A workflow graph runs a skill block with a [`run_skill`](../workflows/blocks/run_skill.md) node (#4915): the same seed, input files, turn markers and result read as a recipe's skill Step, with outcome edges. `sindri wf validate --skills <dir>` checks its nodes against a skills folder. See `docs/csharp/sindri-graph.md` "The `run_skill` block".

### An address-review node waits for its fix to reach the PR

A finished session is not a push. After a successful `address-review` session that was allowed to push, the node reads
`refs/pull/N/head` on the checkout's origin, the ref the next review fetches. The fix is there when that head is the fix
commit, descends from it, or already has its change (`git merge-tree`: a rebase, squash or force-push). Trial and test
launches, and repos that forbid pushes, are not checked.

- Not there yet: the node is `waiting-on-you` for up to 30 minutes, reading every 15 s, and names the commit, the work
  branch, the PR and the head it saw. After 30 minutes it fails with `unpublished`.
- No commit while the PR head is unchanged: the node succeeds with outcome `noChange` and leaves only by that edge, so
  the default edge does not review the same head again.
- PR merged or closed without the fix: the node succeeds with outcome `prClosed` and no edge follows.

## Where the bug chain runs

- **Branches.** The sandbox only lets a Step write `refs/heads/sindri/<instance>/<run>/`. `bugFixOrchestrator` names its fix
  and candidate branches under `${AW_SINDRI_BRANCH%/work}`, runs one implementer at a time in the Step's own worktree (no
  `git worktree add`, `git fetch` or `git branch -D`: the sandbox refuses them), pushes the winner as `$AW_SINDRI_BRANCH`,
  opens a **draft** PR only when `status` is `resolved`, and ends with `git checkout --detach` so the next Step's worktree
  can take the branch. `addressReview` works detached at that branch tip and pushes `HEAD:refs/heads/$AW_SINDRI_BRANCH`.
- **The PR fetch.** `review` is `pushes: false`, so its Step has no GitHub network. The host fetches the PR into a local
  ref before the launch and sets `AW_SINDRI_PR_REF`; `review` (and `addressReview`) read the PR from that ref, diffing it
  against the merge base with the default branch, and make no `gh` call. `review` never posts: `/postReview` stays yours.
- **`AW_DIR`.** The host computes the repo's slug and sets `AW_DIR`; `skills/_shared/repo-slug.sh` keeps a preset value
  only when `AW_RESULT_SKILL` is set (a skill Step), and recomputes it anywhere else.
  `bugfix-state` keeps its own folder, `$AW_STATE_DIR/bugfix/<slug>/`, which the sandbox binds read-write.
- **Turn hooks.** The "turn ended" marker comes from the Stop, UserPromptSubmit and PreToolUse hooks. Claude Code gets them
  from the Step's policy file. For a Codex Step the launcher writes them (plus PostToolUse) to the worktree's
  `.codex/hooks.json`, git-excluded, and starts Codex with `--dangerously-bypass-hook-trust`; a repo that has its own
  `.codex/hooks.json` refuses the launch. The next Codex Step rewrites a file that Sindri wrote, also one from an older version.

## A session's question

A `run_skill` node's session that ends a turn with `"waiting": "<question>"` asks the owner the way an `ask_owner` node
does: a `workflow.question` event, so the run page, Needs you, Home and `sindri answer <run>/<node>` show it. The answer
is typed into the session, not sent to the workflow. A session may ask again after an answer. The inbox triage never
answers these.

Every line Sindri types into such a session, the answer or a card reply, ends by naming the session's result file and telling the agent to overwrite it with the final result, without a `waiting` key. Sindri reads that file at the next turn end.
You can also type the answer into the terminal. The session's prompt hook then tells the agent the same thing, and the question closes about 15 seconds after your prompt. Only your own prompt closes it: a background task's notice, or a message from another session, starts a turn and leaves the question open. The hook marks your prompts in `<id>.owner-prompted` and every prompt in `<id>.prompted`.
The same result file never asks twice. A send Sindri cannot confirm counts as sent, so it is never typed again.

## Known gaps

- A recipe skill Step that is `waiting` on you is still ended by the 120 s idle sweep like any idle Step; a `run_skill` node's session is not (it marks its launch `<id>.owner-waiting`, #4915).
- The PR fetch's local branch `sindri/<instance>/<run>/pr` is never deleted.
- `providers/install-skills.sh` links only the toolkit's own skills into a separate login's home, not the external packs
  (impeccable, emil-design-eng, taste-skill, tdd-artifact), so a skill whose `requires.yaml` names one fails SND-SKILL-005 there.
- The seed fills every `{input}` slot of a text item in turn, so an input whose value itself contains `{other}` gets that
  slot filled too.
- `POST /sindri/skills/{id}/runs` has no API golden yet.
- The Codex `.codex/hooks.json` and its `info/exclude` line stay in the worktree after the run (the next Codex Step rewrites
  the same file).
- A launch with sandboxing off skips SND-SKILL-005 and SND-SKILL-007 and gets no `AW_DIR` from the host.

## Evals

`scripts/skill-evals.sh` sets `AW_RESULT_SKILL` and `AW_RESULT_FILE` in its staged copy from `.aw-eval/result-skill` and
`.aw-eval/result-file`, which only a Sindri case's `fixture.sh` writes. Each block has two cases under
`evals/<skill>/behaviour/`: `<skill>-sindri-done` (the file carries the same keys as the block; check the keys, not just
that a file exists) and `<skill>-sindri-waiting` (a non-empty `waiting`, no AskUserQuestion).
