# Output contract

Every skill ends with a `## Result block` section that points here. The contract is what a caller (an eval, `bugFixOrchestrator`, another skill) can rely on when it runs a skill without reading the whole reply. It extends what a skill already prints (`rootCause`'s `aw-result` block, a lens's `verdict:` line, `## Next steps`) and never replaces it.

## The gate

Nothing below happens on a person's normal run. The Result block opens with this Bash line, and the skill runs it as written at the start of the run ([The opening](#the-opening)), not when it reaches the Result block:

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
```

Go by what it printed, not by what you expect. `AW_RESULT=0`: skip the rest of the Result block, write no result file and print no `aw-result` block (except where the skill's own section says it always prints one). `AW_RESULT=1`: do both.

The eval runner cannot pass `AW_*` variables into the agent's environment, so it rewrites the literal `${AW_RESULT:-0}` to `${AW_RESULT:-1}` in its staged copy of the skill. That is why the line must stay character for character as above; `scripts/check-skill-requires.sh` greps for it.

## The opening

The gate runs at the start of the run, not when the run reaches the Result block. A skill's last section is easy to never reach: a failed step, a FAIL verdict, a busy lock, a refusal or a question back to the person ends the run first, and a gate that never ran writes no file and prints no block (#2002: 7 of 9 misses). So every skill's opening, the text before its first `## ` heading, carries this line, next to its preamble or preflight:

```
Every run ends with the [Result block](#result-block), whatever the outcome: done, stopped, failed, refused or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.
```

A skill may word it its own way (`ui-evidence` and `verify-desktop` point at a Done checklist that ends with the Result block), but the line keeps the `(#result-block)` link and the words "gate now" and "opens with": `scripts/check-skill-requires.sh` looks for all three before the first `## ` heading. The reply order lives in the opening as well as here because the agent reads the skill, not this contract. Skills not swept yet are listed in `scripts/check-skill-requires.unswept`, and the list only shrinks.

Every exit is a finished run. Under `AW_RESULT=1`, a run that stops, fails or hands a question back still writes the result file and prints the block. Its `summary` says where it stopped and why, its `artifacts` lists what it did write (`[]` when nothing), and a skill key it could not fill gets the skill's own "not reached" value, or `null` when it has none. `skill`, `artifacts` and `summary` are never `null`.

## The result file

Under `AW_RESULT=1`, write one file:

```
$AW_DIR/results/<skill>-<timestamp>.json
```

- `$AW_DIR` is the per-repo output directory the preamble already resolved (`skills/_shared/repo-slug.sh` sets it; source it again in a new Bash call, shell state does not persist). Print it with `echo "$AW_DIR"` and put the absolute path in the Write call. The Result block's gate sources `repo-slug.sh` and prints `AW_DIR`; an empty `AW_DIR` under `AW_RESULT=1` means source `repo-slug.sh` again, never skip the file.
- Under an eval the file must land inside the workspace, the only place the Write tool can write and graders look. The eval runner (`scripts/skill-evals.sh`) does that in its staged copy of the toolkit: it rewrites `repo-slug.sh`'s `${AW_STATE_DIR:-$HOME/.agentic-workflow}` default to the workspace root's `.aw-state` (found by walking up from `$PWD` to the directory holding `.aw-eval/`, not `$PWD` itself, so a skill that `cd`s into a subdirectory writes to the same place), so `$AW_DIR` is `<workspace root>/.aw-state/<slug>`. Skills do nothing for this beyond using `$AW_DIR`, never a hand-built `~/.agentic-workflow/...` path.
- `<timestamp>` is `date +%Y%m%d-%H%M%S`.
- **Write it with the Write tool**, not a shell redirect. The Write tool creates the parent directories itself, so do not put a `mkdir -p ... &&` chain in front of it. Under an eval, a Bash write (`cat >`, `jq >`, a heredoc) lands in the workspace too. A grader with `target: {source: file, path: ...}` reads the file from disk after the run and sees it either way. A grader on the trace sees only the tool call, so a file check belongs on the file, not on a `"name":"Write"` pattern.
- Nothing is written outside `AW_RESULT=1`, so a person's runs leave nothing new behind.

Required keys:

