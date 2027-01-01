# Sindri session launcher: `launcher.json`

The launcher puts a Sindri session in any terminal and any agent CLI. This page is the file contract and its worked
examples (phase SL-0 of `docs/superpowers/specs/2026-10-15-sindri-session-launcher-design.md`, "the spec" below). The
bash reader is in `aw-meta-launch` (SL-1, `scripts/launcher-lib.sh`; `docs/csharp/meta.md` "Launcher"); the C# ports
live in API P10a (SL-2); see "C# ports" at the end.

## The file

`$AW_STATE_DIR/launcher.json` (override the path with `AW_LAUNCHER_CONFIG`, for tests and the prover's temp home). It is
machine-wide, needs no profile approval, and never holds secrets. One JSON Schema, `schemas/launcher.schema.json`
(2020-12), is the contract for both readers; unknown keys are errors.

```jsonc
{
  "schema": 1,
  "viewer": { "kind": "exec-template", "name": "kitty",
              "argv": ["kitty", "--title", "{title}", "--directory", "{cwd}", "--", "{cmd...}"] },   // warp | default-terminal | rex | exec-template | print
  "host": { "kind": "tmux" },                  // tmux (default) | none (attended opens only)
  "agents": {
    "aider": { "label": "Aider", "bin": "aider", "open": ["{bin}", "--message", "{seed}"],
               "resume": null, "sessionId": "none", "usage": "none", "mcp": "none" },
    "claude-code": { "override": true, "bin": "/opt/claude/bin/claude" }   // a built-in id needs "override": true
  },
  "meta": { "lanesAgent": "claude-code", "lanes": { "review": "codex" } }
}
```

| Key | Meaning |
|---|---|
| `schema` | The format version; this build reads `1`. Required |
| `viewer` | What a human sees. `warp`, `print` (nothing opens; the attach command is printed), `default-terminal` (one window per session in the terminal registered as the OS default; no `name` or `argv`; see "The default-terminal viewer"), `rex` (one Rex session per team for `aw-meta-launch`; no `name` or `argv`; see "The rex viewer") or `exec-template` (`name`, the UI label, and `argv`, both required) |
| `host` | Who owns the process: `tmux` (default), `none` (a GUI app that owns its own agent; attended opens only) or `t3` (a T3 Code thread; attended opens only, see "The t3 host"). Unattended Steps always use tmux |
| `agents.<id>` | An added catalog entry (`label`, `bin`, `open`, `sessionId` required; `sessionIdPattern` required unless `sessionId` is `none`, and matched against the whole id, as if written `^(…)$`; `reportedId` required for `reported`), or, with `"override": true`, the named fields of a built-in one. Ids match `^[a-z][a-z0-9-]{1,31}$` |
| `agents.<id>.model`, `.policy` | Decided (owner, 2026-10-16). Per-entry form names, like `mcp`, for an unattended Step's per-run model and policy file; see "Model and policy forms" below. Absent means `none` |
| `meta` | `lanesAgent` and per-lane `lanes.<lane>` name catalog agents for `aw-meta-launch`, when the team's `team.json` has no `agent`. That field sets every lane, including the meta lane, and wins over both of these |
| `sessions` | The session collector's settings (`enabled`, `pollSeconds` 1 to 30, `providers`, `tmuxSockets`, `scope`, `claudeSessionsDir`); `scope` is `all` (default) or `own`: `own` lists only sessions on a tmux socket under this home's `tmux` folder and sessions launched from this home's launch records, and a typo reads as `own`; optional, and the bash reader accepts and ignores it. See `docs/csharp/sindri-sessions.md` |

Built-in entries (`claude-code`, `codex`, `cursor`) live once in `config/launcher/builtins.json`. The terminal templates
below live once in `config/launcher/terminals.json`; `sindri launch init` and `aw-meta-launch --init-launcher` write
from it.

### Placeholders

A closed set: `{bin}`, `{cwd}`, `{title}`, `{name}`, `{seed}`, `{sessionId}`, `{mcpConfig}`, `{cmd...}`. `{cmd...}` is the
host's attach argv, spliced as separate arguments, so it is a whole element; every other placeholder expands to
exactly one argument and may sit inside one (`--title={title}`). Decision (SL-0 review): embedded placeholders are allowed
although spec section 4 says "no string concatenation inside an argument", because section 5's GNOME Terminal and Konsole
rows and UI section 6.1 (`--resume={sessionId}`) need them; section 4's ban stands for `{cmd...}` only. There is no shell. An expanded `{title}`, `{name}`,
`{sessionId}` or `{seed}` that starts with `-` is refused (the rule applies to the expanded value at launch, not to the
template: `--title={title}` always starts with `--`, and a bare `{title}` element is refused for a title such as `-x`), and `{cwd}` is always absolute. Use the argv forms below
(`--` before `{cmd...}`); a terminal that re-parses a single string after `-e` runs a shell on it.

### `argvHash`

`sha256:` plus the lowercase hex SHA-256 of the RFC 8785 (JCS) form, in UTF-8, of
`{bin (basename), open, resume (null included), sessionId, mcp, model, policy}` taken from the merged entry. `bin`'s directory, `label`,
`processName`, `transcripts`, `usage`, `sessionIdPattern` and `reportedId` are not inputs, so a `bin`-directory-only
override hashes equal to its built-in. The goldens are `tests/fixtures/launcher/argv-hash/*.json`; `node
scripts/check-launcher.mjs` recomputes each.

Defaults for the merged entry, so a C# and a bash implementation hash the same file: an absent `resume` is `null` (no
resume argv; it is in the input as `null`), and an absent `mcp`, `model` or `policy` is `"none"`. `aider-added-defaults.json` leaves them out
and pins the hash; the schema repeats the defaults in the two properties' descriptions.

