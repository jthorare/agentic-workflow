# Skill proposer

A starter template. It takes the findings of a steering-miner run, the mistakes you corrected more than once. For each of the top 5 it drafts an edit to the toolkit skill that should stop that mistake.

Template name: `skill-proposer` (issue 3787, piece 4). This first version ends at a notification that lists the drafts. Saving and staging them as proposals comes with the proposal store.

## What it does

1. `start` (manual) takes the payload below, and `check` (code) stops the run when it has no `repo` or no `findings` list, naming what is missing. It hands on the first 5 findings.
2. `skills` (`skill_catalog`) lists every skill with its description.
3. `each` loops over those 5. The first ones are the top ranked, so a longer list is fine: the rest get no draft.
4. `match` (prompt) picks the skill whose instructions should change, or `none`.
5. `pick` (code) keeps the pick only when the list has that exact name. Anything else becomes `none`.
6. `has_skill` (condition) ends the item when there is no skill.
7. `draft` (`run_agent`) edits that skill's files on its own branch and checks them with the free eval modes.
8. `entry` (code) notes the skill, the agent's report, the branch and the commit. It marks the draft `ready` or `held` (see "When entry holds a draft").
9. `gather` (collect) ends the loop, and `summary` (code) writes one line per draft.
10. `tell` (notify) shows the drafts, how many findings had no skill and how many were past the top 5. Its count is the ready drafts only. Each held draft gets its own line that names what it lacks or leaks.

## The payload

The payload needs both fields. A run without `repo` fails at `check` before any model or agent is asked.

- `findings`: the `findings` of a steering-miner run's `rank` step, as `wf run-show` prints them.
- `repo`: the name of the toolkit checkout in your profile. The agent works in it.

## What the agent may do

- Change only files under `skills/<skill>/`.
- Keep the change general: no names of people, companies, repos or products, and no text quoted from a session.
- Run `scripts/skill-evals.sh --skills <skill>` with `--selftest`, `--lint-descriptions` or `--dry-run` only. Those cost nothing. A real eval run spends shared usage, so the agent never starts one.
- Try the cheapest fix first. In order: delete the instruction behind the mistake, add a type, a lint rule, a behavior test, then new skill text. When the mistake shows in files or output, prefer one shared deterministic check over more words.
- Commit on its own branch. It never pushes and never opens a pull request.

## When entry holds a draft

The agent's report must carry four more fields, each made up, never copied from a session:

| field | what it holds |
|---|---|
| `failing_example` | A case the old skill gets wrong. |
| `counterexample` | A case where the old behavior is right, so the change must not fire. |
| `owner` | Who keeps the change: a team or a skill, never a person. |
| `retire_when` | What would make the change unneeded. |

`entry` holds the draft when one of the four is missing (`missing` names it). It also holds the draft when any text field of the report carries any of these (`leaks` names the field and the kind). That covers `title`, `rationale`, `description`, `checks`, the four fields above and each entry of `files`:

- a local path (`/Users/`, `/home/`);
- a `transcript:` ref;
- an email address;
- a token (`ghp_`, `gho_`, `ghs_`, `github_pat_`, `sk-`).

A held draft stays on its branch and isn't counted as a proposal. Only a draft marked `ready` counts. The notification's line for a held draft names the skill, the reason and the branch, never the title, since the title may be the leak.

`ready` covers the agent's report only. `entry` never reads the commit, so a path written into the skill's files still comes back `ready`. Read the diff on the draft branch before you promote it.

## review-learning-v1

The same graph with one step first. `pin` (code) fails the run unless the payload holds all six of these as non-blank strings:

- `graphRevision`;
- `sourceWindow`;
- `classifier`;
- `targetSkillRevision`;
- `fixtureManifestDigest`;
- `evaluationPolicy`.

So you compare two runs only when both pin the same six values. It runs by hand only. A weekly scan is a follow-up.

The agent sees the mistake's label and its short generic phrase. It never sees the turns behind it: the turn refs stay in the payload.

## Run it by hand

1. Run `steering-miner` and read its `rank` step with `sindri wf run-show <run>`.
2. `sindri wf create skill-proposer --template skill-proposer`
3. `sindri wf activate skill-proposer`
4. `sindri wf run skill-proposer --payload '{"repo": "<toolkit repo>", "findings": [...]}'`
5. Each draft's branch is in the notification. Review it there.

## Limits

- Each draft is one agent session, up to 45 minutes. That is why only the top 5 findings get one.
- A draft whose agent fails stops the run.