| Key | Value |
|---|---|
| `skill` | the skill's name, as in its frontmatter |
| `artifacts` | absolute paths of every file the run produced or changed on purpose (reports, plans, mockups, state files); `[]` when nothing was written |
| `summary` | one line, what happened |
| `waiting` | only under `AW_RESULT_SKILL` ([Under Sindri](#under-sindri-aw_result_skill)): the one-line question the run is stopped on; absent otherwise |

Everything else is the skill's own. The skill's Result block names its extra keys; the keys a skill already has keep their meaning and spelling (`rootCause`'s `status` enum, a lens's `verdict`). No shared `status` enum is forced on skills that already have one. Skills that only talk (`judge`) use `artifacts: []`.

A lens or review skill adds `verdict`, copied from the last `verdict:` line of its report (or the verdict word the report prints, when the report has no such line).

## Under Sindri (`AW_RESULT_SKILL`)

A Sindri Step that runs a skill as a block sets `AW_RESULT=1`, `AW_RESULT_SKILL=<skill name>` and `AW_RESULT_FILE=<absolute path>`. Check them in the Result block's gate call, next to `AW_RESULT`:

```bash
echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
```

When `AW_RESULT_SKILL` equals the skill's own name, and only then (the five lens skills autoplan runs in the same session still write their default files):

- Write the result to `AW_RESULT_FILE` instead of `$AW_DIR/results/<skill>-<timestamp>.json`, with the Write tool. The file carries **the same keys** as the skill's `aw-result` block, `artifacts` and `summary` included; a file with fewer keys fails the block's outputs (SND-SKILL-004).
- A question goes back in the result, never in a picker: write `"waiting": "<the question, one line>"` with the rest of the result as it stands, print it, and end the turn. Never call AskUserQuestion; a pending picker is invisible to Sindri and the session looks busy forever.
- The owner may answer by typing into your terminal. After any answer, overwrite `AW_RESULT_FILE` before you end the turn: the final result without `waiting`, or the next question.
- `waiting` is a non-empty string or the key is absent. `null` and `""` mean no question. Never put a `waiting` value in `status` or `verdict`; those keep their own enums.

When `AW_RESULT_SKILL` is unset or names another skill, nothing changes. Any reader of a result (an eval grader, a skill reading another's file) treats one that carries `waiting` as not finished.

### `report`: ending without a pull request

A step whose `run_skill` node sets `reportVersion: 1` also reads a `report` object. Older graphs ignore it. Write it only under `AW_RESULT_SKILL`, and only when the run ends with no pull request:

| `report.kind` | Use it when | Also required | What Sindri does |
|---|---|---|---|
| `done` | the work is finished and needs no code (expected behavior, already fixed) | | finishes the step, runs nothing after it, leaves the card for the owner |
| `waiting` | the owner has to decide something | `question` | asks the owner |
| `blocked` | something outside the run has to change first | `nextAction` | asks the owner |
| `ready_local` | a change is committed locally and not published | `branch`, `commit` (full sha) | asks the owner |

`report.summary` is always required, and each text field is at most 1 KiB. Leave `pr` and `prs` empty: a result with both a pull request and a report is refused. `done` names no `branch` or `commit` and lists no `failedChecks` or `remainingWork`.

```json
{"skill":"bugFixOrchestrator","artifacts":["/abs/resolution.md"],"summary":"Expected behavior. Follow-up filed.","status":"unresolved","report":{"kind":"done","summary":"Expected behavior. Follow-up filed."}}
```

## The reply

Under `AW_RESULT=1`, the reply carries the same JSON as one fenced block tagged `aw-result`:

````
```aw-result
{ "skill": "<name>", "artifacts": ["/abs/path"], "summary": "one line", ... }
```
````

- A skill that already prints its JSON in every reply (today `rootCause`) keeps printing it always, as an `aw-result` block with `skill`, `artifacts` and `summary` added to its existing keys. It moves to the top of the final reply like every other block; callers pick it by `skill`, never by position (`bugFixOrchestrator` reads `handoff_path` from it).
- Every other skill prints the block only when the gate printed `AW_RESULT=1`.
- The block is the result file's JSON copied unchanged: the same keys and the same absolute paths, never retyped from memory. A retyped block drops keys or shortens paths to file names (#2009: autoplan's block lost `artifacts` and `feature_dir`, or listed bare file names, in 3 of 6 runs). Each skill's Result block shows the literal shape to copy.
- Order: write the result file, and every other file the run writes, first. The final reply, the message after the last tool call, **opens** with the `aw-result` block, then the prose, then `## Next steps`. The block comes first because it was just written: the agent that saves the file and then writes the prose reply tends to report the file ("I also saved the result file at ...") and leave the block out (#2002). The result file never stands in for the block, and a reply that names the file without the block is unfinished. Callers and graders read only that final reply, so a block printed before a later tool call (a Write, a chained skill) is lost. A skill that chains another (canary to syncDocs, shipRelease to landAndDeploy) opens that reply with two or more blocks: the chained skill's first, the calling skill's last. A caller picks the block whose `skill` is the skill it ran, never by position. A lens's `verdict:` stays the last line of its report file.