The `model` and `policy` inputs are the form names only. The per-run values (the model id, the policy file's path) are
never hashed, so one approval holds across runs; changing a form name changes the hash (`claude-code-model-none-override.json`).

### Model and policy forms (decided, owner, 2026-10-16)

Scoping-station spec section 12.5, row L-17. An entry names, like `mcp`, which built-in form passes a per-run model id
(`model`) and a Step's policy (`policy`: a settings file for `claude-settings-file`, typed `-c` overrides with no file for
`codex-overrides`) to its CLI. The Step's policy is target-neutral (owner, 2026-10-17, amending L-17(a)):
`StepPolicy(AllowedTools, Mode {ReadOnly, Plan, Default}, WritablePath, LoginSource?)`; `LoginSource` (`owner-copy` < `separate-login`, sandbox spec SB18) is the stricter model login a Step asks for, null for no ask and left out of the JSON. The engine writes no policy file; the launcher renders
it per form, writes any file 0600 and deletes it with the launch. A Step in Plan or ReadOnly mode keeps that limit; a Default
Step runs without permission prompts ("Permission prompts" below). A mode the entry can't express is `SND-LAUNCH-013`. Both are enums, default `none`, and an added entry defaults to
`none`; an override keeps the built-in's forms unless it names them. A form adds its arguments only on an **unattended Step
launch** (`attended: false`), after the expanded `open` template. Human opens, `resume` and Meta lanes never pass them. The
closed placeholder set is unchanged: no `{model}` or `{policy}`, so no placeholder expands to an empty or optional argument.
The bash reader (`scripts/launcher-lib.sh`) accepts both keys and never applies them (lanes are attended); it does not check
their values, as for `mcp`. The rendering below is the C# `BuildArgv`'s (SL-2, API P10a U3), with `<id>` the per-run model
id and `<path>` the 0600 settings file the launcher renders from the Step's policy:

