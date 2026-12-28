# The iPhone app becomes a tool for every day

The phone app runs on the owner's iPhone, and no newer build gets there by itself. The mac team sees only sample data, and 9 daily annoyances are open.

We use it for our own work, fix what stops us, and let the Mac publish the newest main by itself.

- **14** new PRs, after the check #6073
- **19** issues we own, sixteen with a PR
- **11 s** of waits today before the phone dials again on a new network
- **4 s** from unlock to live content (agent default)

![the Mac builds and tests the newest main and sends it through TestFlight to the iPhone; faults found by use become fixes on main](diagrams/overview.svg)

**Open decisions**

None. The owner approved the pictures and answered every question. See [Decisions](#what-the-owner-decided).

## We build the phone app with the phone app

This comes first because the owner made it rule one (owner decision, D2). It is also our plan to show that the work pays off. The bet: when the mac team does its own work in the phone app, it finds what stops the owner before the owner does.

One worked example. On Tuesday we claim an issue on its card in the simulator. The test Sindri's stand-in agent asks something, and we answer in Needs You. The keyboard hides the Send button. That is a `[fault]`, on top of our list on Wednesday.

| Real work | Screen | From | Build | What stops it today |
|---|---|---|---|---|
| Look at each phone change after its merge | Every tab, in the simulator with sample data | Now | newest main | Nothing |
| Claim, news and done for each of our issues | Boards and the card page, in the simulator | The day M2 is merged | newest main | The simulator app knows only sample data |
| Tell an agent what to do next | Card page, on the iPhone | The TestFlight build with M6 | TestFlight | Typing works only while an agent waits (#6030) |
| Watch an agent work | Wall, on the iPhone | Now; readable after M7 | the build on the owner's phone | Text is fixed at size 11 (#5946, #5962) |
| Answer a question away from the desk | Needs You, on the iPhone | Now | the build on the owner's phone | A fix reaches the phone only by hand (#6027) |
| Notice a question with the phone in the pocket | Lock screen | The build with M10 | TestFlight | Nothing is sent while the app is closed |
| See how much usage is left | Usage | Now | the build on the owner's phone | Sindri's own sessions are missing (#5953) |

### Five numbers, each Monday

| Number | What counts | Source | Today | Target (agent default) |
|---|---|---|---|---|
| Work items done through Sindri, and outside | Merged PRs of the team that have a card, against all merged PRs whose text starts with `Team: mac` | `gh pr list` for all; the board's cards with a pull request for the first number | measure first | week 4: 7 of 10 |
| Rescues by hand | Times somebody had to restart, repair or go around Sindri to finish a work item | `[fault]` issues of the team with the word `rescue` in the first line of the steps | measure first | half of week 1 by week 4 |
| Faults found by use | `[fault]` issues whose first line names the mac team | `gh issue list` by label and text | measure first | at least 5 a week; 0 means nobody used it |
| Of those, fixed | The same issues, closed | the same list, state closed | measure first | 8 of 10 within 14 days |
| Time from found to fixed | Median of `closedAt` minus `createdAt` | the same list | measure first | daily annoyances under 2 days |

Sindri has no report for these yet. We draw one line per number over the weeks, with a mark at the target. Values stay outside the repo, except the weekly comment on the Main issue.

### The two queries read only, GitHub

```text
# read only; run by the mac team on Mondays, numbers go to the Main issue
SINCE=<date seven days ago>
gh pr list -R jthorare/agentic-workflow --state merged --limit 200 \
  --search "merged:>=$SINCE \"Team: mac\" in:body" --json number,mergedAt
gh issue list -R jthorare/agentic-workflow --state all --limit 200 \
  --search "created:>=$SINCE \"[fault]\" in:title \"Team: mac\" in:body" \
  --json number,title,createdAt,closedAt
```

## Five gaps between a demo and a daily tool

The app has five tabs on main: Boards, Needs You, Wall, Mate and Usage. It connects to a computer through ssh. These gaps are what a day of real use hits.

| Gap | Today | Closed by |
|---|---|---|
| Card's own Mate | Replies only while an agent waits | M6 |
| Usage | On main, with what is left of Codex. What is left of Claude (linux, #6056) and Sindri's own sessions are missing | M14 |
| Notifications when closed | Nothing exists | M8, M9, M10 |
| Reconnect after a lock | Works. Up to 11 s before it even dials | M5 |
| Update of the computer | Gives up after about 30 s | M11 |

## Eighteen issues, sixteen of them with a PR

Nine are daily annoyances (wave 1), and two are wave 2: the release itself, and the port that is still opening. We own no roadmap epic of wave 3. Seven are later (wave 4), and two of those have no PR here yet: [#6039](https://github.com/jthorare/agentic-workflow/issues/6039) and [#6068](https://github.com/jthorare/agentic-workflow/issues/6068). Check requests come on top, and a Mac session answers them. For linux we also run the Mac proof of #5620. #5972 is work's, and M6 repairs its phone half.

| Issue | What | Where it goes |
|---|---|---|
| #4921 | The phone epic | the M PRs up to M13 |
| #5668 (wave 4) | The Mate on the phone | The Mate and its chat are on main. Left: usage questions, M14 |
| #5946 | Terminal buttons ignore the text size | M7 |
| #5962 | Design findings, third check | M7 |
| #5935 | Design findings, second check | M7 |
| #6027 (wave 2) | TestFlight gets the newest main by itself | M1 |
| #6055 (wave 2) | The phone says when Sindri's port is still opening | M11 |
| #6045 | Tab bar and banner colour stop short of the edge | M7 |
| #6035 | Design findings of the check at 4e27e631 | M7 (the keys), M6 (the rest) |
| #6008 | Fit to phone looks on and does nothing | M7, with the flag from linux L16 |
| #5883 | Design findings, first check | #6043 is on main; what is left goes to M7 |
| #5959 (wave 4) | The solution build leaves out the phone's Linux stand-in. CI builds it in a step of its own since #6046 | M12 |
| #5866 | Flaky phone test on macOS | M12 |
| #5879 (wave 4) | Green check requests have no taker | M3 |
| #5944 (wave 4) | The phone reads refusal words | M6, with the code from work W6 |
| #5953 (wave 4) | Usage misses Sindri's own sessions | M14, this part after linux L22 |

## First what stops daily use, then the rest

### First job: the check [#6073](https://github.com/jthorare/agentic-workflow/issues/6073)

The Mate chat is on main, the server's part (#6053) and the phone's part (#6072). Nobody has seen it on a Mac yet. The check asks for a build of 3b62b73528 and a look at the Mate screens, with sample data only. A fault it finds becomes an issue. Then comes [#6075](https://github.com/jthorare/agentic-workflow/issues/6075), which repairs two small flaws of the chat. It is on main at `28c8e1a168`. Look on the Duo at three things: the Return key of the iPhone's own keyboard in the chat box, "Show all" at the end of the chat (the page must not jump), and how the longer sentence about a Mate from before a restart wraps.

### When the phone code changes hands

That moment has come: linux's phone PRs are on main. Every phone file is ours now, and so are `scripts/ios-*` and `scripts/mac/`.

![Order of the PRs: M1, then M8 to M10; the check #6073 first, then M6, M7 and M13; M6 also waits for linux's routes; M14 waits for linux L26 and M15 for work W39](diagrams/pr-dag.svg)

*M2, M3, M5 and M12 wait for nobody. M11 waits for linux L10, and M14 for linux L26. M15 waits for work W39.*

### Fourteen new PRs

There is no M4. Its work is part of M1, and the other PRs kept their numbers.

### A · Use the app every day

first, in this order

- [M1 The Mac publishes the newest main](prs/pr-01.md): The iPhone app updates itself from the newest main that builds on the Mac and passes the phone tests there Rollback: revert the PR; the release waits for GitHub's check again, and builds already in TestFlight stay
- [M2 A test computer for the phone in the simulator](prs/pr-02.md): The mac team uses the phone app on its own board every day, against a test Sindri on the same Mac Rollback: revert the PR and run the stop command; it removes only the test folder it made
- [M3 Claims and news for three teams](prs/pr-03.md): One command tells a team what is new for it and who holds which issue Rollback: revert the PR; the old watcher is untouched, and the protocol works by hand
- [M5 Back at once after a lock or a new network](prs/pr-05.md): After unlocking, the phone shows live content fast, also when the network changed Rollback: revert the PR; the phone reconnects by the old waits
- [M6 The card's own Mate on the phone](prs/pr-06.md): The card page talks to the agent of the card at any time, and says in words what happens after a restart Rollback: revert the PR; the card page goes back to replies that need a waiting agent
- [M7 A terminal you can read and use with one hand](prs/pr-07.md): Terminal text and buttons follow the phone's text size, and the keys take one row Rollback: revert the PR; the terminal looks as today

### B · The phone tells you

the owner said yes (D9)

- [M8 The release keeps the app's rights](prs/pr-08.md): The TestFlight release can ship an app that may receive notifications Rollback: revert the PR; the release refuses an app with rights again, as it does today
- [M9 The phone asks for notifications and tells its computers](prs/pr-09.md): You can turn on notifications for each computer, and that computer remembers where to send them Rollback: revert the code but keep the ledger migration; the three columns stay, unread
- [M10 Sindri sends a notification when it needs you](prs/pr-10.md): A question reaches the closed phone within seconds, and a tap opens it Rollback: turn the switch off, or revert the PR; the phone then shows questions only when it is open

### C · It stays up and stays true

wave 3

- [M11 An update of the computer doesn't end the phone's work](prs/pr-11.md): While Sindri updates itself, the phone waits and says why Rollback: revert the PR; the phone shows 'Sindri isn't running' after about 30 seconds, as today
- [M12 Phone tests that tell the truth](prs/pr-12.md): A change that breaks the phone turns red on Linux, and a shaky test holds Rollback: revert the PR; the extra build step in CI comes back with it
- [M13 The browser page looks right in Safari on the Duo](prs/pr-13.md): The page at /app uses the Duo's two screens and stays clear of the clock column and the keyboard Rollback: revert the PR; the page keeps its plain layout
- [M14 Out of usage: decide from the phone](prs/pr-14.md): Answer from the phone when an agent is out of usage and Sindri can't switch by itself Rollback: revert the PR; the phone shows usage and offers no action
- [M15 Read an agent's page on the phone](prs/pr-15.md): A page that an agent drew opens on the phone, to read only Rollback: revert the PR; pages show on the computer only

### Roadmap (#5261)

We own no PR of the roadmap. When linux or work ships one with a screen, we add one M PR for the phone, after its picture is posted. Nobody waits for a yes.

### Look and layout, the phone's side

work builds a shared base for the look of Sindri in wave 2: type scale, spacing, chips, and the empty, loading and error states. We take the phone's side of it. The owner approved the look (#6076). Our cards follow when work's W30 and W31 are on main. Pictures before and after, at the same size, prove each PR.

## The app is on the owner's phone; the next build should come by itself

A fault from the owner's own phone came in on December 23 (#6034), so a build runs there. How it got there isn't written down. The first upload reached Apple, and Apple refused only the encryption answer. #6006 repaired that and is on main. So the first command is a dry run. It prints every gap and uploads nothing. The encryption answer is a legal statement, so only the owner gives it.

| # | Step | Who | State |
|---|---|---|---|
| 1 | Run `ios-release.sh --dry-run`. #6006 and #5993 are on main | mac team | to do |
| 2 | Set `ITSAppUsesNonExemptEncryption=ask` in the private settings file | **owner** | after 1, unless it is set |
| 3 | Merge M1: the newest main, without GitHub's checks | mac team | after 1 |
| 4 | Publish once by hand | **owner**, on the Mac | after 2 and 3 |
| 5 | Answer Apple's encryption questions for that build | **owner**, in App Store Connect | after 4 |
| 6 | Install that build from TestFlight, answer one question | **owner** | after 5 |
| 7 | Install the hourly run | **owner**, on the Mac | after 6 |

After M1 the Mac just publishes. Once an hour it takes the newest main, builds it and runs the phone tests. If both pass, it uploads the build. It waits for no other team and for no check on GitHub. Only Apple's own app signing stays, because no upload works without it.

### When the release uploads nothing four cases, and the status command names the reason

- Nothing new: the newest main is already in TestFlight.
- Nothing in the app changed since the last build (`ios-ship-paths.mjs`).
- The iPhone build or a phone test failed. The next hour tries again. After 3 failures of one commit it waits for a newer one.
- A setting, the key file or the sandbox isn't right. Then it doesn't even build.

## One box on the card, whoever is working

The box on the card page always works. The server decides who gets the text. The phone never guesses: it reads the card's seat and shows the shared words.

![Text goes to the step's agent, to the card's Mate, or starts the Mate; a refusal keeps the text](diagrams/card-talk.svg)

![A step's agent works](mockups/A1-step-runs.png)

*A1 · A step's agent works · approved*

![The card's Mate](mockups/A2-cards-mate.png)

*A2 · The card's Mate · approved*

![After a restart](mockups/A3-continuing.png)

*A3 · After a restart · approved*

### Calls and fields linux/seams.md, seams 1, 2, 4

Read `agent` of `GET /sindri/board-cards/{card}`: `state`, `route`, `refusal`, `recovery`. `route: reply` uses today's reply. `route: wake` calls `POST /sindri/agents/wake` with `source: phone` and a new `requestId` per text. A lost answer is sent again with the same id.

## Two waits make the return slow, not missing code

The app closes its links when it locks and dials again after the unlock. After a short absence it asks through the old tunnel first. When the network changed, that question waits up to 10 s. Then the link waits 1 s and dials.

Example: you leave the house and unlock on the mobile network. Today the screen says 'Reconnecting' for at least 11 s. With M5 a second dial starts after 1.5 s (agent default).

![Before: ask, wait 10 s, wait 1 s, dial. After: ask, dial at 1.5 s, first answer wins](diagrams/reconnect.svg)

## The closed phone says that a question waits, and nothing else

The phone gives each computer its Apple address. The computer sends a short message when a question waited 20 s (agent default). You turn it on per computer. A tap opens Needs You after the app's lock.

![The phone gives its address, an agent asks, Sindri tells Apple, the phone shows it, the owner answers](diagrams/push.svg)

Storage: three new columns on the table `paired_devices`: `push_token`, `push_environment` and `push_given_at` (when the device gave the address). A device has one address, so a new table would add nothing.

| Device | Address | Kind | Revoked |
|---|---|---|---|
| Phone | 9f3c… | production | no |
| Laptop | none | none | no |
| Old phone | none | none | Dec 20 |

The key from Apple is a file only the owner's user can read, in Sindri's home on that computer. It is never in the repo, a log or a status.

## A routine with fifteen lines, not a list to forget

Some things a simulator can't show: Touch ID, a sleeping app, a real network, the fold and a finger. The owner does five checks in about 3 minutes on the build that they install, at most once a day, and ten more once a week or after an iOS update. All counts are agent defaults.

![Who checks what: each build, each day, each week, after an iOS update](diagrams/routine.svg)

| # | When | Check | Who |
|---|---|---|---|
| 1 | each build | Install over the old app: computers and keys are still there | owner |
| 2 | each build | Lock for 6 minutes, unlock with Touch ID, tap a card: live content | owner |
| 3 | each build | Answer a real question; the agent goes on | owner |
| 4 | each build | Open a live terminal and type one line | owner |
| 5 | each build | Send a line to the Mate with the Return key | owner |
| 6 | each week | Wi-Fi off while a card is open, then on again | owner |
| 7 | each week | Lock 1 minute on Wi-Fi, unlock on the mobile network | owner |
| 8 | each week | Fold and unfold with half a sentence typed: the text stays | owner |
| 9 | each week | Hold the open phone upright: nothing under the clock column | owner |
| 10 | each week | Swipe through old lines in the Wall; the last line isn't cut | owner |
| 11 | each week | A notification arrives with the app closed; a tap opens Needs You (after M10) | owner |
| 12 | each week | App switcher shows the cover and no content | owner |
| 13 | after an iOS update | Largest text size on Boards, Needs You and the terminal | owner |
| 14 | after an iOS update | Pair a new computer with a password, then remove it | owner |
| 15 | after an iOS update | `/app` in Safari through a tunnel app | owner, if wanted |

### Real Rex, each week on a Mac

- `rex ls --json` with no session open gives an empty list, not an error.
- Open in Rex shows the right session, with Remote Control off and on.
- A Mate message through `rex send` arrives once.
- Typing from the phone into a Rex block arrives, and the block keeps its size.

We open one issue per build with these lines. A line that fails becomes a `[fault]`. A line that held for ten builds moves from 'each build' to 'each week'. Each fault that only a real phone could show adds a line.

### Checks of the Mac box and the release sandbox docs/ios/setup.md, 'Only a Mac proves it'

They stay in `docs/ios/setup.md`. Run them after a macOS update and after each change of `scripts/mac/` or `scripts/ios-*`.

## The owner approved all pictures

A screen that is built differently gets a new picture, posted first. Nobody waits for a yes. The rest of the pictures are on the product page.

![Terminal, larger text](mockups/B1-terminal.png)

*B1 · Terminal, larger text · approved*

![Turn notifications on](mockups/C1-notifications.png)

*C1 · Turn notifications on · approved*

![The computer updates](mockups/D1-updating.png)

*D1 · The computer updates · approved*

## Measure first with M2, then hold these numbers

Targets are agent defaults. The performance sweep at the end reads the first table.

| What | Today | Target | PR |
|---|---|---|---|
| Unlock to live content, same network | measure first (M2) | 2 s, 19 of 20 | M5 |
| Unlock to live content, other network | 11 s of waits before the dial, from the code | 4 s, 19 of 20 | M5 |
| Cold start to the board | measure first (M2) | 3 s on the real phone | M5 |
| Tap to first response | measure first | 100 ms | all |
| Open a card, connected | measure first | 1 s | M6 |
| Text sent to first change on screen | tabs read again after at most 5 s | 1 s | M6 |
| Question to notification | does not exist | 20 s wait, then 10 s, 9 of 10 | M10 |
| 'Access ended' after a revoke | 1,745 ms on a busy box | 2 s | holds |
| Merge on main to TestFlight build | measure first | 2 h | M1 |

| Check | When | To reach |
|---|---|---|
| Phone unit tests | each PR, beside the merge | 0 failed; a new behaviour starts red |
| Walk in the simulator, 13 screens | after each merge in a phone folder | each screen looked at, 0 clipped texts |
| Sizes | each changed screen | 381, 669, 866 and 951 points wide, text at 1 and 1.5 |
| Real connection | each change of the link | 20 returns, 20 reconnects |
| Shaky tests | M12 | 200 runs, 0 failed |
| Release script | each change of it | all cases of `ios-release.test.sh`; 182 passed on PR 6006 |
| Real phone | the routine | a failed line is a `[fault]` the same day |

## One owner or one rule per file

The original is `linux/seams.md`, section 8. This copy must stay the same.

### The table 20 rows, the same in all three packets

| File | Owner | Rule |
|---|---|---|
| `Infrastructure/Ledger/Migrations/00NN_*.sql` | the merger | Work with the name `00NN_<topic>.sql` in the PR text. Take the next free number only in the last commit before the merge. After the merge the file never changes, comments included. |
| `Core/Views/ViewSchema.cs`, `ViewRowShapeTests.cs` | the merger | Take main's number plus 1 at the merge. Never two version steps in one PR. |
| `*/PublicAPI.Unshipped*.txt` | nobody | In `Aw.Sindri.Core` and `Aw.Sindri.Features`, a new line goes into your team's file: `PublicAPI.Unshipped.Engine.txt` (linux), `PublicAPI.Unshipped.Boards.txt` (work), `PublicAPI.Unshipped.Remote.txt` (mac). Merged by union. After a merge of main, build and fix what the analyzer names. |
| `Host/SindriJsonContext.cs` | linux | Closed for new types from L0 on. New types go in the context of your area: `SindriBoardsJsonContext.cs` (work), `SindriRemoteJsonContext.cs` (mac), `SindriEngineJsonContext.cs` (linux). Until L0 is merged: linux only. |
| `Core/Events/EventCatalog.cs`, `Core/SindriErrors.cs`, `Host/Mcp/FencePlan.cs`, `Ui/ViewModels/Labels.Actions.cs`, `Host/Commands/Usage.cs` | linux | Add your lines in a partial file of your area. If the class has none, make one. Touch the main file only with one line. |
| `SindriApiContract.cs` | the merger | Take main's version plus 1 at the merge. |
| Goldens (`commands/catalog.json`, `workflows-blocks/listed.json`, `tools-list/default.json`, `allowed-routes.txt`) | the merger | Never merge by hand. Take main's file, run with `AW_GOLDEN_UPDATE=1`, read the diff. |
| `src/Sindri/aot-smoke/expected.txt` | linux | Others change only the line their PR causes, and say so in the PR. |
| `docs/csharp/sindri.md`, `sindri-graph.md`, `sindri-launcher.md` | linux | Others put new text in their own page and add one link. |
| `docs/workflows/**`, `templates/workflows/**`, `Host/Catalog/BoardRows.cs`, `Features/Boards/**`, `Ui/**/Board/**` | work | Linux touches them only for seam 1 to 5 and for `stock/main-red.yaml`, in a PR that work has seen. |
| `Aw.Sindri.Host/Remote/**`, `Core/Remote/RemoteScope.cs` | linux | `mac` may add the rows `PUT` and `DELETE /app/push`; a device changes only its own row. Linux reads that PR. |
| `Features/PhonePush/**`, `Infrastructure/PhonePush/**` (new) | mac | Two nullable columns on `paired_devices` are fine. The migration follows the first row of this table. |
| `BoardSignature.cs` | work | A new card field must be added here, with a test. A field that is missing here stays old on the screen. |
| `docs/ios/**`, `Ui.Phone/**`, `Ui.iOS.Host/**`, `scripts/ios-*`, `scripts/mac/**` | mac | - |
| `Ui/**/Mate/**`, `Ui/**/Terminal/**`, `Workflows/**`, `Features/Launching/**`, `Infrastructure/Launch/**` | linux | - |
| `AGENTS.md`, `docs/testing/bash-suites.md`, `.env.example` | nobody | One new line beside its neighbours. Never reflow. |
| Service registration files | nobody | One new line at the end of your area's block. |
| `deps.yaml`, `packages.lock.json` | the merger | Take main's file and generate again. |
| `global.json`, `Directory.Packages.props`, `.editorconfig` | linux | Ask first. |
| `scripts/install-cs.sh`, `setup.sh`, `.github/workflows/**` | linux | Ask first. `ios-*.yml` is mac's. |

## Six failures, and what then happens

| Failure | What happens | Who notices, or the way around |
|---|---|---|
| Apple refuses the app or a build | The log keeps Apple's words. The build before stays in TestFlight for 90 days. | The owner sees it in `status` |
| Main fails on the Mac for days | No new build. The old app keeps working. | `status` names the error; the Mac session writes `broken` or `red` on State of main |
| Rights get lost at signing (M8) | The release stops before the upload. | M9 and M10 wait; the app ships without them |
| The Mac is off | No checks and no releases. Phone PRs still merge after the build, and their checks wait. | protocol, section 5 |
| Linux and mac change one phone file | The second merge does the work twice. | The handover rule below |
| The phone is lost | The app lock holds. Revoke ends its access and its notifications. | `sindri remote revoke` |

## Thirteen rules a test can check

- When main has a new commit that changes the app, the release shall build it, run the phone tests and upload it. (M1)
- If the build or a phone test fails, then the release shall upload nothing and say why. (M1)
- When the phone is unlocked and the old tunnel gives no answer within 1.5 s, the app shall dial a new one. (M5)
- While no step's agent runs, the card page shall send typed text to the card's Mate. (M6)
- If a message can't be delivered, then the card page shall keep the text and say why. (M6)
- While Sindri recovers a step, the card page shall not show it as failed. (M6)
- The terminal shall keep every key at least 44 points high. (M7)
- If a right is missing in the exported app, then the release shall stop. (M8)
- When a phone is revoked, the computer shall forget its notification address in the same step. (M9)
- When a question has waited 20 s without an answer, the computer shall send one notification. (M10)
- The notification shall hold no name of a repo, a card, a computer or a question. (M10)
- While the computer updates, the app shall keep the open page and the typed text. (M11)
- If a phone asks to buy usage, then the computer shall refuse. (M14)

## What the owner decided

D1 The mac team owns the iPhone app, the look of `/app`  on the iPhone, the TestFlight release and checks on real devices.

D2 Every team uses the app to build the app. It outranks the order of the roadmap.

D3 The Mac just publishes: the newest main that builds there and passes the phone tests. It waits for no mark from linux. Plan as if GitHub's checks don't exist.

D4 A card's chat goes to the step's agent while it runs, otherwise to the card's own Mate, which is always there.

D5 Every new or changed screen gets a picture that is posted before it is built. Nobody waits for a yes, and the owner can object at any time (replaced on 2026-12-23).

D6 Signing, uploading, keys and settings need the owner in that machine's session.

D7 A phone does not buy more usage for now.

D8 The app in the Mac's simulator may connect to a separate test Sindri on the same Mac: its own folder, no real agents, no spending, no owner token.

D9 Notifications may go through Apple, only from computers the owner chooses. The text only says how many questions wait. The owner makes each Apple key.

D10 The browser page is for laptops. Nothing is added for the iPhone. M13 therefore changes only its style, as in picture E1.

D11 All 13 pictures are approved. The owner's words: 'yes that looks good to me'. In the evening a new picture of "Out of usage" replaced F1, also approved. A second one shows the same page while one agent has room. The owner saw that one and didn't answer. Post it with the choice, then build it.

## New work finds its place without a meeting

1. A new phone, release or real-device issue gets the label `team:mac` and a row in `ownership.tsv`. We claim it by the protocol.
2. It joins an existing PR when it changes the same file and the same screen. Otherwise it gets the next key, M15 and up, as a new file in `prs/`.
3. Faults from daily use go before everything that isn't built yet.
4. A seam changes only in its own file: `linux/seams.md` or `work/seams.md`. We ask with an issue titled `[seam] <name>`.
5. The 5 issues of wave 4 that this design covers are placed above. #6039 came later: the Mate chat lays out messages that are off the screen. It has no PR here yet and can start now. #6068 holds small design findings of the last check on the phone; none of them blocks.

### The two sweeps at the end

After M15 comes the performance sweep: each number above is measured in the real app and holds. Then the bug sweep: we walk every screen on the phone, and each finding is an issue with a merged fix or a written reason. The packet is done when a second walk finds nothing new.
