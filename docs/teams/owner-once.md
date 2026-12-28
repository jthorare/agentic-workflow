# What the owner does once, before the start

After this list the teams run on their own. It takes one sitting per computer, in this order.

## On each of the three computers

1. Sign in: `gh auth login` with the login that owns this repo, and Claude Code with this computer's account.
2. Only on a computer that never had the toolkit: run `./setup.sh` in a checkout of this repo.
3. Turn off sleep, for the lid too.
4. Do the part for this computer below. It says when something comes after the start.
5. Start the team. Open a terminal and paste the block below. Do this only after the merge hook's exception for this repo is on main.

Put your checkout's folder into the first line, and the team's name (`linux`, `mac` or `work`) into the second.

```bash
REPO="$HOME/repos/agentic-workflow"
TEAM=linux
[ "$(gh api user --jq .login)" = jthorare ] &&
cd "$REPO" &&
git pull --ff-only &&
bash scripts/install-external-write-guard.sh --provider all &&
tmux new -A -s "$TEAM" "claude --permission-mode bypassPermissions 'Read docs/teams/$TEAM/start.md and go.'" ||
echo "Stopped. The last message above says why."
```

What the block does, in this order:

- It stops when `gh` is signed in with another login.
- It goes to your checkout. The team works in worktrees of it and leaves its main folder alone ([own-sindri.md](own-sindri.md)).
- It brings `main` up to date. If git refuses, it stops and changes nothing.
- It installs the hook that lets a team merge and comment in this repo when nobody typed. Each of Claude Code, Codex, Cursor and Antigravity that this computer has gets it. Everywhere else it still refuses, and Linear and Slack stay blocked.
- It starts the team. If the session still runs, it only shows it.

`tmux` keeps the session alive when the window closes. The session asks no permission questions, or it would stop at the first one at night (owner decision). The hooks still hold. On the first start, Claude Code may ask you once to accept this mode.

Ctrl-B, then D, leaves the screen, and `tmux attach -t <team>` brings it back.

**Why Claude Code for the lead, on all three:** a team sleeps until a command in the background ends, and only of Claude Code do we know that this wakes the session. The order Gemini Neon, Claude Opus, Codex Astra holds for the steps and helpers that work's session starts.

**After a restart of the computer, or when the session is gone:** paste the same block again. The handoff note brings the work back. Nothing else starts a team again.

**After a usage limit:** nobody has tried whether a team goes on by itself. Look once after the first reset. If the session stands still, choose "wait" if a menu is open, and type `go on`.

## linux

Turn off the change to another agent at a limit in the installed Sindri, because this computer has only Claude: `sindri profile set workflow.agent.switchOnLimit off`.

## mac

1. Run `sindri` once and go through its setup, then the same command as on linux. The phone app connects to this Sindri.
2. Sign in to Xcode and to App Store Connect, and unlock the signing key for the release.
3. Answer Apple's encryption question in App Store Connect.
4. At Apple, turn on Push Notifications for the app's id (M8 needs it).

## work

1. Sign in the other agents of this computer: Gemini and Codex.
2. **On the first day, after the start:** read the first cleaned board and its texts. Nothing of it is pushed before your yes, and the team builds other cards meanwhile.

The team asks you once, in its session, about the changed workflows on your board and whether `event-pr-conflict` is paused. It doesn't wait, and leaves both as they are until you answer.

The team makes the list of work names that must never reach this repo. That is its first task, and you write nothing for it.

The gateway (L35) is on by default here too, and the team's agents work on this repo only. It uses your installed Sindri, where your private work board is too, and touches only the board of this repo ([own-sindri.md](own-sindri.md)).

## Later, when the team says it is ready

- If you ask for it: a small job of the system that starts a dead session again. Nobody installs one by themselves.
- On the Mac, after M1 is on main: start the first release and install its hourly run. From then on, new versions go to TestFlight by themselves. Until then nothing is uploaded, and the team goes on.
- On linux and mac, after L21 is on main: `sindri profile set workflow.agent.use claude-code`.
- For notifications (M10): make the key at Apple and put it on each computer that should send.
- For each computer whose Sindri takes over cards: allow its agents to push (`sandbox.repos.<repo>.allowPush` in the profile of the installed Sindri, `~/.agentic-workflow/sindri-app/profile/profile.yaml`). On the work computer, only after W1 is on main and the team says that its push hook is installed. Until then the agents there build and commit, and the lead checks and pushes.
- On each computer, once, when work's W11 is on main: set the team's own board for this repo to merge alone, in the board's settings. You decided that on 2026-12-23. Until then the lead merges the team's pull requests for this repo by hand, after a review by an agent that wrote none of the code. That covers cards on the team's own board and work outside a board. Every other board keeps asking.