| Key | Form | Adds (unattended only) | Built-in |
|---|---|---|---|
| `model` | `claude-flag` | `--model <id>` | claude-code |
| `model` | `codex-flag` | `-m <id>` | codex |
| `model` | `cursor-flag` | `--model <id>` (DRAFT: Cursor's parameters page documents it; not run against a CLI, issue #1428) | cursor |
| `policy` | `claude-settings-file` | `--settings <path>` | claude-code |
| `policy` | `codex-overrides` | `-c key=value` overrides, one pair per setting the launcher renders from the Step's policy (sandbox, approvals, the writable path) | codex |
| `policy` | `cursor-config` | DRAFT (issue #1428): `-p --trust --sandbox enabled --workspace <worktree>`, plus `--mode plan` for ReadOnly and Plan, and a 0600 `<worktree>/.cursor/cli.json` with `permissions.allow` / `deny` the launcher renders from the Step's policy and deletes with the launch (a Default Step also gets `--yolo` and `--sandbox disabled`; a worktree that already has a `.cursor/cli.json` is refused, since it is the repo's own). Rule mapping: bare `Read`/`Grep`/`Glob` -> `Read(**)`, `Bash(x)` -> `Shell(x)`, the writable path -> `Write(<path>/**)`, a denied path -> `Read` and `Write` denies, a read-only path -> a `Write` deny | cursor |

**The Cursor forms are a draft** (issue #1428): the built-in `cursor` entry now sets `model: cursor-flag` and `policy: cursor-config`, built from Cursor's public docs and never run against a CLI. Its `mcp` stays `none` (no per-launch flag is known; the installer only knows `~/.cursor/mcp.json` and `--approve-mcps`). What the docs pin: [permissions](https://cursor.com/docs/cli/reference/permissions) are `permissions.allow` / `permissions.deny` in `~/.cursor/cli-config.json` or `<project>/.cursor/cli.json`, with rule types `Shell`, `Read`, `Write`, `WebFetch` and `Mcp`, and deny wins; the [parameters](https://cursor.com/docs/cli/reference/parameters) include `--model`, `-p`, `--force`, `--sandbox enabled|disabled`, `--mode plan`, `--trust` and `--workspace`. Four questions decide whether the form is safe (the assumptions are in the comment at `CursorPolicyFile.Render`): **Q1** does the project file merge with the global one or replace it (merging means the user's own allow rules still apply, so a Step can be looser than its policy); **Q2** does headless `-p` without `--force` refuse a command no rule allows (the whole form relies on it); **Q3** does `--sandbox enabled` confine writes to the workspace (otherwise the deny rules are the only write limit); **Q4** does `--mode plan` block ALL writes (ReadOnly Steps get `--mode plan` plus `Write(<path>/**)`, the same pattern as Claude's `defaultMode plan`; if Cursor's plan mode is strictly read-only, a ReadOnly Step can't write its output). Also unchecked: absolute vs workspace-relative rule paths, the exact `Shell(...)` spelling with arguments, and whether `--trust` is needed with `--workspace`.

A Step that requests a model or a policy on an entry whose matching form is `none`, parks with `SND-LAUNCH-013` and never
launches unrestricted (the API implements the check).

### Permission prompts (owner, 2026-12-22; #5555)

Every agent Sindri launches, attended or not, on `open` and on `resume`, gets its CLI's bypass switch. `ArgvBuilder` adds it by the entry's
policy form, once (`BypassFlags`):

| Policy form | Switch |
|---|---|
| `claude-settings-file` | `--dangerously-skip-permissions` (Claude Code's `bypassPermissions` mode) |
| `codex-overrides` | `--dangerously-bypass-approvals-and-sandbox` (not added when the argv already has `--yolo`) |
| `cursor-config` | `--yolo` |
| `agy-print` | `--dangerously-skip-permissions` |

One-off sessions (`StartSession`) and the Mate build their own argv and add the same switch after the executable (`BypassFlags.AfterBin`).
A Default Step's settings file also sets `skipDangerousModePermissionPrompt`. T3 threads are not covered: T3 refuses full access to the session
Sindri mints (see "T3" below), and `t3_thread_launch` takes no permission mode from Sindri.

A Step whose workflow asks for Plan or ReadOnly gets no switch and keeps its mode. An entry whose policy form is `none` gets none. Claude Code
refuses the mode when a settings file it reads sets `permissions.disableBypassPermissionsMode: "disable"`; Sindri never edits the owner's or a
repo's settings to change that.

### A graph node's launch (PR 7)

A `run_agent` node (`docs/csharp/sindri-graph.md`) launches through the same launcher. `LaunchRequest.Node` (a `NodeRunAddress`: workflow, run, node, item index) and `LaunchRequest.Task` (the brief, the declared outputs, the sandbox host groups the node adds) are set for it, and null for an attended open and for a recipe Step. The worktree is made on the node's own branch `wf/<slug>/<short run>/work` (`LaunchWorktree`; a branch an earlier launch of the node run made is checked out again), the run directory is `$AW_SINDRI_HOME/workflow/nodes/<launch>/` (`StepEnvironment.RunDirectoryAtNode`), and the session may write refs under `wf/<slug>/<short run>/` (`SandboxLaunchStages.RunNamespace`). The launch id, the session name `snd-<launch id>` and the launch secret work as for a Step.

### The sandboxed launch flow (sandbox spec §6; SB-0 contract, built in SB-1 to SB-5b)

For a Step run `ILauncher.Launch` becomes, with the new steps in bold: resolve the agent, SL8 (`-012`), L-17's form check (`-013`),
**build the sandbox plan from the `StepPolicy` (pure; `-025`)**, **probe the mechanism (cached per box, refreshed by Check again; `-014`)**,
**prepare credentials from the Step's credential source (`-017`, `-018`)**,
**the host-side prepare of the repo's packages (`-021`)**, budget (E-28), **write the plan file, start the outside half of the network, run the
self-check (`-016`)**, start in the host, return. The launcher appends nothing: the engine's launch activity writes `launch.outcome`, and the
sandbox summary rides on `StartedLaunch.Sandbox`. A launch whose confinement can't be built or proven never falls back to unconfined. Until
SB-5a the product Host registers `UnavailableSandbox`, so every Step launch is `-014`; a `sindri open` session opens as today until SB-5b.
The codes, kinds and reasons are in `docs/csharp/sindri-sandbox.md`.

## Worked examples for `exec-template`

Data in `config/launcher/terminals.json`, not built-in code. `node scripts/check-launcher.mjs` checks that each row below
is the file's argv and validates against the schema.

| Terminal | Binary | `argv` |
|---|---|---|
| kitty | `kitty` | `["kitty", "--title", "{title}", "--directory", "{cwd}", "--", "{cmd...}"]` |
| WezTerm | `wezterm` | `["wezterm", "start", "--cwd", "{cwd}", "--", "{cmd...}"]` |
| GNOME Terminal | `gnome-terminal` | `["gnome-terminal", "--title={title}", "--working-directory={cwd}", "--", "{cmd...}"]` |
| Alacritty | `alacritty` | `["alacritty", "--title", "{title}", "--working-directory", "{cwd}", "-e", "{cmd...}"]` |
| Konsole | `konsole` | `["konsole", "--workdir", "{cwd}", "-p", "tabtitle={title}", "-e", "{cmd...}"]` |
| foot | `foot` | `["foot", "--title", "{title}", "--working-directory", "{cwd}", "{cmd...}"]` |
| xterm | `xterm` | `["xterm", "-T", "{title}", "-e", "{cmd...}"]` |

GNOME Terminal and `kitty --single-instance` exit 0 through a server even when no window appears; the launcher's client
check (spec §3), not the exit code, decides whether the outcome is `opened`. WezTerm's `start` has no title flag, so its
template omits `{title}`.

## The default-terminal viewer

`{ "kind": "default-terminal" }` opens each session in whatever terminal the user registered as the default, so a terminal with no
launch template (Rex, for one) works once it is registered. It takes no `name` or `argv`; the bash reader and the schema refuse both.
It opens one window per lane and never a split: the OS APIs open windows. tmux stays the host (`tmux -L <team> new -A -s <session>`),
so every lane survives a closed window.

- **macOS.** `aw-meta-launch` writes one executable `.command` file per lane under a private temp dir (mode 0700): the file removes
  itself, runs `cd <cwd>`, then `exec`s the attach command, each word shell-quoted. It opens the file with `open`, which hands it to
  the app registered for `.command` files. `open` returns before the app reads the file, so the file deletes itself as its first line
  and the launcher waits up to `AW_META_COMMAND_GRACE` seconds (default 20) before it removes the dir.
- **Linux.** `xdg-terminal-exec <attach argv>` when it is on `PATH`, else `x-terminal-emulator -e <attach argv>`, else the launch
  stops (exit 1) with an error that names both, before any session is created. Warp stays the Linux default for `--init-launcher`.
- `aw-meta-launch --init-launcher` writes it on macOS when Warp is absent; `--viewer default-terminal` forces it.

**Sindri (C#, #4518).** Sindri reads the same kind with the same contract, one window per session. On macOS it writes `sindri-<session>.command` into a new 0700 folder under the temp folder: `#!/bin/sh`, `rm -f -- "$0"`
(the file deletes itself when the terminal runs it), `cd '<cwd>' || exit 1`, then `exec '<absolute program>' '<rest of the attach argv>'...` (the program is the login-PATH tmux when the attach argv starts with tmux, else the argv's own first word resolved on the login PATH), every word
single-quoted. It runs `open <file>`, then removes the folder once it is empty or after `AW_META_COMMAND_GRACE` seconds (default 20), in the background.
On Linux it runs `xdg-terminal-exec <attach argv>`, else `x-terminal-emulator -e <attach argv>`, in the request's `cwd`; with neither on the login PATH
the open fails and the error names both. `open` and `xdg-terminal-exec` exit 0 at once, so an exit 0 with no tmux client is "unconfirmed", as for
`exec-template`. `sindri launch init --viewer default-terminal` writes it, and detection picks it on macOS.
The shared fixtures under `tests/fixtures/launcher/` carry a `default-terminal` row (`viewer-default-terminal.json`), so both readers are checked against it.

## The rex viewer

`{ "kind": "rex" }` puts a team in one [Rex](https://www.superlogical.com/rex/docs) session instead of terminal windows (issue 4589).
It takes no `name` or `argv`; the schema, the bash reader and the C# reader refuse both. Only `aw-meta-launch` opens Rex.

Rex on Linux is a server only. No Rex window opens on a Linux box. The Rex Mac app shows the server's sessions over SSH or
Tailscale, so the launcher prints `open session <team> in the Rex app`. It never says a window opened.

The launcher runs these commands, each with the global flag `--autostart=false`, so it never starts a Rex server:

1. `rex server status`. A non-zero exit stops the launch (exit 1) before any tmux session exists. On macOS the error says to open the Rex app, which runs the server. On Linux it names `rex server install`.
2. `rex ls --json`. The launcher keeps a session whose label is `<team>` (compared without case): it prints the id and makes no second one.
3. `rex new <team> --cwd <repo> --json -- <first lane's join>`. The session id is `.session_id`.
4. `rex split -s <session id> --split=right --cwd <repo> --json -- <second lane's join>`. The block id is `.block_ids[0]`.
5. `rex split -s <session id> -b <last block id> --split=below --ratio R --cwd <repo> --json -- <join>`, once per further lane.

`<join>` is the lane's `join` argv from the team layout, `tmux -L <team> new -A -s <team>-<lane>`. tmux stays the host, so a closed
block loses no lane. `R` is the percentage of the split the new block takes: with `n` lanes still to place, `n/(n+1)`, rounded. Three
right-hand lanes get 67, then 50, and end the same height. A team of one lane runs `rex new` only.

- With no `rex` on `PATH` the launch stops (exit 1) with one line. On macOS it says to put the `rex` the Rex app installs on
  `PATH`. On Linux it names Superlogical's Linux install and `rex server install`.
- A `rex ls --json` answer that is not `{"sessions": [...]}` with a string `label` and `session_id` per row stops the launch
  (exit 1). The error shows the first line of the answer, and the launcher makes no session.
- A `rex new` or `rex split` that fails, or returns no id, stops the launch (exit 1). The error names the lane and the command. It
  says the session may be half built and names `rex kill <session id>`.
- `--no-open` and `--dry-run` run no `rex`; `--dry-run` prints each command.
- `aw-meta-launch --init-launcher --viewer rex` writes the kind. Detection never picks it.
- A block whose lane ended does not come back on a rerun. Run `rex kill <session id>`, then launch again.

The command sequence comes from Superlogical's CLI reference, rechecked against its docs on 2026-11-30. Nobody has run it against a real `rex` yet: the suite
`scripts/tests/meta-launch-rex.test.sh` uses a fake. The first run on a box with Rex is the owner's check.

**Sindri (C#).** The C# reader accepts the kind (issue 4698). Sindri has no Rex viewer. Its own launches open nothing and
print the attach command, as the `print` kind does. `launch.started` records the viewer kind `print`.

`sindri launch show` prints `Terminal: rex (aw-meta-launch's viewer; Sindri prints the attach command) (file)`. The probe's
terminal has the kind `print` and a `detail` with the same sentence. `sindri launch init --viewer rex` stops with an error that
names `aw-meta-launch --init-launcher --viewer rex --force`. Sindri's detection never picks the kind.

The shared fixtures under `tests/fixtures/launcher/` carry two rows. `viewer-rex.json` is valid for both readers.
`viewer-rex-with-argv.json` is invalid, and the bash reader refuses it.

## The team layout

`aw-meta-launch` builds one document that says what the team looks like, whatever the terminal, and hands it to the adapter of
`viewer.kind`. Each adapter turns it into that terminal's own layout or window calls. `aw-meta-launch --print-layout` prints the
document as JSON and starts nothing; `--lanes` changes its `open` flags. The shape is `$defs/layout` in
`schemas/launcher.schema.json`. It is not a key of `launcher.json`: the team config decides it, so there is nothing to write by hand.

| Field | What it holds |
|---|---|
| `team`, `socket` | The team's name and its tmux socket (`tmux -L <socket>`; today the same name) |
| `cwd` | The repo every window or pane starts in |
| `arrangement` | `first-left-rest-stacked`: the first lane on the left, the others stacked on the right |
| `lanes[]` | Every lane of the team config in order (the meta lane first), then a `--lanes` lane the config doesn't name |
| `lanes[].open` | The lane is in this run. Window adapters open only these; the Warp adapter has a pane for every lane |
| `lanes[].attach` | `tmux -L <socket> attach -t =<session>`, as an argv |
| `lanes[].join` | `tmux -L <socket> new -A -s <session>`: attaches, or creates a plain session |
| `lanes[].shell` | The shell line a Warp pane runs: attaches, or creates the session running the lane's agent (`scripts/meta-lane.sh`) |

The adapters, one per viewer kind:

| `viewer.kind` | Adapter |
|---|---|
| `warp` | A launch configuration in the `arrangement`, each pane running its lane's `shell`. Its output is the golden in `scripts/tests/fixtures/meta-launch/` |
| `exec-template` | One window per open lane, `{cmd...}` = the lane's `attach` |
| `default-terminal` | One window per open lane running the lane's `join` (see "The default-terminal viewer") |
| `rex` | One Rex session: the first open lane, the second split to its right, the others split below it, each block running the lane's `join` (see "The rex viewer") |
| `print` | The `attach` line of each open lane |

A terminal that can open a split layout by name gets an adapter of its own; until then it uses `exec-template` (one window per
lane) or `print`. tmux stays the host, so a team opened one window per lane loses nothing.
The C# launcher has no reader of the layout: a Sindri session opens one window from its own attach argv (issue 4518).

## Terminal process names

Each `config/launcher/terminals.json` row also carries `processNames`: the names its terminal runs as (`wezterm-gui`,
`gnome-terminal-server`), which the session collector's host detection matches against a session's parent chain (by argv[0] or exe basename, not `comm`, which the kernel cuts to 15 characters)
(`docs/csharp/sindri-sessions.md`). The launch argv does not use them. `node scripts/check-launcher.mjs` fails a row
without a non-empty `processNames` and a name two rows share. The `focus` argv templates are CO-4c's, not part of this file's contract yet.

## The bash reader

`scripts/launcher-lib.sh` (sourced by `scripts/meta-launch.sh` and `scripts/meta-lane.sh`) reads the file with `jq`. It
promises less than the C# reader (spec section 4): it refuses unknown keys, unknown placeholders, `{cmd...}` inside an
argument, a viewer kind or host kind outside the closed lists, a `print` or `warp` viewer with a name or argv, a lane agent
id that is not an agent id, an unsupported `schema`, and wrong JSON types for the fields it uses; each as
`SND-LAUNCH-011: <reason>`. Everything else (an added entry without `label`, a built-in id without `"override": true` that no
lane uses, an unknown `usage` reader) is `sindri launch show`'s. Its key lists and placeholder set are the schema's `x-aw-keys`
block, read at run time. `scripts/tests/meta-launch.test.sh` runs every fixture below against its `bash:` tag. With no
file, `aw-meta-launch` keeps the Warp viewer it always had (the spec's in-memory detection is Sindri's; the Meta launcher
must not change what a box without a file gets).

The `sessions` key is new in schema 1 (additive, optional). The reader refuses unknown keys from `x-aw-keys.root`, so an
`aw-meta-launch` installed before the key was added refuses a file that has it ("unknown key \"sessions\"") until
`scripts/install-meta.sh` reinstalls it; one installed from this change on accepts the key and ignores it.

## Fixtures and checks

`tests/fixtures/launcher/` holds the launcher.json fixtures and `manifest.json`: per fixture, the expected `schema`
verdict (`valid` or `invalid`) and the `bash` tag (`accept` or `refuse`) the SL-1 bash reader must honour. The C# reader
(SL-2) runs the same set with the same verdict. `node scripts/check-launcher.mjs` validates them with Ajv 8's `Ajv2020`
class and `strict: false` (the schema's `x-aw-keys` block, which the bash reader reads for its key lists and placeholder
set, is an unknown keyword to 2020-12), and `bash scripts/tests/check-launcher.test.sh` proves each kind of drift
fails. Ajv is a dev dependency of `scripts/` (`npm ci --prefix scripts`; the test installs it when missing).

## Models in `launch show`

Usage: `sindri launch show [<id>] [--json]`. Under each installed agent it lists the models the agent offers, cheapest
first, each with the bands it sits in: `haiku  cheap`, `sonnet  standard`, `opus  strong` (an agent's only model is
`cheap/standard/strong`). Claude Code's list is the catalog entry's aliases (it has no list command); Codex's is
`codex debug models`, keeping `visibility: list` rows (5 s limit). An agent whose list can't be read prints no models
and its probed target says `no-model-list` (`SND-MODEL-004`, informational); a model with no place prints
`(unordered: ...)` and is ranked last. `launch.probed` carries the same lists as each target's `models`.

## Picks in `launch picks`

Usage: `sindri launch picks [--item X] [--json]`. Read-only: it reads `GET /sindri/launch/picks` and never starts the control plane (exit 1
with `SND-API-001` when serve is down). One line per run that has a model pick, oldest first: item, step (a retry on a stronger model
ends in `.e1`), agent, model, who picked it (`jev`, `constraint`, `rules`, `default`), the plain reason, tokens, cost and what Jev's pick
cost (`jev 1 call 2.1 s`, or `jev not asked`). `--json` prints the route's answer. The sentences are `PickWhy` (model-pick spec §6.1).

## The t3 host

With `"host": { "kind": "t3" }`, a human open starts a [T3 Code](https://github.com/pingdotgg/t3code) thread instead of a tmux
session, and the T3 app shows it. Unattended Steps stay on Sindri's tmux server: their scrubbed environment, policy flags and
approved argv (`argvHash`) need a process Sindri starts itself.

```json
{ "schema": 1, "viewer": { "kind": "print" }, "host": { "kind": "t3" } }
```

- **Start.** The host finds the T3 project the item's repo belongs to, in this order: a project whose folder is the repo or holds it
  (the deepest); a project whose folder is the repo's main checkout (the repo is a linked worktree); a project T3 knows as the same
  repository (its `repositoryIdentity.canonicalKey` equals the key of the repo's primary remote, `upstream`, else `origin`, else the
  first by name, normalized as T3 does: another clone). None: `SND-LAUNCH-026`, fix `t3 project add <repo>`. It then calls T3's
  `t3_thread_launch` in that project with the item's seed as the first message and `sindri ITM-…` as the title; when the folder the
  launch runs in isn't the project's own (a worktree, or another clone), `workspaceStrategy: existing_worktree` binds the thread to it. The launch's agent picks the T3 provider:
  `claude-code` runs on T3's Claude, `codex` on Codex, `cursor` on Cursor, each on the first enabled instance of that driver
  with its first listed model (T3 lists favourites first; none enabled: `SND-LAUNCH-027`); an added entry T3 has no driver for
  runs on the project's default. The catalog entry's argv, environment and MCP config are not used, and no `session wrap`
  runs; the agent reaches Sindri through the repo's own MCP registration (`sindri mcp register`, which the setup service does
  for every approved repo).
- **Viewer.** The attach command is `open t3code://threads/<environment>/<thread>` (`xdg-open` on Linux). The launcher runs it
  without a terminal whichever `viewer` is configured, so the thread opens in the app; `print` prints it. An attach to a live T3
  session opens the same link.
- **Liveness.** With no wrap there is no heartbeat, so the T3 host reports its sessions to the silence sweep (`IHostedSessions`):
  every 10 s a live thread counts as a heartbeat, and an archived or deleted thread ends the session as `exit`. A T3 that can't be
  asked (closed, restarting for an update) counts as alive, since its threads outlive it; the session ends when you stop it from
  Sindri or archive the thread.
- **Stop.** `Launcher.Stop` asks every host, so a T3 launch's stop calls `t3_thread_interrupt` (the running turn stops; the
  thread stays in T3 for you to continue). `sindri serve` stopping leaves T3 threads alone.
- **Stop ends what a tmux session started (#6289).** Before it ends the session, the tmux host takes the processes under the
  session's panes: the pane programs and all their descendants, in whatever process group. After `kill-session` they get 3 s to
  end on the hang-up, then SIGTERM, at 5 s SIGKILL, and the pane programs' SIGKILL at 8 s, so `session wrap` can still report the
  exit; each by process id and only while the id still has the start time it was collected with. A whole stop has 16 s, inside
  shutdown's 20 s; when little is left, the waits get shorter. A `kill-session` that is cancelled or times out still ends the
  collected processes; one that tmux refuses ends nothing. A server that other builds share is left with what it started: the C# compiler server, a reusable or
  server MSBuild node, the Razor server, and `sindri serve`.
  A command whose parent ended before the stop (`nohup … &` in a tool call) has no pane above it any more. Sindri finds it by
  `AW_SINDRI_LAUNCH`, the launch id in its environment, also when the session is already gone. It ends such a command only when
  `CommandWork` lists the command and each process above it, up to pid 1 or systemd: a shell or a build, test or script program. What is under
  the command ends with it, except a shared server. An orphan that is an editor, a tmux server, a Gradle daemon or any other unknown program
  stays, because others may use it. The proxy of `aw-headroom` stays too. A dev server that the
  agent left running (`nohup npm run dev &`) can end with the session. On macOS Sindri can't read every program's environment, so a stop can miss a command there whose parent ended.
  A failed process read ends nothing extra and is logged. Rex and T3 sessions are not covered.
- **State.** One 0600 file per session under `<home>/launch/t3/` maps the session name to its thread and environment, so a
  stop, an attach or the sweep finds the thread after a restart.
- **Reaching T3.** `userdata/server-runtime.json` in T3's home (`T3CODE_HOME`, default `~/.t3`) names the running server; its
  `/mcp` endpoint takes a bearer token that Sindri mints with `t3 auth session issue --subject mcp-client --scope
  orchestration:read --scope orchestration:operate --ttl 1h` (`T3CODE_CLI_PATH`, else `~/.t3/bin/t3`, else `t3` on the PATH),
  holds in memory only, renews before it expires and revokes when it stops. Such a session can't start threads in full-access
  mode, so a thread asks for approvals in the app. Anything T3 can't do is `SND-LAUNCH-025`.

The `mcp-client` subject is internal to T3. Once `t3 thread start --worktree-path` and `t3 thread interrupt` exist (proposed in
[pingdotgg/t3code#23945](https://github.com/pingdotgg/t3code/discussions/23945)), the host can call the `t3 thread` CLI instead,
which signs itself in, and the token handling goes away.

## Background launches and takeover (issue 1004)

A Step the engine launches runs unattended: it opens no window, whatever `viewer` says. `launch.started` says so instead of recording kind `none`: `viewer` is
`{ kind: <the configured or detected viewer, e.g. "warp">, label, outcome: "skipped", reason: "background: viewer opens on takeover" }` (`reason` is
additive and omitted when null; the kind is `none` only when no viewer could be probed, with reason `background: no viewer is configured`).

The viewer opens when a person takes the Step over (`sindri workflow takeover`, or the app's Takeover). After the takeover applies, Sindri looks for a live launch
of that instance (or of an instance under it) and opens its tmux session in the one viewer the launcher uses: `launcher.json`'s `viewer` when it is valid, else the
terminal the box's detection chose; a T3 session goes to T3. The takeover never waits on this and never fails because of it (the Step is taken over first, the
viewer gets 10 s). The attempt is recorded as `launch.takeover-opened` (public, key `launch.takeover-opened:<nonce>`, payload
`{ launchId, item, instance, viewer, attach }`); the launches view takes `viewer` as the launch's latest, so `GET /sindri/launches/{id}` shows it, and the takeover's
response carries it as `viewer` beside `attach`, with the launch's own viewer record:

```json
{ "viewer": { "kind": "warp", "label": "Warp", "outcome": "opened|unconfirmed|failed", "code": null, "detail": null, "reason": "…or absent" },
  "attach": ["tmux", "-L", "sindri-launch", "attach", "-t", "=snd-LCH-…"] }
```

`outcome` is `failed` with a `reason` when nothing opened: `code` `no-viewer` when no viewer on the box can open a window, `SND-LAUNCH-001` when the viewer was tried and failed, `SND-LAUNCH-009` on a timeout. (`skipped` is only a background launch's.) Both fields are absent when the instance has no live session, and on a repeat of a takeover that had already applied.

## A resumed session's turn hooks

A resume of a Claude Code session by a person (the Resume button, or a wake of a card) gets `--settings` with the turn hooks and no permission rule. Its `SessionStart` hook for `resume` marks the session as waiting at its prompt, so a message that waits for the card goes in then. The session is the person's own: the idle sweep never ends or nudges it. A card's first agent gets the same turn hooks, and the idle sweep leaves every launch outside a Step and a workflow run alone.

## Marks of another session

A card's agent starts with a clean environment (issue 6944). `serve` takes the marks of a running session out of its own
environment when it starts. The launch script also unsets them, because a tmux server that already runs keeps its old
environment. The list is in `SessionMarks` (`Aw.Sindri.Core`).

A setting that a person exports stays, for example `CLAUDE_CONFIG_DIR`, `ANTHROPIC_*` or `CLAUDE_CODE_USE_BEDROCK`. A
person may also export a few of the listed names. Sindri drops those only beside `CLAUDECODE`. The launch's own values
come after, so the launch's own value wins.

## A launched Step's environment and pushes

A Sindri-launched agent Step (an unattended launch; line spec LN-LCH1) pushes with the owner's own GitHub login: no approval and no profile `allowPush` is needed
when the sandbox is off. `LaunchEnvironment.Scrub` in Core sets these when the launch is prepared:

| Change | What it is for |
|--------|----------------|
| `AW_FORGE_TOKEN`, `AW_REVIEW_GITHUB_TOKEN` (or the `review.credential: env:NAME` variable) | Sindri's own tokens: set to the empty string (the host only adds variables, it can't remove one) |
| `AW_SINDRI_WORKTREE` | the Step's worktree (the phase worktree, else its working directory) |

`GH_TOKEN`, `GITHUB_TOKEN`, `GH_ENTERPRISE_TOKEN` and the GitHub CLI's config are left as they are. Every `run_agent` and `run_skill` Step's policy allows `git push`,
`gh pr` and `gh issue`, so Claude Code and Antigravity don't stop the command themselves. A push git or the forge rejects keeps the local commit, and the session sees git's reason.

The launcher writes a `pre-push` hook (marker `# aw-sindri pre-push guard (LN-LCH1)`) into the hooks directory git resolves for the Step's worktree. It acts only where
`AW_SINDRI_WORKTREE` is set, so your own pushes pass. It refuses a push to `main`, `master` or the remote's default branch, and a push whose commits
`sindri scrub --pushed` doesn't pass (or when `sindri` isn't on `PATH`). It replaces the earlier hook with the same marker, which refused every Step push with
`SND-LAUNCH-023`. A repo with its own `pre-push` hook keeps it, and Sindri's two checks don't run there. `sindri doctor` then warns on the line `pre-push:<repo>`, and its fix names both checks:
refuse a push to `main`, and run `sindri scrub --pushed <local sha>:<remote sha> || exit 1` for each pushed ref that is not a delete. The warning goes when a line of the hook that is not a comment
holds `sindri scrub --pushed`. The line is then ok: it says that the hook names the scan, and that the doctor can't check the refusal of `main`. `git push --no-verify` skips the hook.
With `sandbox.mode` on, pushes follow [sindri-sandbox.md](sindri-sandbox.md) instead.

Fact files (engine run-dir facts): before an unattended Step starts, the launcher writes each fact the Step declares as an input and has set into its run directory (`$AW_SINDRI_RUN_DIR`) as `<key without "fact:">.json`, scrubbed and shaped as an API fact read (an object or array as itself, anything else one JSON string); an attended open gets none. When the directory is a git worktree the names are added to that worktree's local `info/exclude` (never the repo's `.gitignore`), and a name git tracks refuses the launch with `SND-LAUNCH-029` (the file is never overwritten; our own untracked file from an earlier attempt is rewritten). The launcher also makes `$AW_SINDRI_RUN_DIR/.sindri-out/` and adds `/.sindri-out/` to the same exclude file: the agent writes each output it reports (`--output fact:x=$AW_SINDRI_RUN_DIR/.sindri-out/x`) there, so outputs never show up as untracked work in `git status`, the clean-tree checks or the worktree removal check.

**Writable and denied paths.** The `claude-settings-file` policy allows `Edit`/`Write` under the policy's writable path (the Step's worktree), and renders
`StepPolicy.DeniedPaths` as `Read(//path/**)` and `Edit(//path/**)` deny rules. An entry that can't express a denied read (`codex-overrides`, `none`)
refuses a Step whose `DeniedPaths` is non-empty with `SND-LAUNCH-013`. The engine does not fill the list yet: it has no source for other phases' worktrees (the
sibling worktrees under the line's phase area) or the holdout store's location, so `AgentLaunches.RequestFor` passes none. Plumbing and rendering are in place; the
engine fills the list when those locations exist.

## C# ports

The C# side is `Aw.Sindri.Core/Launch` (the catalog, `BuildArgv`, the ports), `Aw.Sindri.Infrastructure/Launch` (the launcher, the tmux host, the
viewers, detection, `launch init` and `show`) and `Aw.Sindri.Features/Launching` (the open flow and doctor's rows).

- **Terminal detection** runs in this order: no GUI session means `print`; on macOS the registered default terminal (`default-terminal`; a `.command` file opens in Warp when Warp is that default); on Linux the terminal `$TERM_PROGRAM` names in `terminals.json`,
  then `$TERMINAL` when on `PATH`, then `x-terminal-emulator` when on `PATH`, resolved through its symlink chain (`readlink -f`; a Warp named by `$TERM_PROGRAM` (`WarpTerminal`, `warp`, `warp-terminal`), `$TERMINAL` or that target keeps the `warp` kind). `aw-meta-launch --init-launcher` follows the same order; then Warp when present, because nothing else resolved; the first row of `terminals.json` on the login PATH; else `print`. The default terminal comes first (owner, 2026-11-30). A `$TERMINAL` or
  `x-terminal-emulator` that `terminals.json` knows uses that row's argv, otherwise the generic `<bin> -T {title} -e {cmd...}`.
- **MCP at launch** (the entry's `mcp` form): `claude-config-file` writes `<home>/launch/mcp-<launchId>.json` (0600, no token, deleted with the launch and
  swept when stale) and adds `--mcp-config <file>`; `codex-overrides` adds typed `-c mcp_servers.sindri.*` overrides; `agy-plugin` is in [Antigravity and MCP at launch](sindri-agent-mcp.md); `none` adds nothing. Both name
  `http://127.0.0.1:<port>/sindri/mcp` and the `X-Sindri-Repo` header only. The Step run header and the `sindri-step` server are a later phase (BA-1 of the
  blocks-over-MCP spec).
- **The item's launch block** (`GET /sindri/items/{id}` `launch`, UI spec E-2) is computed at read from projections (`LaunchOptions.For`): modes (open,
  attach, resume), the default agent and why, the live session, the resumable session id (once the item was handed back), the confirm window and what
  would block an open now.
- **Doctor** prints `launcher` (viewer and config problems), `launcher:agents` (each entry's resolved bin, the Steps that would park) and
  `launcher:adoption` (opens of the last 30 days by viewer and agent).
  When tmux can't run an agent, it also prints `launcher:tmux`. The words come from `TmuxProblem`, which a failed start, the card and the New agent form use too:
  tmux is missing, too old, does not run, or did not answer in time.
- **The old `profile approve` preview** (gone with the approval step, #2258) showed, for each added or changed `agents.<id>.stepArgvHash`, the entry on this box that has the hash, or "no entry on this box
  has the hash" (L-16).

## Starts at once

The launcher sets up 2 starts at a time (`LaunchTimings.AtOnce`). Each start checks out the whole repo, so eight at once made each one pass its limit.

- The other requests wait in order in `LaunchWork`. `LaunchWork.TakeDue` takes the oldest one out when a place is free.
- A start's 120 s deadline counts from the moment it leaves the queue. One launch may take 90 s of it.
- A request that waits 5 minutes (`LaunchRules.QueueLimit`) fails with `SND-LAUNCH-007`.
- An attach makes no checkout, so it does not wait.
- A workflow step's launch does not go through this queue.
- When a card's first start runs out of time, `CardColumnStarts.Again` asks for a new one with the same message. After 3 starts the card says "the agent didn't start", and the message waits for a press of Start.

## Stop ends the session

`Launcher.Stop` kills the tmux session (one already gone counts as stopped), and only then records `session.ended` with reason `exit` (exit code null) through `LaunchStopEnd`, so the launch stops being live at once and the 120 s silence sweep never marks it `lost`. It records nothing when the host stop failed (the agent may still run: its heartbeat or the sweep decides), when the launch's row isn't live (never started, failed, or already ended), or when the sweep ended it first.

When `sindri serve` stops, the agent sessions keep running (issue 6025). Each goes on in its tmux session under `sindri session wrap`, which sends a heartbeat every 30 s and reads the new port from `control.json` after one fails. The wrap holds a 30 minute lease: when no Sindri answers it for 30 minutes, it ends its agent. A heartbeat that is refused or fails is noted in `launch/wraps/<launch>.log` under Sindri's home, never on the agent's terminal (issue 6707). A wrap that can't write there writes `launches/<launch>.wrap.log`. Both are deleted when the launch ends and swept when stale. The next start finds the launch live in the ledger and watches it again.

A stop still ends some sessions. `SessionsToEnd` picks them by `LaunchRules.EndsOnStop`:

| Case | What ends |
|------|-----------|
| `sindri stop`, a signal, `sindri restart` | Each sandboxed session: its network can't outlive the process yet, and its wrap has no lease |
| `sindri stop --agents` | Every session of this home: the launches the view shows, the ones this process started or is starting, and every launch with this home's secret file whose tmux session exists (`ILaunchShutdown.StopEvery`) |
| The profile's `launch.keepOnStop: false` | The same, on every stop |

Serve ends them while it still holds the lease (`ILaunchShutdown.StopAll`, bounded to 20 s), each through the same `Stop`, also a session that a process before this one started. It records these ends with reason `interrupted`, not `exit`, and a graph step whose session ended that way fails as interrupted with its branch and saved question. The heartbeat sweep decides for a host that serve can't ask (a terminal window).

A stop of every session never says that all ended when nobody saw one end. The response names the launches whose session tmux still has (`agentsLeft`) and the launches that tmux gave no answer about (`agentsUnchecked`), or says that the 20 s ran out (`agentsUnconfirmed`). `sindri stop` prints them and exits 1. A launch that Sindri recorded as lost is asked and ended like any other while its session still runs. A session of another home, or one a person started on the same tmux server, is not this home's launch and stays.

While Sindri is stopped, nobody listens: a hook report or the agent's exit that arrives then is dropped (the wrap tries the exit 3 times, 1 s apart). A session that ended in the gap ends as `lost` after the next start.

## Claude Code's trust prompt

Claude Code stops at "Is this a project you created or one you trust?" in a directory it hasn't seen, and a launched Step has no one to answer. Before a `claude-code` Step starts, the launcher marks its worktree trusted: `projects[<absolute path>].hasTrustDialogAccepted = true` in `~/.claude.json` (`$CLAUDE_CONFIG_DIR/.claude.json` when that variable is set). `ClaudeCodeTrust` edits only that key: it takes the advisory lock `.claude.json.sindri.lock`, re-reads the file right before writing (a running Claude rewrites it too), writes a temp file in the same directory and renames it over the original keeping its mode, and writes nothing when the key is already true. A file that doesn't parse, or isn't an object at those keys, is left untouched and the launch fails with SND-LAUNCH-024 (fix: accept the prompt once by hand, or repair the file). When the worktree is removed, its entry is removed the same way. Human opens and other agents trust nothing.

## Antigravity workflow steps

Set `agent` to `antigravity` or `agy` in a `run_agent` node. Use the canonical ID `antigravity` for `workflow.agent.target`. The interactive form uses `--prompt-interactive`. The built-in Step form uses `--print` for one turn. It disables slash command expansion, passes the model when specified and scopes the command permissions to the requested report and Git operations. The MCP registration uses the local Sindri endpoint and launch headers. It passes `--dangerously-skip-permissions`.

The default owner-copy sandbox puts a temporary `.gemini` in the launch. It copies the current access token without its refresh token and stages a repo-scoped MCP configuration. The original login, settings and hooks stay out of the launch directory. Use `agy login` when the token expires. The sandbox keeps the profile's host and resource restrictions. Login copies follow the standard release and stale-launch cleanup.

This form supports default-mode workflow steps in their own worktree. It refuses unrecognized grants, denied paths, additional read-only repositories, skill turn markers and other permission modes. Separate sandbox login and T3 are not implemented for this target.
