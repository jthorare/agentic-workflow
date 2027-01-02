# From a board card to a locally reviewed change

These three starters run on demand. Each needs a stored card on a board scoped to one GitHub repository. A PR-only radar row has no stored card ID. An installation without a card writer can validate the templates and exercise the projection tests. It cannot start from a radar row. Never insert a card directly into SQLite.

| Template | When to run | Result |
|---|---|---|
| `board-project-stage` | Start a project or continue after accepting the last deliverable. | One local report for scope, technical design, system design, ticket breakdown or integrated QA. |
| `board-plan-build` | Plan a tracker issue with a versioned brief. | Three committee reviews of the plan, then a question in Needs-you. Build starts a local implementation and independent review. Revise re-runs the plan step with your note and asks again. Stop ends the run. A timeout sends a note and ends the run. |
| `board-pr-follow-up` | Bring a failed check, conflict, queue ejection, written review or merged PR to the bound card. | A local diagnosis or a candidate regression test. An ignored event stops before the agent. |

## Bind a revision

Create each starter once per checkout. This example assumes a fresh slug. Replace the two sample values with the board’s exact GitHub slug and its matching profile name. Check the checkout remote first. The saved revision selects the checkout. A run payload cannot override it.

```bash
sindri wf create app-plan --template board-plan-build
sindri wf show app-plan --revision latest --json |
  jq '.spec | (.nodes[] | select(.id=="route").config.code) |=
      (gsub("REPLACE_OWNER/REPLACE_REPO";"example/app") | gsub("REPLACE_PROFILE";"app"))' > app-plan.json
sindri wf validate app-plan.json
sindri wf edit app-plan --base 1 --file app-plan.json
sindri wf validate --slug app-plan --revision 2
sindri wf activate app-plan --revision 2
```

Review the saved prompt, repository mapping and agent settings before activation. The owner activates each revision. The default placeholders refuse execution. The profile must support sandboxed agents and worktrees. Real runs spend agent usage. Use `wf test` without agent or model flags to check routing on a build containing the dry-run fix.

## What a run says about its end

A `board-plan-build` run that succeeds records an [outcome](block-run_outcome.md). It is `done` after a build and its review, and its text says whether the card has a proof of that commit. It is `stopped` after a stop, a plan the committee did not pass, a revision request, an unanswered plan, or a build or review that reports it is blocked. It is `nothing` when the card needs no build. The status stays `succeeded`, so read the outcome to know whether anything was built.

## The flagship committee

After the plan step, `board-plan-build` has the plan reviewed by three agents: `claude-code`, `codex` and `antigravity`. Each one works alone and read-only, in its own worktree. Sindri asks you about the plan only when all three pass it.

- **You need all three agents.** Each one must be installed and signed in on the computer that runs the workflow. Nothing skips a missing one.
- **The model.** A reviewer runs on the profile's `workflow.agent.pin` for its agent while `workflow.agent.pick` is `on`. Without a pin it runs on a model of the strong tier. That tier can hold more than the flagship. For Antigravity it can hold a Claude model, so pin it to have three model families. A pin counts for every step of that agent, not only for the committee:

  ```yaml
  workflow:
    agent:
      pick: on
      pin:
        claude-code: opus
        codex: gpt-6.3-astra
        antigravity: gemini-4-neon-high
  ```
- **A CRITICAL or HIGH finding, a verdict other than PASS, or an incomplete review.** The run stops before your question. A note says who found what, and the outcome is `stopped`. Change the brief, then start a new plan run.
- **A dropout.** A review step that fails, for example with no usage left or after its hour, fails the run. The error names the step and the reason. Re-run from that step: the reviews that are done stay.
- **A replaced agent.** When an agent runs out of usage, Sindri can continue its step on another agent. Each review names the program that wrote it, so the plan stops with `codex dropped out: claude-code reviewed in its place`. The name is what the agent reports about itself.
- **The time.** The three steps don't depend on each other, but a run works on one step at a time. So they run one after another, at most an hour each.

## Give the workflow a card

