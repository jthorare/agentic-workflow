# The prompting playbook

The first message of a session sets the work for every turn after it. A short request leaves the agent to guess the
scope, the pattern to copy and the check that proves it done. Each guess that misses costs a review round. Issues 3787
and 5266 traced PRs that took 3 to 8 review rounds back to such first messages.

This page defines the Turn-0 contract: six lines that every task prompt opens with. `/enhancePrompt` writes them for
you from the repo's docs (`skills/enhancePrompt/SKILL.md`).

## The six lines

| Line | What it says | Rule |
|------|--------------|------|
| `Goal` | The outcome, in one sentence | Name what the user sees or what the code does after the change |
| `Scope` | What the task touches, then what it leaves alone | Name files, packages or screens; put `out:` before the excluded part |
| `Precedent` | Existing code that already does something similar | At least one `path:line` the agent opens and copies from |
| `Constraints` | The rules from the docs that apply | The 3 that matter most: a stack rule, a convention, a limit |
| `Verify` | The command that proves the change | At least one command, exactly as a person runs it |
| `Done when` | The checkable end state | Each item is true or false; no "works well" |

A prompt without a `Precedent` path or a `Verify` command is not ready. Find both in the repo, or write `none found` and
say where you looked. Never invent a path or a command.

## Before and after

Before, a 60-character first message:

```text
add a retry to the webhook sender, it drops events sometimes
```

The agent picks its own retry policy, its own test and its own idea of done. The reviewer then asks for the policy the
repo already uses, a test in the right lane and a log line. That is three rounds.

After, the same request with the contract:

```text
Goal: the webhook sender retries a failed delivery, so a 503 from the receiver no longer drops the event.
Scope: src/Webhooks/Sender.cs and its tests; out: the receiver, the queue and the event schema.
Precedent: src/Forge/GitHubClient.cs:88 retries with the shared backoff policy; copy that.
Constraints: no new package; the backoff comes from Aw.Kernel; tests go in the unit lane.
Verify: dotnet test --project tests/Aw.Webhooks.Tests --filter-trait "Lane=unit"
Done when: a test with two 503s then a 200 delivers once; a test with five 503s logs the drop and stops.
```

This example uses made-up paths. A real contract cites lines that exist.

## Which skill for which task

The core pack holds 18 skills (`providers/skill-packs.sh`). Pick the skill by the task:

| Task | Skill |
|------|-------|
| Turn a short request into a contract prompt | `enhancePrompt` |
| Ask the person the questions a request leaves open | `withInterview` |
| Turn a half-formed idea into a spec | `officeHours` |
| Build an approved spec as staged, proven PRs | `specToProvenPR` |
| Find why something is broken | `rootCause` |
| Fix and verify bugs on the current branch | `bugHunt` |
| Clean up a finished diff | `simplify` |
| Split a large branch into PRs | `split-to-prs` |
| Put a diagram in a PR description | `attach-diagram-to-pr` |
| Review a PR, post the review, fix its findings | `review`, `postReview`, `addressReview` |
| Get an open PR to merge-ready | `prChampion` |
| Ship a branch, deploy it and watch the release | `shipRelease`, `landAndDeploy`, `canary` |
| Prove a UI change in the running app | `verify-app`, `ui-evidence` |

The other skills sit in opt-in packs: `./setup.sh --with-planning`, `--with-scaffolds`, `--with-design`, `--with-ios`
or `--with-extra`. `.agents/rules/skills.md` "Skill Packs" lists each pack.
