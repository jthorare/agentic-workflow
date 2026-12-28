# The boards' end-to-end check

`tests/ui-checks/board-e2e.sh` is the regression check of the boards against the real binaries. It starts `sindri serve` with its Temporal dev
server, opens `sindri-ui` under its own Xvfb with the UI driver on, and drives the app with `aw-ui-driver` (`docs/csharp/ui-driver.md`).
The forge is the file-backed fake and the agent sessions are fixture files. The check calls no GitHub, Linear or model API and spends nothing.
It drops the caller's keys, points Jev at a dead loopback port and puts stubs of `codex`, `cursor-agent`, `agy`, `claude` and `gh` first on
`PATH`. Each stub writes its call to `cli-calls.txt` in the run's output folder and exits 1, so no real CLI runs.
Two parts of a map build send prompts to the first agent CLI that answers: the cleanup of the map's proposals, and labeling. No profile key turns the
cleanup off. So the check pauses the service `context-map-refresh`, which starts those builds every minute, before anything else runs. It also sets
`context.labeling.enabled: false`. The suite imports its map, so it needs no build.

It is a heavy-lane check. A lane lead or the owner runs it by hand on their own box. No CI job runs it (`.agents/rules/csharp-testing.md`, "Lanes").

## Run it

```bash
tests/ui-checks/run-e2e.sh --build            # build the four debug binaries through heavy, then one run
heavy tests/ui-checks/run-e2e.sh      # hold a slot of the heavy-job lock for the run (the rule on a shared box)
tests/ui-checks/run-e2e.sh --runs 3           # three runs in a row, each with its own home, display and output folder
tests/ui-checks/run-e2e.sh --out <dir>        # keep the screenshots, logs, pids.txt and results.txt under <dir>/run-<n>
```

`run-e2e.sh` is the only way to run the check. It wraps the check in `scripts/run-test-guard.sh`, so a run that passes the time limit is stopped
(exit 124). Never run `board-e2e.sh` bare and never under `xvfb-run`.

A run takes about 3 minutes. It prints one line per check, then one line per process it started, then the result line:

```text
PASS c1 the six columns
...
7 passed, 0 skipped, 1 failed
gone 426896 sindri serve
gone 427235 temporal server start-dev
gone 436840 Xvfb :90
gone 436906 sindri-ui
run 1: exit 1 in 192s, 10 process(es) recorded, none left (output in <dir>/run-1)
```

| Exit | Meaning |
|------|---------|
| 0 | Every check passed and no recorded process is alive |
| 1 | A check failed; its `FAIL` line says what the screen or the API showed |
| 2 | The setup broke (a fixture step, a missing binary) or the arguments are wrong |
| 3 | A recorded process outlived its run (`ALIVE <pid> <what>`) |
| 124 | The guard stopped the run at the time limit |
| 137 | The check was killed outright; `run-e2e.sh` still lists its processes and removes its scratch folder |
| 130, 143, 129 | INT, TERM or HUP stopped it; the run's processes are stopped and still listed |

## What it checks

Each check uses its own card, so one red check does not hide the next. Each check reads the screen and the API.

| Check | Behavior |
|-------|----------|
| `c1` | The board that `sindri board create` makes shows six columns in order: Backlog, To Do, In Progress, Drafts, In Review, Done |
| `c2` | A card's primary quick action, clicked five times, walks the card through the six columns in order |
| `c3` | With Auto-move on and two `enter` bindings, a card that enters To Do ends in Drafts: each workflow's success moves the card on |
| `c4` | "Pause automation" sets Hands-off; the card then enters a bound column and no workflow starts for it; "Resume automation" clears it |
| `c5` | A `board_settle` run for a card whose pull request merged moves the card to Done and archives it; the board stops showing it |
| `c6` | Work, Wall shows the fixture's 8 panes; "Waiting only" leaves the 2 asking panes; the filter leaves the pane it names |
| `c7` | Reviews lists the fixture's open pull requests and not the merged one; opening a row shows the review page with its changed file |
| `c8` | The stubs of the agent CLIs and `gh` got serve's three model-list probes and no other call, read when no job runs any more; the services `context-map-refresh` and `context-concept-scan` are paused |

The views have no automation ids. The check finds controls by the `x:Name` or the automation name that the driver reports.

- By `x:Name`: `BoardSidebarBoards` and `BoardName` (setup), `WallSummaryText` and `PaneTitle` (`c6`), `ReviewsSubLine`, `ReviewDiffFile` and
  `ReviewPageRoot` (`c7`).
- By automation name: a column ("To Do, 3 cards"), a card (its title), the buttons, switches and boxes the checks click.

After a rename the check that uses the name fails. Its `FAIL` line says what the screen showed, not which name is missing, so look the name up here.

## How it cleans up

`tests/ui-checks/e2e-lib.sh` keeps a ledger, `pids.txt` in the run's output folder: one line per process with its pid, its start time in clock
ticks and what it is. Serve and Temporal come from the home's `control.json` after each start, the app from the driver's handshake file, the
Xvfb from `xvfb-lib.sh`. A scan of `/proc` adds every process that carries the guard's token or the run's `AW_SINDRI_HOME`.

At exit, and on INT, TERM and HUP, the check stops the app, runs the fixture's `down`, stops what still names the home and stops the Xvfb.
The guard then sweeps by its token. `run-e2e.sh` reads the ledger afterwards and prints `gone` or `ALIVE` per line. A pid counts as alive only
when its start time matches, so a later process with the same pid is not blamed.

`BOARD_E2E_FAIL_AT=c2` fails that check on purpose. It is the way to see a failed run clean up. `BOARD_E2E_KEEP_HOME=1` keeps the scratch folder
for a look after a red run, and prints its path.

A run removes one folder only: the one it made itself. `run-e2e.sh` makes it, and the home, the sessions copy and every other temp file are in it. Its
path stays in the script's memory, and no file lists it. The folder holds a marker file, `.board-e2e-run`, with a random token of this run. A folder
without that token stays, so a home that an older run kept is safe.

## The merged pull request

`board_settle` acts only when Sindri's stored GitHub records say the card's pull request merged, and only when the GitHub source is trusted.
`scripts/sindri-ui-fixture.sh reviews merged <N>` sets that up on the fixture home with no network call:

1. It marks the stored record of `acme/api#N` merged.
2. It names a token word for the profile's GitHub source and points the source at `127.0.0.1:9`, where nothing listens.
3. It sets the `index-sync` service to tick every 24 hours and pauses it, so no sync runs and fails during the check.

## Extending it

Add a function `c<N>_<name>` that returns 1 after `miss "<what the screen or API showed>"`, and one `check` line at the end of
`board-e2e.sh`. Wait with `wait_until <seconds> <command>` or the driver's `wait-for`; a fixed `sleep` is not allowed. Then prove the check can
fail: break the behavior in your tree, rebuild, see the `FAIL` line, restore.
