# The team's own Sindri

Each team builds and runs its own Sindri, on all three computers. It has its own home, ports, state folder and terminals. The owner's Sindri stays on the build that the owner picks, and no team starts, stops or changes it.

**Never run these on a team's computer:** plain `sindri`, `scripts/install-cs.sh` without an option, `scripts/install-cs.sh --link`, or `./setup.sh`. The first one opens the owner's Sindri. Each of the others switches the owner's build. Only the owner runs `./setup.sh`, on a computer that never had the toolkit.

In the commands, write your team for `<team>`: `linux`, `mac` or `work`.

## Build

In the main folder of your clone, on the newest main. Stop the team's Sindri first, if one runs.

```bash
"$HOME/.agentic-workflow/bin-r1b/heavy" --expensive \
  env AW_STATE_DIR="$HOME/.agentic-workflow/sindri-team-build" AW_SINDRI_HOME="$HOME/.agentic-workflow/sindri-team" \
  scripts/install-cs.sh --publish
```

- `heavy` waits until no other big build runs on this computer. The script can't find it by itself, because it looks in its own folder. If that file is missing, use `scripts/heavy.sh`.
- **Set `AW_STATE_DIR` behind `env` in this command, and nowhere else.** The script deletes old builds. It keeps the two newest, the one that is switched on, and the one that runs in the home of `AW_SINDRI_HOME`. It doesn't see what the owner's Sindri runs. With its own folder it can't reach the owner's builds.
- **Never export these variables in your session.** Hooks read some of them too.

## Start

The last lines of the build name its folder, under `~/.agentic-workflow/sindri-team-build/bin/cs/`. After each build, write this small file. It leads every command to the team's Sindri and never to the owner's:

```bash
mkdir -p "$HOME/.agentic-workflow/teams/<team>"
cat > "$HOME/.agentic-workflow/teams/<team>/sindri" <<'END'
#!/usr/bin/env bash
B="$HOME/.agentic-workflow/sindri-team-build/bin/cs/<build>"
export DOTNET_ROOT="<the folder of dotnet, often $HOME/.dotnet>"
export AW_SINDRI_HOME="$HOME/.agentic-workflow/sindri-team" AW_SINDRI_PORT=7491 AW_SINDRI_REMOTE_PORT=7492
export AW_TOOLKIT="$HOME/sindri-<team>" AW_SINDRI_APP_NO_MCP=1
export AW_SINDRI_JUDGE="$B/judge" AW_PACKETS_BIN="$B/aw-packets" AW_UI_EVIDENCE_BIN="$B/ui-evidence"
exec "$B/sindri" "$@"
END
chmod 700 "$HOME/.agentic-workflow/teams/<team>/sindri"
```

- **Every `sindri` command of the team goes through this file**, also `status`, `stop` and those of your helpers. Without an argument it starts Sindri and opens the app. With `--headless` it opens no app.
- `AW_TOOLKIT` gives the team's Sindri the skills and scripts of your clone.
- `AW_SINDRI_APP_NO_MCP=1` keeps it from writing into the owner's agent settings.
- Its terminals have a server of their own, because Sindri names that server after its home.
- After a start, `~/.agentic-workflow/sindri-team/control.json` names port 7491. If it doesn't, stop and look at the file above.

For a quick look, `dotnet run --project src/Sindri/Aw.Sindri.Host -- --headless` starts Sindri from a worktree, and `dotnet run --project src/Sindri/Aw.Sindri.Ui.Desktop` opens the app. Both need the three variables `AW_SINDRI_HOME`, `AW_SINDRI_PORT` and `AW_SINDRI_REMOTE_PORT` of that file in front. Steps with C# code don't run that way.

## The first time: repo, GitHub and board

```bash
S="$HOME/.agentic-workflow/teams/<team>/sindri"
"$S" profile init
"$S" --headless
"$S" repo add "$HOME/sindri-<team>" --name agentic-workflow
curl -sS -X POST http://127.0.0.1:7491/sindri/setup/accounts/github \
  -H 'Content-Type: application/json' -H 'X-Sindri-Caller: session' -d '{}'
"$S" connection show github:gh
"$S" board list
```

The `curl` line connects GitHub with the `gh` login of this computer. It answers `"state":"connected"`. It stores the command that reads the token and never the token. `board list` makes the team's board for this repo when it is missing, and shows its id.

On linux and mac, run this too, because those computers have only Claude: `"$S" profile set workflow.agent.switchOnLimit off`.