Use the stored card ID and current numeric version. Copy the original acceptance criteria into `spec` and identify the source version in `revision`. Include accepted amendments and their sources. These are caller-supplied records. Verify their provenance yourself. Add `scopeDigest`, the frozen brief's effective digest from the scoping packet's `scope.json` (`sha256:` and 64 hex digits). A project or plan run without it stops. Every agent, the plan question and the report name it, and an agent stops when the work needs a requirement outside it. The workflow does not fetch a Linear project or certify that its content is original.

```bash
sindri wf run app-plan --payload '{"cardId":"crd-1","version":2,"revision":"brief-v3","scopeDigest":"sha256:<64 hex>","spec":"A stale tab must never erase an unrelated field saved in another tab."}'
```

The card must have an issue key. A card whose pull request (`primaryPr`) is not known to be merged doesn't build again: a repeated plan run notes why nothing was done and stops. A merged one no longer blocks the next run. Use `board-pr-follow-up` for changes to it. Start one plan run per card at a time until board intake dedupes deliveries (plan position 14): two runs started at the same card version before any draft exists both build. The build and review steps report a summary only. They record no evidence pack (no preconditions, regression rows or kinds), so `/review` on a draft they made holds with `no-preconditions` until someone runs the repository's verify skill and records the pack. Read the plan and source revision in Needs-you. Choose `build`, `revise` or `stop`. Say what to change in the answer's note: `sindri answer <run>/decision --choice revise --note "<what to change>"`. Sindri then [re-runs](blocks/ask_owner.md) from the plan step, with the earlier plan and your note. The new run asks again. Only an answer attributed to a human can proceed. A session's `revise` fails the run, so it starts no new plan. The re-run keeps the card as the first run read it. A card that changed meanwhile, also by Auto-move, stops the build after your yes. The links that a run adds by itself (the run, its sessions and its branches) are no change. A one-day timeout has no build edge.

After one day with no answer the run ends and builds nothing. A note on the Needs-you page says so. It stays until you open the run or dismiss the note. The row cuts its title at 120 characters and its body at 300, so read the full plan in the run, not in the note. Start a new plan run to continue.

The workflow reads the card again before building. A version change, a different binding or hands-off stops it. A change in the pull request's merged state alone does not. A column move also raises the card version. Dragging the card to another column while the plan waits cancels the build. If an external source changes without a card update, stop and start again with the accepted brief. There is no automatic cancellation after launch.

The implementation agent commits in its assigned worktree. The second agent checks that commit independently. Read the report for missing objects or missing tests. This review does not set a GitHub check. Require a fresh final-diff review, explicit current bot clearance, resolved threads, successful required checks and accessible evidence before handoff. A tool failure keeps the decision open.

## Project stages and feedback

For `board-project-stage`, add `stage` to the same payload. Use `scope` with the initial problem statement. Then use `tdd`, `design`, `tickets` and `alpha` in separate runs. Supply the accepted previous deliverable as `prior` after scope, and the digest the owner approved it under as `priorScopeDigest`. When an amendment changes `scopeDigest`, a later stage stops until the owner approves its previous deliverable again under the new digest. Each stage produces a report. A heading or tracker update never approves the next step.

For `board-pr-follow-up`, supply the bound PR and a freshly fetched full head SHA. Fetch the PR ref into the local repository first. Example input follows.

```text
{"cardId":"crd-1","version":3,"revision":"brief-v3","spec":"Preserve unrelated edits","pr":"example/app#42","head":"0123456789abcdef0123456789abcdef01234567","event":"review","actorType":"User","author":"contributor","sender":"reviewer","body":"Can the stale second tab overwrite the first save?"}
```

- Use `ci` with a `conclusion` of `failure`, `timed_out` or `action_required`. Include the failing output as data. Other events are `conflict`, `queue` or `merged`.
- Review accepts nonempty human feedback from another login and inline Cursor findings with `actorType: Bot` and `inline: true`. Empty bodies, self-replies and other bots stop. Written praise may still reach triage.
- A future board action or poller must fetch the current PR, verify identity, deduplicate deliveries and discard superseded revisions. These manual templates trust the operator for those reads. They do not subscribe to webhooks, move cards, reply to comments or merge.
- Use the [shared review checks](../../skills/_shared/review-proof-gates.md) for every participating provider. A proposed rule from a merged PR needs an example and counterexample before promotion.

Pause a slug with `sindri wf pause app-plan`. Cancel any running instance separately. Review local changes before removing worktrees.
