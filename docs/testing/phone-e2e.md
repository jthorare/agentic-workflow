# The phone app's end-to-end walk

`tests/ui-checks/phone-e2e.sh` walks the phone app against the real binaries on Linux. It pairs the app with two scratch Sindris over ssh and
opens terminals. Then it loses the connection, gets it back, and revokes the phone.

It is a by-hand check for a dev box. No CI job runs it (`.agents/rules/csharp-testing.md`, "Lanes").

## Run it

```bash
tests/ui-checks/phone-e2e.sh --build          # build the phone host, sindri and aw-ui-driver (debug), then one walk
tests/ui-checks/phone-e2e.sh --out <dir>      # keep the pictures, logs, pids.txt and results.txt in <dir>/run-1
tests/ui-checks/phone-e2e.sh --timeout 1800   # another time limit in seconds (default 1500)
```

On a shared box, run nothing heavy beside it: some steps measure time.

The walk needs a `sindri` that phones can reach, one with `sindri remote status`. With a build that has no such command, the walk checks
nothing: it prints `not run: this sindri has no remote access` and exits 5. That is not a pass. `SINDRI=<path>` names another build.

It installs nothing. It needs `Xvfb`, `bwrap`, `tmux`, `jq`, `curl`, `python3`, `ssh-keygen`, the `sshd` program, `dotnet` and the pinned Temporal
CLI (`scripts/binaries-lock.sh fetch temporal`). If one is missing, the walk names each missing program and exits 4 before it starts anything.

First it prints the commit of the checkout that holds each build: the phone app's and `sindri`'s. It can't tell a build that is older than its
checkout, so build first. Then come one `PASS`, `FAIL` or `SKIP` line per step, the measured times and the tally. The last lines name each process
it started (`gone` or `ALIVE`).

| Exit | Meaning |
|------|---------|
| 0 | Every step passed and no recorded process is alive |
| 1 | A step failed; its `FAIL` line gives the reason and the picture |
| 2 | The setup broke, a build is missing, or the arguments are wrong |
| 3 | A recorded process outlived the walk |
| 4 | A program is missing |
| 5 | Not run: this `sindri` has no remote access |
| 124 | The walk reached its time limit |
| 130, 143, 129 | INT, TERM or HUP stopped it |

## What is real and what is a stand-in

Real: the phone's screens and view models, its ssh client, the port forward, HTTP and the terminal's WebSocket, `sindri serve` with Temporal,
`sindri remote`, sshd, tmux, and the toolkit's fleet hook.

`tests/ui-checks/phone-host` shows those screens in a 390 x 844 desktop window. It stands in for what only an iPhone has: the Keychain, the Secure
Enclave, Face ID and the clipboard. It keeps them in memory and says yes to every Face ID question. So this walk proves nothing about iOS itself.

The two sessions on the Wall are shell loops with an agent's process name. No agent runs.

## What it checks

The steps run in this order. The ids are fixed, so a step keeps its id when the order changes.

| Step | Behavior |
|------|----------|
| `S1` | Face ID unlocks the app; the computer list is empty |
| `S2`, `S3` | A computer is added; the fingerprint on the screen equals `ssh-keygen`'s |
| `S4` | Always `SKIP`: password sign-in. An sshd without root can't check a password |
| `S5`, `S6` | A computer that takes only keys says so; the phone's key line signs in |
| `S7` | The phone pairs, and Sindri lists the device |
| `S8` | Boards shows a new board's cards and columns |
| `S9`, `S10` | An answer typed in Needs You reaches Sindri after a Face ID check; a tap on "yes" answers a question with choices |
| `S18` | A half-typed answer keeps its text and focus when another question arrives |
| `S21` | The open Duo (866 x 669 points) shows the list and the picked item side by side on Needs You and Boards; a half-typed answer survives opening, another pick and closing |
| `S28` | A card opens as its own page, and a move from there reaches Sindri |
| `S11` | The Wall opens the terminals of two sessions, and each shows what its session prints next. The walk finds it by a bar in a colour of its own. The step doesn't scroll back: the phone shows only the live screen |
| `S22` | A typed word reaches the session. Two lines ask first: Cancel sends nothing, Paste sends both |
| `S23` | The Usage tab names the one made-up agent that is out of usage, and when it resets. The walk gives Sindri a stand-in for `aw-meta`, so it never reads the real one |
| `S24`, `S25` | Start and Restart each ask first, and a no changes nothing. After a yes the tab shows the Mate's live terminal; a restart ends the old one |
| `S26` | The Mate ends by itself, and the tab says so and offers Start |
| `S27` | Somebody at the computer starts the Mate while the phone still asks "Start the Mate?"; a yes leaves that Mate alone |
| `S15`, `S16` | A second computer is added while the first is connected; its tabs show only its own things |
| `S17` | The app switches between the two computers 10 times and always gets to the tabs |
| `S19`, `S12` | The ssh server dies and comes back, once with a terminal open and once on Needs You; the app reconnects by itself |
| `S13` | `sindri remote revoke` ends the phone's open connections |
| `S14` | The phone says "This phone's access ended" within 3 seconds of the revoke |
| `S20` | No agent CLI and no `gh` was called, apart from serve's own model-list probes |

The Mate of the walk is a shell loop, not an agent. It runs in the walk's own tmux, and a stand-in for `rex` keeps Sindri away from the Mate you use. The four
Mate steps say `SKIP` when the phone app or `sindri` has no Mate for phones.

Two variables change the walk. `PHONE_E2E_SWITCHES` sets how often `S17` switches. `PHONE_E2E_SETTLE` waits that many seconds before the revoke, so the
phone's event stream is older when it ends.

## What it leaves alone

- **Files.** Each scratch computer has its own `HOME`, Sindri home and state folder in one scratch folder, which is removed at the end. The walk reads
  one thing from the real state folder: the Temporal program.
- **ssh.** Each scratch sshd is an ordinary process on a free loopback port. Its host key and `authorized_keys` are in the scratch folder.
- **tmux.** The sessions run in a tmux server of their own, and `TMUX` is unset. Each Sindri lists only the sessions of its own tmux folder
  (`sessions.scope: own`), so no picture shows a real session of the box.
- **The screen.** The app draws on an Xvfb of this run.
- **Accounts.** The caller's keys and tokens are dropped. Stubs of the agent CLIs and `gh` are first on `PATH`.
- **Names.** sshd sees a passwd file that calls the current user `alex`. The logs do hold real paths, so read them before you share them.

`tests/ui-checks/run-e2e.sh` does the cleanup, also after Ctrl-C, a time limit or a kill of the walk. `docs/testing/board-e2e.md` ("How it cleans up")
describes the pid ledger.
