# How a card gets from start to main

Pick the path by the kind of work. The steps are skills that a team's session runs by hand today. The same steps become Sindri workflows, see [delivery-workflows.md](delivery-workflows.md). [protocol.md](protocol.md) holds the rules for claims, merging and the owner. This page says which skill does which step.

**Three roles.** The **lead** is the team's main session: it claims, picks the path, reads the proof and merges. The **builder** is an agent in its own worktree. The **reviewer** is another agent that wrote none of the code.

## The start of each path

| Kind of work | Step | Skill | Who | Leaves behind | Stops when |
|---|---|---|---|---|---|
| **New project** | 1. Ask what is needed | `/officeHours` for a rough idea, `/withInterview` when only details are open | lead | requirements, and each open choice posted with the team's pick | the answer is one that only the owner may give (protocol section 1) |
| | 2. Design it | `/system-design` | lead, with builders | the packet: pages, pictures, one card for each piece that can be used alone | a card can't be cut into small pull requests |
| | 3. Challenge it | `/autoplan --revise` | five reviewers | findings, repaired in the packet | a critical or high finding is open after 3 rounds |
| | 4. Show the pictures | none | lead | a `choice` with the picture, for each new or changed screen, for another team to look at | never: post it, then build (protocol section 8) |
| | 5. File it | none | lead | issues, and rows in `ownership.tsv` | - |
| **Planned card** (`prs/pr-NN.md`) | Build it and prove it in the running app | `/specToProvenPR <the card's file> --no-champion` | builder | a draft PR, what was tried by hand, the evidence | it does not work in the app, or the picture of its screen is not posted |
| **Bug** | Prove the cause, then fix it | `/bugFixOrchestrator <issue> --no-champion`. It runs `/rootCause` itself | builder | a check that failed before and passes now, and a PR | the bug can't be made to happen, or the fix is `partial` |
| **Small fix**: one place, cause known, no new behaviour | Failing test, fix, one try in the app | none, then `/shipRelease --no-deploy --skip-docs --no-champion` | builder | a PR | it needs a second place or a decision: take the path of a bug or a card |
| **Open draft or old branch** | Read the head, merge the newest main in once at the start, build. Then it goes on like any other PR | none | builder | the same PR, now current | writing it again is shorter: close it with a link |
| **Main is `broken`** | Repair it forward. Revert after 60 minutes (protocol section 6) | none | linux's repair helper | a PR, and a comment on State of main | - |
| **Main is `red`** | As a bug, with the failing test as its check | `/bugFixOrchestrator` | linux's repair helper | a PR; several tests may share one | the test is wrong and not the code: repair the test and say why |
| **Found while using the app** | Open a `[fault]` issue, then take the path of a bug or a small fix | none | the finder opens it, the owning team fixes it | an issue with five lines | it can't be shown without private data |

A **phone PR** takes the path of its kind. On the Mac the builder also runs `/verify-ios`, and `/design-verify-ios` when the screen has an approved picture. Another team writes "not seen on the Duo" in the PR and opens `[validate] main <sha>` for `mac` after the merge.

## Which copy of a skill counts

The skills of a session are links, often into a checkout of the owner that can be older than main. **Never change those links or that checkout.** Compare them with your clone at the start and after a merge that touched `skills/`:

```bash
diff -rq skills "$HOME/.agentic-workflow/toolkit/skills" | grep -v '^Only in'
```

No line means that they are the same. For each skill in the list, and for all skills when its `_shared` files differ, your clone wins. Read `skills/<name>/SKILL.md` there and follow it. Put `AW_TOOLKIT="$HOME/sindri-<team>"` in front of each script that it names. Write the same into the brief of a helper.

**Tests on GitHub.** `gh workflow run test-branch.yml -R jthorare/agentic-workflow --ref <branch>` builds and tests only what the branch can reach; `-f projects="Aw.Sindri.Tests"` (or `all`) and `-f filter="*LedgerTests"` narrow it. A filter word is a class name with a `*` only at its start or end: the first step refuses `*Cli*Tests` before anything is built.
It runs no format check, bash suite or smoke; start `ci.yml` when the change needs one of those.
It chooses projects through the build graph only: project references, imported `.props` and linked files. A file that a test reads at run time chooses nothing, such as `deps.yaml` or `.agents/rules/csharp-types-errors.md`. For such a file, name the projects with `-f projects=...`.
A green run is extra evidence. No merge rests on it alone.

