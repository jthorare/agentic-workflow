# Toolkit maintenance

A starter template. It takes an inventory of toolkit targets (skills, scripts, hooks or docs) and proposes deleting at most one of them per run. It picks only a target that nothing could still depend on, where a deterministic check covers the same cases.

Template name: `toolkit-maintenance-v1` (issue 5222, plan position 12). It runs by hand only.

## What it does

1. `start` (manual) takes the payload below.
2. `pin` (code) fails the run unless the payload pins all six run facts. The step is the same one `review-learning-v1` uses (see [the skill proposer](skill-proposer.md)).
3. `inventory` (code) holds every candidate with a reason, and picks the first one that is clear. The other clear ones wait for a later run.
4. `has_pick` (condition) ends at `tell_none` when no candidate is clear.
5. `draft` (`run_agent`) deletes the pick on its own branch and checks the change with the free eval modes only.
6. `entry` (code) marks the draft `ready` or `held`, the same way the skill proposer does.
7. `tell` (notify) shows the pick, the held candidates and the branch.

## The payload

- The six pins: `graphRevision`, `sourceWindow`, `classifier`, `targetSkillRevision`, `fixtureManifestDigest`, `evaluationPolicy`.
- `repo`: the name of the toolkit checkout in your profile. The agent works in it.
- `candidates`: one object per target, with these fields:

| field | clear when |
|---|---|
| `path` | Not blank. |
| `callers` | Exactly 0 static callers. |
| `packLinks` | An empty list. A pack that links the target, such as `design`, may still load it. |
| `dynamicRefs` | An empty list. A dynamic reference, such as a hook that builds a script name, may still reach it. |
| `usageRuns` | Exactly 0 recorded runs. |
| `coveredBy` | The deterministic check that covers the same cases. |

A missing or unreadable field holds the candidate: unknown usage never proves dead code. Each held line names every reason, such as `pack: design` or `usage unknown`.

## Rolling a deletion out

A merged deletion goes through a canary. `Rollout` in `src/Sindri/Aw.Sindri.Core/Evolve/Rollout.cs` holds the rules. A versioned `RetirementManifest` records each step, apart from the proposal's own state:

1. The owner approves the canary on one opted-in repo. Nothing rolls out without that approval.
2. A safety violation pauses it at once and restores the pinned revision.
3. At 30 eligible runs, a correction rate worse than the pinned revision's reverts it. The pinned graph and every regression fixture stay. A rate no worse adopts it.
4. After 30 days with fewer than 30 eligible runs, or with no baseline to compare, the owner reviews it. Nothing claims an improvement.

No writer stores the manifest yet. That comes with a later plan position.
