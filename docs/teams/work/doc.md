# A card goes from idea to shipped by itself, on any repo

The board that works lives on one computer, and this repo holds 14 older templates beside it. Cards start second agents, show wrong states, and need a person to carry a result to the next step.

We bring the real board here as one shared board with settings per repo. Each card gets one agent, one status and its own Mate, and the owner says yes twice: to the design and to the merge.

- **36** issues of waves 1 and 2 are ours
- **40** new PRs, after 5 open drafts
- **14** older templates: 8 go into the shared board, 6 stay as extras
- **0** cards rescued by hand

![The real board is checked, becomes the shared board, runs on two computers, and improvements come back](diagrams/overview.svg)

**Open decisions**

None. The owner still reads the first cleaned board before it is pushed.

## We build this repo with our own board, and that is the return

The bet: when a card goes from idea to shipped by itself, the work team does its own work on its board and rescues by hand go to zero. Daily use comes first here, because it decides the order of everything below. (owner decision, rule one)

| Our real work | Screen | From | What stops it today |
|---|---|---|---|
| Take an issue of this repo to a merged PR | our live board for this repo | small fixes from day 1, and the lead pushes them until W1 is in; all work once linux L2 is in | events start a second agent ([#6003](https://github.com/jthorare/agentic-workflow/issues/6003)), the Merge step always fails ([#5849](https://github.com/jthorare/agentic-workflow/issues/5849)) |
| Add the day's issues | the add box of the board | day 1 | nothing known: it takes a key or a link since 23 December |
| Answer an agent, repair a stuck card | the card's panel | day 1; fully after W10 | a reply can reach the wrong agent ([#5942](https://github.com/jthorare/agentic-workflow/issues/5942)) |
| See what needs us | Home and the board | day 1 | no place in the workflow ([#5741](https://github.com/jthorare/agentic-workflow/issues/5741)) |
| Second review before a merge | Reviews | day 1 | the wrong time on the page ([#5670](https://github.com/jthorare/agentic-workflow/issues/5670)) |
| Bring back a better prompt | board settings | after W4 | the real board is only on one computer |

The board runs a build of the newest main made that morning. After linux L6 it runs the newest good version. (agent default)

### Which boards, which cards, from which day

| Board | Cards on it | From | What we may write about it here |
|---|---|---|---|
| Our board for this repo | faults and small fixes (size S) | day 1 | everything, it is public work |
| Our board for this repo | our own PRs: open work, then W2 on | day 1 to watch them; the board drives them once W8 is in | everything |
| Our board for this repo | size M and L, from idea to shipped | once cards survive a restart (linux L2) | everything |
| The owner's board for the work repo | the owner's daily work | runs today | only the fault, told again with made-up data |

The owner uses the last board every day, so we expect many faults to show up there first. It is also the one we may not talk about. So a fault found there takes this path.

### How a fault becomes an issue without a word about work

1. **Write it down** in a private note on the work computer: time, card, what happened. The note never leaves it.
2. **Make it happen again** on our board for this repo, or on a scratch home with `acme/app`. The issue is written from that second time, never from the first.
3. **If it does not happen again,** describe only Sindri: the kind of step, the state, the error code, the build. No title, no text of a card, no log line.
4. **Take the picture** from the made-up board. A picture of the real one is never cut or blurred for use.
5. **Check the text** with `sindri public check`. Until W1 is merged, `scripts/denylist-check.sh` checks it against the team's list of work names. A second agent on that computer reads it too, and a doubt stops it.
6. **Open `[fault]`** with `daily: yes` if it stops daily use. Fix it as a card on our board.

Example. A card of the work repo says Running for two hours with no agent. We make a card "Retry a failed payout" on the scratch home, end its agent, and see the same. The issue holds those steps and that picture. Nobody can tell where it was first seen.

### What we take first

| Turn | PRs | Which daily stop it removes |
|---|---|---|
| 1 | W1, W2 | the real board can be used and repaired here: [#5974](https://github.com/jthorare/agentic-workflow/issues/5974), [#5849](https://github.com/jthorare/agentic-workflow/issues/5849) |
| beside it | W15, then W0 | none: the command that counts the week, and five open drafts for the Linear page. The rest of W0 is on main |
| 2 | W8 as soon as linux L4 is on main, W6, then W9 to W11 | place in the workflow ([#5741](https://github.com/jthorare/agentic-workflow/issues/5741)), events ([#6003](https://github.com/jthorare/agentic-workflow/issues/6003)), wrong agent ([#5942](https://github.com/jthorare/agentic-workflow/issues/5942)), the card's Mate ([#6029](https://github.com/jthorare/agentic-workflow/issues/6029)) |
| 3 | W3, W4, W5, W7, W12 | settings per repo ([#6028](https://github.com/jthorare/agentic-workflow/issues/6028)), one card per issue, Shipped |
| 4 | W13, W14, W16 | small faults, numbers, setup |

Every issue marked as stopping daily use is in turn 1, beside it, or in turn 2. While W8 to W11 wait for linux L4, turn 3 goes on.

### The five numbers, each week

| Number | How it is counted | Today | Target (agent default) |
|---|---|---|---|
| Work items through Sindri, and outside | merged PRs of the team with a finished card, against those without | measure first | 80% through Sindri in week 3 |
| Rescues by hand | W15: a card where a person ran a step again, cancelled, moved it back, took over or committed by hand | measure first | under 1 per 10 cards after W10 |
| Faults found by use | issues that start with `[fault]` and our team line | measure first | no target: more is better at first |
| How many of those are fixed | closed among them, 14 days later | measure first | 80% |
| Time from found to fixed | median of closed minus opened | measure first | 2 days for a daily annoyance |

Only our board for this repo is counted. The other board gives no number to this repo. Sources: the ledger of our board through `sindri board numbers`, and GitHub issues. Shape: one line per number over the last eight weeks, split by team. The values go in the Monday comment on the main issue. Until W15 is on main, the first two numbers say "not measured". Raw readings stay on the computer.

### A day

1. Morning: install the newest build. Take the top card and let it run.
2. During the day: each thing that gets in the way becomes a `[fault]` issue, by the path above. A way around the app counts too.
3. Small fixes (size S) start as a card at once.
4. Evening: finish or park the open cards. Try one thing another team merged, and say so on its issue.

## The real board becomes one shared board, and each repo keeps its settings

Today the repo holds 7 board workflows and 7 stock workflows that nobody uses as they are. The board that works lives on one computer. It comes into this repo, cleaned, and replaces the older copies. (owner decision, D6)

A shared board is a folder: the columns, the stages, the workflows, and the list of its settings. Where a repo differs, the text holds the name of a setting, such as `@board.reviewers@`. Sindri fills it in before it saves the workflow, so the engine needs no change.

| Same for everyone | A setting of each repo |
|---|---|
| columns, stages, prompts, the order of steps | repo, base branch, hold label |
| when a stage starts and what it hands on | whose comments start a fix, whose pull requests count |
| how often a review repeats | Linear team and its states |
| what always needs a person | agent programs, token budget, gate command, what Shipped means |

Example. Two repos use version 3. One lets `sam` start fixes and builds with Claude Code. The other has two reviewers and builds with Codex. Both run the same ten workflows. A better review prompt in version 4 reaches both, and neither loses its reviewers.

### Where each old template goes 14 templates, 3 filter edits, 3 built-in starters

The full table is in the card of W2. In short: the board workflows and the filter edits go, six stock templates stay as extras, and saved copies on any computer keep running.

## Nothing about work gets out, and a check proves it before a push

A push to a public repo can't be taken back. So the export writes to a private folder outside any repo, and files enter a clone only after the check passes. The check has six rules, and any doubt stops the push.

| # | Rule | Example it stops |
|---|---|---|
| 1 | The files fit the format, with no extra field | a forgotten field with a repo in it |
| 2 | A field that names a repo, person, team, label or path holds a setting | `team: Payments` in a step |
| 3 | No links, mail addresses, ticket keys, ids, paths or secrets | a ticket key inside a prompt |
| 4 | None of the private names this computer knows | a project or person by name |
| 5 | No word that this public repo has never used | a product name nobody listed |
| 6 | With this computer's settings, the files give back the live board | a cleaning that broke a step |

The private names are read live from Sindri's own settings and Linear lists. They are never written down and never printed. The check prints the file, the line and the rule, so its output can go in a public PR.

One gap stays: a private name that is also a normal word and that no list knows. So the owner reads the first export once, before it is pushed. (owner decision, answer 5)

### How the check is proven planted names

- A made-up board holds 40 planted private items. All 40 must be found, and dropping any rule must make a test fail.
- The push hook also reads commit messages, the branch name and older commits in the push.
- No profile on the exporting computer means "could not check", which stops the push.

## A better shared board arrives, and a local change is never lost

A new Sindri build may bring a newer board. The settings panel says so and lists what changed. An update never touches the settings, and running cards end on the version they started with.

![Before and after an update: settings stay, untouched parts update, a changed part waits for a choice](diagrams/update.svg)

The way back works the same on both computers. `sindri board definition propose` takes the local change, puts the settings back in as names, runs the check and writes the files for a PR. After the merge and the next build, both computers have it.

![Settings panel with version 4 and one part that was changed here](mockups/05-board-update.png)

*Approved by the owner. Made-up data.*

![Settings of the board for one repo](mockups/03-board-settings.png)

*Approved by the owner. Made-up data.*

## One flow a person can follow, with two yes

A card moves by itself from To Do on. It stops at two places for a person: the design and the merge. A small bug skips the design stage, because it has a failing test in its place.

![Columns from Backlog to Done, with the work of Sindri and the two yes of the owner](diagrams/flow.svg)

| Column | Starts by itself | Moves on when |
|---|---|---|
| Backlog | nothing | a person drags it, or intake is on |
| To Do | the design | the owner approves it |
| In Progress | the build, or the bug fix | a draft pull request is open and its proof passed |
| Drafts | a review, three rounds at most | no blocking finding is left; else it asks |
| In Review | watching checks, conflicts and comments | it is merged, by a yes or by permission |
| Done | the clean-up, then the wait for Shipped | it leaves the board one day after Shipped |

**Shipped** means more than merged. For this repo a card is shipped when a good version holds its commit. A good version is a commit of main that passed the full test run of the linux team, marked with a plain git tag. A failed check after the merge puts the card back in In Progress with the reason. (decided by the lead)

Each stage hands its result to the next one as named values, such as the design, who approved it and the branch. Today the build stage reads an approval out of the text of a link.

![A merged card that is not shipped yet, a shipped card, and the list of finished cards](mockups/07-done-and-finished.png)

*Approved by the owner. Made-up data.*

## A card says one thing, and every screen says the same

The board, the panel and the sidebar each work out a card's state today, and they disagree. An idle agent reads Running ([#5982](https://github.com/jthorare/agentic-workflow/issues/5982)). A finished card read as failed until #5986. The server now decides one word, one colour and one small line. The screens only draw it.

![Ten lines a card can show, with the word in the sidebar and what the owner does](mockups/06-status-lines.png)

*Approved by the owner. Made-up data.*

The first rule that fits wins. Example: a card in Done whose last run failed is Merged and not Stopped, because the rule for the last column comes before the rule for a failed run. The full order is in [seams.md](seams.md), part A. The phone uses the same field.

## Each card has one place to type, and somebody always answers

While a step runs, the panel is the terminal of its agent. At any other time the same place belongs to the card's own Mate. The Mate is an agent that knows this card and only this card. It sleeps until somebody types or an event comes. (owner decision, D4)

![A card while its agent works](mockups/01-card-running.png)

*Approved by the owner. Made-up data.*

![The same card with an open question and its own Mate](mockups/02-card-mate.png)

*Approved by the owner. Made-up data.*

| The Mate does alone | It asks first | Never |
|---|---|---|
| reads the card, its runs and its pull request | to merge, unless allowed | changes its own rights or the settings |
| repairs tests, conflicts and review comments on the card's branch | to deploy or delete | touches another card |
| runs a lost or failed step again | to go over the budget | approves for the owner |
| answers in the review threads of its own pull request, about any change in it | to write to people anywhere else | switches Hands-off |

A typed answer moves a waiting run on. The Mate may pass on the owner's words, and the server checks three things: the question is open, the choice exists, and the owner typed after the question came. A question back, such as "why?", leaves the run waiting. Approving a design or a deploy always needs the button. A merge needs the button or the owner's own drag to Done.

![The run asks, the owner types to the Mate, Sindri checks and passes the answer on](diagrams/answer.svg)

The Mate starts with a short story of the card, 6,000 characters at most: the issue, the place in the workflow, the last question, the pull request, earlier results and its rights now. The linux team builds the start, the restart and the message queue. We build what the Mate is told and what it may do.

## An event wakes the card's agent and never starts a second one

Red checks started a new agent in a new worktree while the card's own agent still worked ([#5979](https://github.com/jthorare/agentic-workflow/issues/5979)). The first repair is on main (#6037) and only covers red checks. A board gets it when its owner takes the new workflow revision. W8 does the same for conflicts and comments and drops the old way.

![Today an event starts a second agent; with W8 it tells the one the card has](diagrams/event.svg)

Two computers watch the same repo with the same GitHub login. Only the computer whose board holds the card acts. The other one finds no card and ends quietly. So two boards never repair one pull request.

## Sindri merges alone only where the owner said so

A board says Ask me, which is the default, or Merge alone. One card can differ. The permission is read at each merge and never given to an agent as text. (owner decision, D4)

![The two choices for a board, one card that differs, and the question before a merge](mockups/04-merge-permission.png)

*Approved by the owner. Made-up data.*

One server step merges, whoever asks. It looks first whether the pull request already merged. Then it checks the permission, the exact version, the review, open questions and Hands-off. It runs the board's build and tests. For a ledger migration, and for code that publishes, merges, spends or deletes, it does that together with the newest main, and starts over if main changed in between.

A drag to Done by the owner is the yes, and no question follows. The checks still apply. Example: you drag a card whose tests are red. Nothing merges, the card stays in In Review and says "The tests are red". It does not merge later by itself, so you drag again. A move by an agent never counts as a yes. (owner decision, answer 10)

If a merge breaks main, the board falls back to Ask me until the owner switches it on again. (agent default)

## No new table: four fields on rows that exist

A board has one definition and one permission, and a card has one permission and one newest result per stage. So columns on the rows that exist are enough. The history is in the events.

| Row | New field | Example | Event |
|---|---|---|---|
| Board | `setup` | idea-to-shipped, version 3, 11 settings | `board.definition.applied` |
| Board | `merge` | `ask` | `board.merge.permission.set` |
| Card | `merge` | `inherit` | `board.card.merge.permission.set` |
| Card | `stages` | design: approved by the owner | `board.card.stage.finished` |

The status of a card is worked out at each read and not saved. All contracts other teams read are in [seams.md](seams.md).

## Issues we own: 159

From the shared list, where each open issue has one team. Wave 1 is what annoys every day (22). Wave 2 is setup, one clean-up fault and one fault on Home (8), wave 3 the projects and the next repairs (11), wave 4 later (93). The first six stop our daily use.

| Issue | What | Where it is done |
|---|---|---|
| [#6029](https://github.com/jthorare/agentic-workflow/issues/6029) | every card has its own Mate | W8 to W11 |
| [#6003](https://github.com/jthorare/agentic-workflow/issues/6003) | the same for conflicts and comments | W8 |
| [#5974](https://github.com/jthorare/agentic-workflow/issues/5974) | the filter of the real board asks for the wrong word; the repo has the right one | W2 |
| [#5849](https://github.com/jthorare/agentic-workflow/issues/5849) | the clean-up after a merge fails | W2 (the workflow half; clean trees go since #5990) |
| [#5741](https://github.com/jthorare/agentic-workflow/issues/5741) | the place in the workflow | W6, W10 |
| [#5942](https://github.com/jthorare/agentic-workflow/issues/5942) | a reply reaches the wrong agent | W10 |
| [#6028](https://github.com/jthorare/agentic-workflow/issues/6028) | the real board in this repo | W1 to W5 |
| [#6050](https://github.com/jthorare/agentic-workflow/issues/6050) | many conflict agents start at once, and the computer runs out of memory | W8: one agent per card. Until then the conflict workflow stays paused. The limit of #6052 is not used: the owner wants none |
| [#5982](https://github.com/jthorare/agentic-workflow/issues/5982) | the sidebar says Running for idle agents | W6 |
| [#5972](https://github.com/jthorare/agentic-workflow/issues/5972) | an old list looks new | W6 |
| [#5983](https://github.com/jthorare/agentic-workflow/issues/5983) | a second card for one issue | W7 |
| [#5999](https://github.com/jthorare/agentic-workflow/issues/5999) | a finished card can't be found | W7 |
| [#5251](https://github.com/jthorare/agentic-workflow/issues/5251) | answer a decision on the card | W10 |
| [#3086](https://github.com/jthorare/agentic-workflow/issues/3086) | the agent sheet stays on other pages | W13 |
| [#2792](https://github.com/jthorare/agentic-workflow/issues/2792) | the item sheet stays on other pages | W13 |
| [#5453](https://github.com/jthorare/agentic-workflow/issues/5453) | a note does not name its workflow | W14 |
| [#5670](https://github.com/jthorare/agentic-workflow/issues/5670) | wrong time on the review page | W14 |
| [#3094](https://github.com/jthorare/agentic-workflow/issues/3094) | Linear lists issues twice | W14 |
| [#5259](https://github.com/jthorare/agentic-workflow/issues/5259) | why the Linear page is empty | W0 [#5319](https://github.com/jthorare/agentic-workflow/issues/5319) |
| [#5257](https://github.com/jthorare/agentic-workflow/issues/5257) | filter choices | W0 [#5323](https://github.com/jthorare/agentic-workflow/issues/5323) |
| [#5340](https://github.com/jthorare/agentic-workflow/issues/5340) | agent edits are refused | W0 [#5470](https://github.com/jthorare/agentic-workflow/issues/5470) |
| [#5489](https://github.com/jthorare/agentic-workflow/issues/5489) | an edit compares with an old copy | W0 [#5596](https://github.com/jthorare/agentic-workflow/issues/5596) |

### Wave 2

| Issue | What | Where it is done |
|---|---|---|
| [#4019](https://github.com/jthorare/agentic-workflow/issues/4019) | a failed run on Home does not open | W14 |
| [#6070](https://github.com/jthorare/agentic-workflow/issues/6070) | Linear text reaches an agent unmarked; typed notes can be lost | first: small fixes |
| [#6021](https://github.com/jthorare/agentic-workflow/issues/6021) | the clean-up can take a worktree in use | W7 |
| [#3019](https://github.com/jthorare/agentic-workflow/issues/3019) | setup without reading a page | W16 |
| [#3049](https://github.com/jthorare/agentic-workflow/issues/3049) | setup finds the repos | W16 |
| [#3050](https://github.com/jthorare/agentic-workflow/issues/3050) | one sign-in button per account | W16 |
| [#3054](https://github.com/jthorare/agentic-workflow/issues/3054) | a button for each open step | W16 |
| [#3115](https://github.com/jthorare/agentic-workflow/issues/3115) | old texts in setup | W16 |

### Project: Look and layout (wave 2)

The owner wants Sindri to look better, with pages in a clearer order. Clawban is the reference for the design, under the rule for new features in [the protocol](../protocol.md). The issue is [#6076](https://github.com/jthorare/agentic-workflow/issues/6076), and the cards are W30 to W38. The owner approved the look on 2026-12-23: [a calm card](mockups/14-calm-card.png), [the top line](mockups/15-board-top-line.png), [the question form](mockups/16-question-form.png), [plain columns](mockups/17-plain-columns.png) and [the waiting list on every page](mockups/09-waiting-list.png). W36, the review page, gets its own picture, which is posted first.

1. **A shared base first.** One type scale, one set of spacings, one kind of chip, and one way to show empty, loading and error. It builds on `docs/sindri/DESIGN.md`.
2. **Then single pages.** Each page takes the base. No page gets its own sizes or chips.
3. **Proof for each PR.** Pictures before and after, of the same page at the same size, with sample data.

mac takes the phone's side of the same base.

### Wave 3, one line per PR

| Issue | PRs in order | Waits for |
|---|---|---|
| [#4912](https://github.com/jthorare/agentic-workflow/issues/4912) boards | W1 to W12 finish the shared board. The epic closes when both live boards run it. | W12 |
| [#5254](https://github.com/jthorare/agentic-workflow/issues/5254) small decisions | One queue of open questions of the same kind, answered in a row, each with its proof. | W10 |
| [#5253](https://github.com/jthorare/agentic-workflow/issues/5253) project groups | Cards stand under their Linear project, with done and open counts. | W7 |
| [#5690](https://github.com/jthorare/agentic-workflow/issues/5690) Linear inside Sindri | 1: every edit Linear has for an issue. 2: my issues and my projects ([#5258](https://github.com/jthorare/agentic-workflow/issues/5258)). 3: search and keys. Each PR names what still needs Linear. | fast reads from linux |
| [#5264](https://github.com/jthorare/agentic-workflow/issues/5264) work across projects | 1: a plan names the parts it changes. 2: two plans on one part are shown on both cards. 3: one answer settles it. <br>Design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), work splits it into PRs when its turn comes, see [the order](../ownership.md#the-order-of-the-roadmap). | index facts from linux |
| [#5267](https://github.com/jthorare/agentic-workflow/issues/5267) learn from production | 1: record each release. 2: check it after some hours. 3: trace a fault back to its card. <br>Design exists ([`docs/sindri/outcomes` at 3f033099f8](https://github.com/jthorare/agentic-workflow/tree/3f033099f8c020c1810ba574e2ede8abfb86e18c/docs/sindri/outcomes)), work splits it into PRs when its turn comes, see [the order](../ownership.md#the-order-of-the-roadmap). | linux L6, W12 |
| [#3099](https://github.com/jthorare/agentic-workflow/issues/3099) reviews in Sindri | W17: approve, ask for changes and comment without GitHub. | nothing: the picture is approved |
| [#5157](https://github.com/jthorare/agentic-workflow/issues/5157) project updates | W18: a failed read is no longer silent. | nothing |
| [#5027](https://github.com/jthorare/agentic-workflow/issues/5027) worktree clean-up | W18: commits on no branch and ignored files stay. | nothing |
| [#4162](https://github.com/jthorare/agentic-workflow/issues/4162) narrow Agents list | W18: rows can be told apart with the pane open. | nothing |

Wave 4 is 93 issues in the shared list: [all open issues of the work team](https://github.com/jthorare/agentic-workflow/issues?q=is%3Aopen+label%3Ateam%3Awork). One moves up when it stops daily use, or when a PR touches the same files.

## Forty-one cards; the real board comes first, then what stops daily use

The order to take them in is under [Every day](#we-build-this-repo-with-our-own-board-and-that-is-the-return). W1 is the owner's first step. Beside it runs W15, because it counts the first two weekly numbers and waits for nothing, and then W0 (open work: review, build, merge). W1 to W4, W6, W7 and W13 to W15 wait for no other team, so there is always something to take. W19 to W41 are in the second picture, without W21, W24 and W25. W17 and W18 are in none. Keys: card 1 is W1, and so on.

![The order of the PRs and what waits for the linux team](diagrams/pr-dag.svg)

![The order of the later cards, W19 to W41](diagrams/pr-dag-later.svg)

### Start · Finish what is open

review, build, merge

- [Five Linear drafts that already do a job](prs/pr-00.md): Compare five drafts for the Linear page with main, then build and merge them, or close them with a reason Rollback: revert the one PR that misbehaves; none depends on another

### First · The real board, shared

the owner's first step

- [The board file, and the check that no work detail gets out](prs/pr-01.md): A file format for a shared board, an export that puts settings in place of names, and a check that stops a push on any doubt Rollback: remove the two commands and the hook; no data changes
- [The real board, cleaned, as the one standard board](prs/pr-02.md): The ten stage and event workflows arrive in templates/boards/idea-to-shipped, and the older copies go Rollback: revert the commit; the live board on the work computer is not touched
- [One board for many repos, with settings](prs/pr-03.md): Sindri carries the shared board in its build and puts it on a repo with that repo's settings Rollback: revert; boards already set up keep their workflows and bindings as normal ones
- [Updates of the shared board, and the way back](prs/pr-04.md): A repo keeps its settings when the shared board improves, and an improvement made on one computer becomes a PR Rollback: revert; boards stay on the version they have
- [The board's settings on the screen](prs/pr-05.md): The settings panel of a board shows the shared board, its version and the fields of this repo Rollback: revert; the commands of W3 and W4 stay

### Daily · Cards that tell the truth

one small line on every card

- [One status for each card, made by the server](prs/pr-06.md): The server decides the word, the colour and the one small line of a card, and every screen draws that Rollback: revert; the screens work out their own words again
- [One card per issue, and a finished card can be found again](prs/pr-07.md): A project sync uses the card that is there, and a board lists its finished cards Rollback: revert; cards already joined stay joined

### Daily · One agent per card

after linux L4

- [An event on a pull request wakes the card's own agent](prs/pr-08.md): Red checks, a conflict or a comment go to the agent of the card, and never start a second one Rollback: go back to the earlier version of the shared board; the event workflows are text
- [Start on a card starts its agent](prs/pr-19.md): One press on Start, and the card's agent works Rollback: revert the PR; Start makes an item again

### Daily · The card's own Mate

after linux L4

- [What a card's Mate knows and may do](prs/pr-09.md): The card's Mate starts with the card's story and a short list of rights that the server enforces Rollback: revert; the plain default of linux L4 answers, which only reads
- [One place to type in the card](prs/pr-10.md): The panel holds one terminal, the step's agent while it runs and the card's Mate otherwise, with an open question above it Rollback: revert; the terminal-only panel of PR 5998 comes back
- [The permission to merge, for a board or one card](prs/pr-11.md): The owner says where Sindri may merge alone, and one server step checks everything before each merge Rollback: set every board to Ask me, or revert; a merge is always possible by hand

### Daily · Idea to shipped

- [A stage hands its result on, and Shipped means something](prs/pr-12.md): Each stage records its result on the card, the next one reads it, and a merged card says when it is out Rollback: go back to the earlier version of the shared board; the recorded results stay and nobody reads them

### Daily · Small things that get in the way

- [A sheet belongs to its page](prs/pr-13.md): Leaving a page takes its sheet with it, and Escape closes the open one Rollback: revert
- [Home, Reviews and Linear say what is true](prs/pr-14.md): Four small repairs of texts and rows, each its own commit Rollback: revert the one commit
- [The week's numbers of a board](prs/pr-15.md): One command counts finished cards, rescues, waiting time and repeated steps Rollback: revert; nothing else reads it
- [A banner when something waits for you](prs/pr-21.md): The computer tells you when an agent waits Rollback: turn the setting off, or revert the PR

### Daily · Easy to read

#6076; for W36 the picture is posted first

- [One set of buttons and one chip](prs/pr-30.md): Every button is a main, plain or icon button, and every small label is the same chip Rollback: revert; each page has its own styles again
- [Waiting, empty and broken look the same](prs/pr-31.md): Each page shows one kind of loading, empty and failed state, and failed always has a button Rollback: revert; the pages show their old text
- [A calm card](prs/pr-32.md): A card shows its key, title, one status line and one button; everything else is in its menu Rollback: revert; the card shows all its rows again
- [The board's top line says who waits first](prs/pr-33.md): One line names the most urgent card with its button; rare actions are in a menu Rollback: revert; the old line returns
- [Colour means something](prs/pr-34.md): Only cards that need a person are orange or red, and columns use the free width Rollback: revert; colours and widths return
- [A review is the change first](prs/pr-36.md): The change has the most room, and the buttons stay in view Rollback: revert; the boxes return
- [You see a card move, and dragging feels right](prs/pr-37.md): A card that an agent moves glides to its new column, and a message has an edge Rollback: turn on reduced motion; or revert
- [Settings has a list of sections](prs/pr-38.md): The sections stand on the left, and the search goes to the setting Rollback: revert; one long page returns

### Next · Setup without reading a page

wave 2; the picture is approved

- [Setup finds the repos and has a button for each open step](prs/pr-16.md): The app lists the repos on the computer, has one sign-in button per account, and no step that only shows a command Rollback: revert the one commit; setup by command stays

### Next · Reviews, and small faults

wave 3

- [Approve and comment in Sindri](prs/pr-17.md): A person approves, asks for changes and comments on lines without leaving the Reviews page Rollback: revert; the buttons open GitHub again
- [Small faults in Linear and Agents](prs/pr-18.md): Three small repairs, each its own commit Rollback: revert the one commit

### Next · Ideas from Clawban

waves 2 to 4

- [One list of what waits for you, answered there, on every page](prs/pr-20.md): Everything that waits for you is in one list. You answer it there, and you see it on every page Rollback: revert the PR; both lists are there again. Step 2 can also be hidden in Settings
- [Search finds cards, agents, pull requests and issues](prs/pr-22.md): One key finds a card, an agent, a pull request or an issue Rollback: revert the PR; the palette finds pages and actions
- [Your standing instructions](prs/pr-23.md): Write a rule once, and every agent follows it Rollback: empty both texts, or revert the PR
- [A parent card counts its subtasks](prs/pr-24.md): A parent card shows how many of its subtasks are done Rollback: revert the PR; the line is gone
- [What is due today, and boards for my projects](prs/pr-25.md): See today's issues in one view, and get an offer for a board Rollback: revert the PR; both lines are gone

### Next · Missions

wave 3, after linux L48

- [A mission has a board, and each stage a card](prs/pr-26.md): Approving a mission makes its board, with one card per stage Rollback: revert the PR; a mission is stored and has no board
- [The board and the chat of a mission](prs/pr-27.md): See a mission's waves, and talk to its agent Rollback: revert the PR; the command line stays
- [Read the plan and approve it](prs/pr-28.md): One page shows the plan, five reviews and the waves, and you approve there Rollback: revert the PR; approve from the command line
- [A mission's cards merge by one rule, and closing checks](prs/pr-29.md): A stage that you allowed merges by the step of W11, and a mission ends with two checks Rollback: set every card to needs me, or revert the PR

### Next · Pages an agent draws

after linux L51

- [An agent shows you a page](prs/pr-39.md): An agent draws a page or a sketch, and you see it in the app beside its chat Rollback: revert the PR; the stored pages stay and nobody shows them
- [Point at a part of a page](prs/pr-40.md): Press a box or a line of a page, and the agent knows which one you mean Rollback: revert the PR; you describe the part in words
- [A page as a picture on a pull request](prs/pr-41.md): A page or one part of it goes on a pull request as a picture Rollback: revert the PR; attach a file by hand

### W19 to W41: ideas from Clawban

The design of each is in [clawban.md](../clawban.md), with the changes to W7, W11 and W17.

1. W21 waits for nothing. W19 comes after W2 and linux L4.
2. W26, W27, W28 and W29 are the missions, in that order. They start after linux L48.
3. How it looks: first the shared buttons, chips and states (W30, W31). After W6 the calm card and the board's top line (W32, W33). Then W34, W36, W37 and W38. There is no W35.
4. Pages that an agent draws: W39 after linux L51, then W40 and W41.
5. **Pictures:** all are approved, except those of W28, W36, W39 and W40 and the row of a waiting message in W10. For these, post the picture first, then build. Nobody waits for a yes. W30, W31, W37 and W38 follow the approved look and need none first.

### Two sweeps at the end

- **Performance sweep.** Walk the board, a card, the settings, Home, Reviews and setup in the running app. Exit: each press answers within 100 ms, first rows show within 1 s, and every row of the table below is met. (agent default)
- **Bug sweep.** Take ten real cards from idea to shipped on both live boards. Exit: no rescue by hand in the last five, and no open wave 1 issue of ours.

## Performance: the numbers to reach

The slow server reads belong to linux. We must not make them worse, and we review the changes in our files. Targets are agent defaults.

| What | Today | Target | Where |
|---|---|---|---|
| Open a board | [#6000](https://github.com/jthorare/agentic-workflow/issues/6000): 1,181 ms median on the server | under 100 ms on the server | linux; W6 adds 5 ms at most for 200 cards |
| Press Enter in the card, text appears | [#5742](https://github.com/jthorare/agentic-workflow/issues/5742): feels unusable; measure first | under 50 ms | linux L16 |
| Wake a sleeping Mate, first output | measure first | 5 s; "Waking" shows at once | W10, linux L4 |
| A card changes state, the board shows it | measure first | under 1 s | W6 |
| Put version 4 on a board | new | under 3 s for ten workflows | W4 |
| Check the shared board before a push | new | under 10 s | W1 |
| Numbers of a week, 50,000 events | new | under 1 s | W15 |
| First found repos in setup | measure first | under 2 s ([#3049](https://github.com/jthorare/agentic-workflow/issues/3049)) | W16 |

## How each change is checked

| What | How | When |
|---|---|---|
| A card from idea to shipped | `tests/ui-checks/run-e2e.sh` with the stand-in agents, about 3 minutes | every PR that touches a board |
| One agent per card | the fake forge sends red, conflict and comment events at once | W8, then every PR on events |
| No work details | `sindri public check` in the push hook, and again by the reviewer on another computer | every push of the work team |
| Both computers | the shared board is applied on Linux and on macOS | W2, W3, W4 |
| Small windows | pictures at 1000 and 1280 px, before and after | every PR with a screen |
| Keyboard | each new screen is walked without a mouse | W5, W10, W11, W16 |
| Real use | the row "Used for real" on the card, with a link to the proof | before a PR counts as done |

## Accepted when

- When the shared board is exported, Sindri shall write only files that hold no private name, link, path or ticket key.
- If the check can't read this computer's private names, the push guard shall refuse the push.
- When a newer shared board is applied, Sindri shall keep every setting of the repo.
- If a workflow was changed on this computer, Sindri shall ask before it replaces it.
- When an event names a pull request that no card here holds, Sindri shall start no agent.
- When checks turn red on a card's pull request, Sindri shall tell the agent of that card and start no second one.
- While no step agent runs, Sindri shall send typed text to the card's own Mate.
- When the owner answers a waiting question through the Mate, Sindri shall move the run on with that choice.
- If the owner did not type after the question came, Sindri shall refuse an answer from the Mate.
- Where a board says Ask me, Sindri shall merge only after the owner pressed Merge or dragged the card to Done, for that exact version.
- If the review or the tests are not done when the owner drags a card to Done, Sindri shall not merge and shall name the reason on the card.
- When a stage starts, Sindri shall give it the result of the stage before.
- When a merged commit is in a good version, the card shall say Shipped.
- The board, the panel, the sidebar and the phone shall show the same word for one card.

## What can go wrong

| Risk | What we do |
|---|---|
| A work detail gets into git history | private folder first, six rules, push hook, second computer, one reading by the owner |
| The real board leans on habits of the work repo | such lines become a setting or go; W3 proves the board on this repo |
| Linux L4 is late | W1 to W7 and W13 to W15 go on; red checks are covered by the pushed branch |
| Two teams change board files at once | linux touches them only for its seams, and we review those PRs |
| The Mate takes a sentence for an answer | the choice must exist, approvals need the button, and the card keeps the sentence |
| A merge alone breaks main | the exact version is reviewed, built and tested; the loop on linux names a break; then the board asks again |

## No open question for the owner

The owner answered all questions on 2026-12-23, also the one of #5222: a board that is set to merge alone may take its pull requests out of draft itself (W11). One step still needs the owner: reading the first cleaned board before it is pushed. A new question goes here with a suggested answer.

## Decisions of the owner that we build on

D1 Three teams by area. A fault in another area becomes an issue for that team.

D4 The step's agent has the card's terminal. Otherwise the same place goes to the card's own Mate. It merges alone only where allowed, and asks before deploying, deleting, extra spend or writing to people outside.

D5 Merge fast, repair after. Plan as if GitHub's checks don't exist.

D6 The real board workflows come into this repo, cleaned. This is our first step.

D7 Order: daily annoyances, automatic updates, roadmap.

D8 Linux and work each keep a live board for this repo.

D9 A picture of each new or changed screen is posted before it is built. Nobody waits for a yes, and the owner can object at any time (replaced on 2026-12-23).

Answer 5 The owner reads the first cleaned board before it is pushed.

Answer 6 A newer shared board waits for a click.

Answer 10 A drag to Done merges the pull request without another question. The usual checks still apply. If the review or the tests are not done, it does not merge and says why.

Answer 11 A card's Mate may answer review comments on its own pull request, about any change in it.

No keys A good version is a plain git tag of linux. Nobody signs anything.

Merge alone A board or card set to merge alone takes its pull request out of draft itself, after all checks passed (#5222).

Pictures 01 to 17 and [the review without GitHub](mockups/review-pull-request.png) are approved and may be built as drawn. The tops of the columns are plain, as in [17](mockups/17-plain-columns.png), also where an earlier picture has colours.

Merge yes For a merge only the owner's own yes counts, in the app or on the paired phone. The answer of an agent session never does (W11).

Pages of agents Blocks only: text, tables, checklists and diagrams. No HTML with scripts for now (W39, 2026-12-23).

Home opens as the list of what waits, for everybody (W20).

Lead Shipped, for this repo, means that a good version of linux holds the commit. The lead decided this, not the owner.

Rule one Every team uses the app to build the app.

D1 to D9 are shortened from the confirmed plan, the answers from the owner's two replies of 2026-12-23. Everything else on this page is an agent default.

## How this packet grows

1. **A new issue** gets one team label. If it stops daily use, it goes to the top of wave 1. Otherwise it waits in wave 4.
2. **A new PR** takes the next free key, W42 on. Add `prs/pr-NN.md` with the same rows, then build the pages again.
3. **A seam** changes only in `seams.md`, in a PR that the teams named there have answered.
4. **A shared board** gets version plus 1 at the merge, with one line in its `CHANGES.md`.
5. **A done card** keeps its file. The row "Used for real" gets a link to its proof.
6. **Each Monday** the team reads its five numbers and moves what hurts most to the top.

Shared files: one table for all three teams. The full copy is in [seams.md](seams.md). These are the rows we touch most.

| File | Rule |
|---|---|
| `Features/Boards/**`, `Ui/**/Board/**`, `templates/**`, `docs/workflows/**` | ours; linux touches them only for its seams, in a PR we have seen |
| Ledger migrations, view version, API version | the merger takes the next number at the merge |
| Golden files | take main's file and generate again; never merge by hand |
| `SindriJsonContext.cs` | closed after linux L0; ours is `SindriJsonContext.Boards.cs` |
| `Ui/**/Terminal/**`, `Workflows/**`, `Infrastructure/Launch/**` | linux; send an issue |