## The end of each path

Every PR ends in these steps. Before them the builder has built the touched projects, run their new and changed tests, and pushed (protocol section 5). A repair of main skips none of them.

| Step | Skill | Who | Leaves behind | Stops when |
|---|---|---|---|---|
| 1. Review the exact head | `/review`, then `/postReview` | reviewer | findings on the PR | - |
| 2. For a screen: does it look and feel finished? | `/design-verify-desktop`, or `/design-verify-ios` on the Mac, then by hand | a fresh helper that built none of it | pictures of the real app, and an answer to each of the ten points | a point fails, or the picture and the app differ. "Works, but looks unfinished" blocks like a bug |
| 3. Repair what blocks | `/addressReview` | builder | commits, and an answer in each thread | a blocking finding is open after 3 rounds: the lead changes the plan |
| 4. Comment [the proof](#the-proof) | none | builder | the comment | a paper cut came back and still has no check |
| 5. Only after a conflict, for a new view version or for a held change: merge the newest main in | none, protocol section 5, then step 1 and step 4 again | builder, then reviewer | a new head with its own review and proof | the build or a test fails |
| 6. Take it out of draft, then merge that exact head | `gh pr ready <number> -R jthorare/agentic-workflow`, then `gh pr merge <number> -R jthorare/agentic-workflow --squash --match-head-commit <head sha>`, each alone in its call. GitHub refuses to merge a draft. Do both only after the review of that head is OK | **lead** | the commit on main | GitHub reports a conflict, or the change is held and step 5 is missing |
| 7. Use it for the real task | none | author, then the team named in the PR | `done`, then `tried` | it doesn't work: a `[fault]` |

**The look at a screen (step 2)** holds for each card or fix that changes what a person sees. The helper starts the real app on sample data and compares it with the approved picture and with ["How it must look and feel"](protocol.md#how-it-must-look-and-feel). It looks at the normal state, and at empty, loading, failed and a narrow window. On the phone that is closed and open. Then it does the task once by hand, with the keyboard too. It writes yes, no or "doesn't apply" for each point, with a picture for each no. **Where an approved picture breaks a point, the picture wins, and that point doesn't fail.** `/design-verify-desktop` stops when the screen is not in the screens manifest. So the builder adds the screen and its picture there, or the helper compares by hand. After a repair, the same points are looked at again. For a phone screen that was built on another computer, `mac` does this look after the merge, on the `[validate]` issue. What it finds is a fault.

### The proof

One comment on the pull request, for exactly the head that is merged:

```text
Team: linux | proof
Head: <full sha>, holds main at <full sha>
Build: <projects, or whole solution>: <result>
Tests: <n> passed, <n> skipped, <n> failed
Review: <verdict, with its link>
In the app: <what you did and what you saw>
Next time: <the check that now catches it, or why no machine can, or "nothing was repaired">
```

### How to cut a card

First the contract: types, routes and stubs that refuse. Then the engine behind it, then the screen. A part that nobody can see yet is fine, as long as main builds and the part can be reverted alone. A rename or a move goes first, in a pull request of its own.

### Each paper cut becomes a check

[prevent-the-class.md](../../skills/_shared/prevent-the-class.md) says how to find the kind of fault and the smallest thing that stops it. Here it holds for blocking findings of a review and for a red main too, not only for bugs.

- The check is an analyzer in `src/Aw.Analyzers`, a rule in `.editorconfig`, an architecture test, or a script with its own test. It asks no model, and it is quick.
- It fails on the old fault first and passes after the repair. Its message says what to do instead.
- Before its merge it runs over the whole repo. What it finds is repaired in the same or an earlier pull request. No new suppression, no higher limit, no longer baseline.
- A C# rule gets its [rule record](../csharp/rule-records.md).
- Any team may add one. `linux` owns these folders, and takes out a check that cries wolf.

**Who merges.** By hand: the lead of the team, with no question to the owner. A card on a Sindri board: the board's setting decides, and its default is to ask the owner. No agent ever answers that question. For this repo, the lead also merges by hand the pull request of a card on the team's own board, without asking, from day one (owner decision). An agent that wrote none of the code has reviewed it first, as always. Any other board that asks waits for the owner, and nobody goes around that. The workflow `main-red` has no such question: it ends with a reviewed and built pull request and a note to the lead. The lead of the team that repairs, normally linux, merges it, like any other PR of the team.

**The three teams' own boards for this repo may merge alone** (owner decision, 2026-12-23). The owner switches it on once per computer, when work's W11 is on main. Until then the lead merges by hand, as above. Every other board keeps asking.

## When a skill and our rules disagree

The skills were written for a repo with working GitHub checks and a person who merges. Here [protocol.md](protocol.md) wins on merging, and the skill wins on proof.

| Question | The skill says | Here |
|---|---|---|
| Do GitHub's checks hold a PR? | `/specToProvenPR`, `/shipRelease` and `/prChampion` wait until all are green | **Protocol.** They don't. Pass `--no-champion`, and don't run `/prChampion` |
| Who merges? | A person does. The three skills and `/landAndDeploy` never merge | **Protocol.** The skill stops, and the lead goes on with the end of the path |
| Do all tests run before the PR? | `/shipRelease` stops at any failing test. `/specToProvenPR` wants the full suite green | **Protocol.** Only the new and changed tests of the projects you touched. The loop on linux runs the rest on main |
| How does main come into the branch? | `/shipRelease` merges main when the PR is open, and rebases before that | **Protocol.** Only when it has to, as a merge, never with a forced push. So use `/shipRelease` before the first push, or on an open PR that needs main |
| How many reviews? | `/specToProvenPR` allows two | **This page.** Until nothing blocks, three at most |
| May the builder's own review count? | `/specToProvenPR` starts the reviewer itself | **Protocol.** Yes, when that agent wrote no code and names the head sha |
| Is a review after a merge of main needed? | - | **Protocol.** Yes, for each new head |
| Where do questions go? | The skills ask the person in the session, also "pause after each stage?" | **Protocol, section 8.** The lead answers them: run to the end. Only what section 1 leaves to the owner is asked, as a `question` |
| What does the PR text start with? | The skills' own template | **Protocol.** First the line `Team: ... \| ...`, then the template |
| What comes after the merge? | `/landAndDeploy`, then `/canary` | **Neither.** The Mac publishes, and the desktop app updates from the `good/` tag |
| Must it be seen working before the review? | Yes: `/specToProvenPR` steps 4 to 6 | **The skill.** A green test is no proof |
| Must a check fail before a bug is fixed? | Yes: `/bugFixOrchestrator` | **The skill**, also for a red main. When main does not build, the failed build is that check |
| How does an answer to a comment get posted? | `/addressReview` runs `gh pr comment` with `--body "..."` | **Protocol, section 5.** Write the text to a file: `gh pr comment <number> -R jthorare/agentic-workflow --body-file <file>`, alone in its call. The hook refuses the other form |
| What about a fix that is only partly proven? | It stays a draft and closes no issue | **The skill** |

**On the work computer, until W1 is on main and installed, only the lead pushes and posts.** The skills in these tables push and post by themselves, so a helper there stops each one before that point and reports. The lead runs both checks of the public text and does the rest:

| Skill or step | The helper stops with | The lead then |
|---|---|---|
| `/specToProvenPR`, `/bugFixOrchestrator`, `/shipRelease` | commits, and the text of the pull request in a file | pushes, and opens the draft |
| `/review` | the findings in its local file | runs `/postReview` |
| `/addressReview` | commits, and each answer in a file | pushes, and posts the answers |
| A merge of the newest main, and the proof | the merge commit, and the text of the proof in a file | pushes, and comments the proof |
| The look at a screen | pictures and answers in local files | posts them |

## Which card takes which path

A card needs no line of its own. A file in `prs/` is a planned card, an issue that names a fault is a bug, and the table above covers the rest. These cards differ:

| Card | Path |
|---|---|
| linux `pr-00` | small fix: no behaviour changes, so there is nothing to try in the app |
| linux `pr-06` | the planned path, and it is held, because the script pushes a branch and tags |
| linux `pr-19`, `pr-20`; work `pr-14`, `pr-18` | a bug for each issue, one small PR each. Two that change the same lines may share one |
| work `pr-00` | open drafts |
| work `pr-02` | planned card, and the owner reads the texts before the first push |
| mac `pr-01`, `pr-08` | planned card. They are held, because they publish. Only the owner starts a release |
| linux `pr-27`, `pr-29`, `pr-30`, `pr-33`, `pr-34`, `pr-35`, `pr-36` | planned card. The part "Delivery" in the card says what differs |
| linux `pr-17`, `pr-18`; work `pr-11` | planned card. They are held: secrets, deleting, merging |
