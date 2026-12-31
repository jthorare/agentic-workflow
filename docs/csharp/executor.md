# The Executor gateway

[Executor](https://executor.sh) is one MCP server for all your services. You connect Linear, Slack or Grafana to it once, and every agent finds and calls their tools through six small ones. The agent no longer loads each tool description at its first turn. It is a program of its own (MIT licence), it runs on your computer, and Sindri doesn't need it.

## Turning it on

1. Run `./setup.sh --with-executor`, or `scripts/install-executor.sh [--providers claude,codex]`.
2. Run `aw-executor`. It opens the page where you connect your services.
3. Start a new agent session.

The installer does this:

1. It downloads the version that `binaries.lock` pins (about 150 MB), checks its sha256 and keeps it in `$AW_STATE_DIR/cache/bin/executor-<version>/`.
2. It writes `~/.local/bin/aw-executor`. That small script turns off usage data and the update check, then starts the pinned program.
3. It registers the stdio server `executor` (`aw-executor mcp`) with Claude Code, Codex, Cursor and Antigravity. The entry holds no key.
4. It starts the server, so the first agent doesn't wait for it.
5. It writes `$AW_SINDRI_HOME/executor/enabled`, which holds the version, for `sindri doctor`.

When one registration fails, the installer removes the entries that the run added. An `executor` entry that is not ours stays as it is. An entry of our own older gateway (`aw-executor-stdio`) is replaced.

`./setup.sh --no-executor` removes the entries. When no agent uses the gateway any more, it stops the server and removes the link and the marker. When the server doesn't stop, both stay and the script exits 1, so you can run it again. Your accounts stay in `~/.executor`.

A plain `./setup.sh` does not turn it on or off. It only removes the entries of our older gateway, because their program is gone. The gateway goes on by default once `config/hooks/external-write-guard.sh` reads the tool names inside `call` ([card L36](../teams/linux/prs/pr-36.md)). Today that hook can't stop a write that goes through Executor.

## The tools

| Tool | What it does |
|---|---|
| `search` | finds tools by words |
| `describe` | gives the inputs of a tool |
| `call` | calls one tool, or several at once |
| `execute` | runs a small JavaScript program over the tools |
| `resume` | goes on after a question or an approval |
| `skills` | lists and reads the skills of the connected apps |

Your existing MCP servers stay registered. Sindri's own tools also stay on their own server, because each call needs the repo of the session.

## Health

`sindri doctor` has an `executor` row while the gateway is on:

| Row | Fix |
|---|---|
| ok: the address answers and has the installed version | |
| warn: not running, or no answer | `aw-executor service start` |
| warn: an older gateway was turned on | `./setup.sh` |
| warn: another version runs | `aw-executor service restart` |
| warn: another program answers on the address | stop that program, or `aw-executor service set port <free port>` |

Doctor reads the address from `server.json` in Executor's data folder (`$EXECUTOR_DATA_DIR`, default `~/.executor/v2/cli`). It sends no key.

## What the first run showed

Tried with 2.0.0-beta.83 on macOS on 30 December 2026:

- `executor mcp` starts the server when it is not running, and signs in by itself. So no config needs a key, and all four agents get the same entry.
- The first start sets up a database. On a busy computer it took about 45 seconds, and the program that asked for it gave up before that. So the installer starts the server.
- There is no `/health` address. `POST /mcp` without a key answers 401 with the version in the `executor-build` header.
- The server goes on when Sindri restarts. It does not start with the computer. The first agent starts it again.
- The list of six tools is about 10 KB.

## Raising the version

1. Take a release that is at least 14 days old and change the four `executor` rows in `binaries.lock`.
2. Run `scripts/binaries-lock.sh check`, then `scripts/install-executor.sh`.
3. Run `aw-executor service restart`. A server that runs keeps its old version until then.

## Not built

- Agents that Sindri starts in a sandbox can't reach the gateway yet ([card L35](../teams/linux/prs/pr-35.md)).
- Nothing moves the MCP servers you have now into Executor ([card L37](../teams/linux/prs/pr-37.md)).

## Checks

- `bash scripts/tests/install-executor.test.sh`
- `bash scripts/tests/executor-providers.test.sh`, with `--real-cli` for the installed Claude Code and Codex
- `bash scripts/tests/binaries-lock.test.sh`
