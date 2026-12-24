# What the owner does once, before the start

After this list the teams run on their own. It takes one sitting per computer, in this order.

## On each of the three computers

1. Sign in: `gh auth login` with the login that owns this repo, and Claude Code with this computer's account.
2. In the checkout, on the newest main, run `bash scripts/install-external-write-guard.sh`. Only a computer that never had the toolkit needs `./setup.sh` before it, because `./setup.sh` changes much more than this one hook. Do this only after the hook's exception for this repo is on main. The script brings the hook that lets a team merge and comment in this repo when nobody typed. Everywhere else it still refuses, and Linear and Slack stay blocked.
3. Turn off sleep, for the lid too.
4. Do the part for this computer below. It names what comes after step 5.
5. In a terminal, in the checkout, start the team. `tmux` keeps it alive when the window closes. The team needs a session that asks nothing, or it stops at the first question at night. Which mode that is, you choose. **OPEN, the owner is asked:** the start command gets the answer.

```bash
tmux new -s linux
claude "You lead the linux team. Read docs/teams/linux/start.md and do 'At every start'."
```

On the Mac, write `mac` in place of `linux`. On the work computer, the second line also names the team's own Sindri, for the whole session:

```bash
tmux new -s work
AW_SINDRI_HOME=~/.agentic-workflow/sindri-team AW_SINDRI_PORT=7491 AW_SINDRI_REMOTE_PORT=7492 \
  claude "You lead the work team. Read docs/teams/work/start.md and do 'At every start'."
```

Ctrl-B, then D, leaves the screen, and `tmux attach -t <team>` brings it back.

**Why Claude Code for the lead, on all three:** a team sleeps until a command in the background ends, and only of Claude Code do we know that this wakes the session. The order Gemini Neon, Claude Opus, Codex Astra holds for the steps and helpers that work's session starts.

**After a restart of the computer, or when the session is gone:** step 5 again. The handoff note brings the work back. Nothing else starts a team again.

**After a usage limit:** nobody has tried whether a team goes on by itself. Look once after the first reset. If the session stands still, choose "wait" if a menu is open, and type `go on`.

## linux

Turn off the change to another agent at a limit, because this computer has only Claude: `sindri profile set workflow.agent.switchOnLimit off`.

## mac

1. The same command as on linux, if Sindri is installed there.
2. Sign in to Xcode and to App Store Connect, and unlock the signing key for the release.
3. Answer Apple's encryption question in App Store Connect.
4. At Apple, turn on Push Notifications for the app's id (M8 needs it).

## work

1. Sign in the other agents of this computer: Gemini and Codex.
2. Write the list of names that must never reach this repo: one per line, such as the company, products, customers, people, ticket prefixes and the chat workspace. Save it outside every repo with `chmod 600`, and put `export AW_DENYLIST=file:/<full path of the list>` into your shell's profile. Without it the team pushes nothing.
3. After step 5, say in the session, yes or no: may the team switch on the changed workflows of `docs/sindri/workflows/pr-event-filters/` on your board?
4. Say there whether `event-pr-conflict` is paused. It stays paused until W8 is on main.
5. **On the first day:** read the first cleaned board and its texts. The team makes them first, so this can't be done before the start. Nothing of it is pushed before your yes, and the team builds other cards meanwhile.

The gateway (L35) is on by default here too, and the team's agents work on this repo only. In the team's Sindri, connect only the services that this repo needs.

The team runs its own Sindri here, with its own home and port. Yours, with your daily board, stays on the build that you pick.

## Later, when the team says it is ready

- If you ask for it: a small job of the system that starts a dead session again. Nobody installs one by themselves.
- On the Mac, after M1 is on main: start the first release and install its hourly run. From then on, new versions go to TestFlight by themselves. Until then nothing is uploaded, and the team goes on.
- On linux and mac, after L21 is on main: `sindri profile set workflow.agent.use claude-code`.
- For notifications (M10): make the key at Apple and put it on each computer that should send.
- For each computer whose Sindri takes over cards: allow its agents to push (`sandbox.repos.<repo>.allowPush` in the profile).
- On each computer, once, when work's W11 is on main and a test shows that an agent session never has the owner's rights (#1099, linux's L17): set the team's own board for this repo to merge alone, in the board's settings. You decided that on 2026-12-23. Until then the board asks you for each merge, and the lead may merge the team's own pull requests for this repo by hand. Every other board keeps asking.
