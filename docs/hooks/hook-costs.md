# Hook cost records

Every hook call the toolkit can time leaves one line in a per-session file: which hook, how long it ran, its exit code
and how many bytes it printed (issue 4256). The record holds counts, ids and codes only. Later readers (`aw-meta hook-costs`,
the budgets and notices of a later PR) code against this document, so a change to a field here is a change to their
contract: bump `v`.

## Where it lives

`$AW_STATE_DIR/hook-costs/<session id>.jsonl` (default `AW_STATE_DIR` is `~/.agentic-workflow`). With neither
`AW_STATE_DIR` nor `HOME` set, nothing is written.

- The folder is 0700 and each file 0600. A session id must match `^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$` (the retry guard's
  rule). A call whose payload has no such id goes to `_nosid.jsonl`, with `"sid":null`.
- The writer opens only a regular file, or creates one. A symlink, FIFO or device at the file's path is never opened, so
  the call writes nothing. An unwritable folder also writes nothing. None of these change what the hook prints or exits with.
- One line per call, about 210 bytes (the example below is 209), appended with one `printf >>`. Lines stay far under `PIPE_BUF`, so parallel hooks of one
  session never mix their lines.
- **Size cap.** Past `AW_HOOK_COST_MAX_BYTES` (default 4194304, 4 MiB) a session file gets a `<file>.full` marker, and from then
  on the writer stops at one `[ -e ]` test. The size is checked on about 1 write in 64 (one `wc -c`), so a file can pass the cap
  by up to about 64 lines before the marker appears.
- **Retention.** A file or marker older than 14 days (by mtime) is removed. Only a `SessionStart` (Cursor `sessionStart`)
  record runs that sweep, never a per-tool call.
- `AW_JUDGE_CHILD` set (a hook run by the judge's own model call): nothing is written. `AW_HOOK_COST_DISABLE=1`: nothing is
  written. The writer never calls judge, aw-meta or any other toolkit CLI.

## Fields

```json
{"v":1,"ts":1795510634,"hook":"done-gate","hv":"a8e6375f","provider":"codex","event":"Stop","sid":"019a7c2e-codex-0001","rc":0,"us":55087,"out":0,"err":139,"call":"019a7c2e-codex-0001:41210:1795510634.068369"}
```

| Field | Type | Meaning |
|---|---|---|
| `v` | integer | The record format, `1`. |
| `ts` | integer or null | Unix seconds when the call ended. `null` on a bash with no clock builtin (bash 3.2, macOS `/bin/bash`). |
| `hook` | string | The hook: the owner tag without `aw:` (`trait-check-edit`, `trait-check-stop`) when the command carries one, else the script name without `.sh`. Only `[A-Za-z0-9._:-]`, at most 64 characters. |
| `hv` | string or null | The installed hooks' version: the first line of `<hooks>/lib/VERSION`, which the installers write (the toolkit commit, 8 hex characters, or `unknown`). `null` when the file is missing, as in a repo checkout. |
| `provider` | string | `claude`, `codex` or `cursor`. |
| `event` | string or null | The payload's `hook_event_name` (`Stop`, `PreToolUse`, `sessionStart`, ...). `null` when the payload has none. |
| `sid` | string or null | The session id, `null` in `_nosid.jsonl`. |
| `rc` | integer or null | The hook's exit code as the host sees it, before an adapter maps it. `null` only for a value that is not a number. |
| `us` | integer or null | Wall time of the hook in microseconds, from `EPOCHREALTIME`. `null` means unknown (no `EPOCHREALTIME`, bash 3.2), never 0. Readers count `null` apart. |
| `out` | integer or null | Bytes the hook wrote to stdout. |
| `err` | integer or null | Bytes the hook wrote to stderr. |
| `call` | string or null | The call's id, `<sid>:<pid>:<t0>`: the exact `AW_HOOK_CALL` value the hook saw (below). `null` only for a value that fails its rule. |

`judge` and `cache` fields stay absent until a later PR, when the hooks report them. A reader ignores a field it does not know.

### What `us`, `out` and `err` cover

- **Codex and Cursor** (the adapter, below): the canonical script only, without the adapter's own `jq` work. `out` and `err`
  count the captured text the way the adapter reads it, with trailing newlines dropped (`$(cat file)`).
- **Claude Code** (the wrapper, below): the canonical script only, without the wrapper's start-up. `out` and `err` count every
  byte the script wrote.

## `AW_HOOK_CALL`: tying a judge decision to a record

While records are on, the hook runs with `AW_HOOK_CALL=<sid>:<pid>:<t0>` in its environment. A hook that calls the judge
passes it on, so a later PR can store it on the decision row. The writer puts the same string in the record's `call`, so a
reader joins a decision to its record on `decision.hook_call == record.call`. No other join works: a record has no pid, and
its `ts` is the end of the call in whole seconds.

- `sid`: the session id when it passes the rule above, else `_nosid`.
- `pid`: the process id of the shell that runs the hook: the wrapper on Claude, the adapter on Codex and Cursor.
- `t0`: the start time the record's `us` is measured from: `EPOCHREALTIME`, with a dot even where the locale prints a comma. With
  no `EPOCHREALTIME` (bash 3.2), whole seconds; only there does it fork, a `date +%s`.
- The shape is `^[A-Za-z0-9._-]{1,128}:[1-9][0-9]{0,9}:[0-9]{1,20}(\.[0-9]{1,9})?$`, what the judge's `HookCall` accepts.
- Not set with `AW_JUDGE_CHILD` set, with `AW_HOOK_COST_DISABLE=1`, or with `lib/hook-cost.sh` missing. A value the hook's
  caller had is never passed on in those cases.
- `aw_hook_cost_call <sid> <t0>` in `config/lib/hook-cost.sh` builds it, with builtins only. `hook-run.sh` exports it to the
  script; `aw_adapter_run` exports it in the subshell that runs the child hook. The command lines stay as they are.

## Never stored

The payload, the prompt, the tool command, stdout or stderr text, the working directory, file paths. Only the fields above.
`config/hooks/tests/hook-costs.test.sh` plants a `ghp_` token and a prompt sentence in a payload and checks that neither
reaches `hook-costs/`.

## Where the records come from

One writer, `aw_hook_cost_record` in `config/lib/hook-cost.sh`, and two call sites.

`aw_hook_cost_record <hook> <event> <sid> <rc> <t0> <out-bytes> <err-bytes> [call]` takes the provider from `AW_HOOK_PROVIDER`
(default `claude`) and `t0` as an `EPOCHREALTIME` value (empty when unknown). It uses bash builtins only on the write path, so
it works with `PATH` empty. It runs in a subshell with `set +eu`, its output discarded and `|| true`, as
`config/lib/failopen.sh` does: nothing it hits can change the caller's exit code or output. Two steps fork and only when they
apply: `mkdir` the first time the folder is missing, and the sampled `wc -c` of the size cap.

1. **Codex and Cursor: every hook.** `aw_adapter_run` (`config/hooks/adapters/common.sh`) already runs the hook as a child and
   captures its exit code, stdout and stderr. It calls the writer after that, with the same text. The command lines in
   `hooks.json` do not change, so the hash Codex trusts a hook by stays the same.
2. **Claude Code: the wrapped hooks only.** `config/hooks/hook-run.sh <id> <script> [args...]` sits in front of the script in
   the command line. It reads stdin once, runs the script with that text on its stdin, and passes stdout, stderr and the exit
   code through unchanged. A missing script still exits 127.

### How the wrapper passes output

The wrapper uses pipes only, never a temp file (issue 4621). A full or unwritable `TMPDIR` can't empty a hook's output, and a
killed wrapper leaves no file behind.

- **stdin.** The payload reaches the script through a pipe, byte for byte, with no newline added.
- **stdout and stderr.** One reader per stream prints the text to the wrapper's own stdout or stderr and counts its bytes. A
  reader keeps the text until the stream ends, then prints it once.
- **Exit code.** The script's own. `1` when the result pipe ends without one.
- **`TERM` and `INT`.** The wrapper sends the signal on to the script's pid, so the script's own trap runs. The wrapper ends
  when the script does and exits with what the script returned: `143` or `130` when the signal ended it. The wrapper still writes the record.
  Whether Claude Code signals the one pid or the process group at a hook timeout is unknown; both give the same result.

Limits:

- The wrapper drops a NUL byte in the payload or in the output. bash can't hold one in a variable. The 10 wrapped hooks read and
  write JSON, which has none.
- The wrapper returns when both streams end. A script that leaves a background process with its stdout or stderr open keeps
  the wrapper waiting for that process. The wrapped hooks send such output to `/dev/null` or a file.
- bash older than 4.1 (macOS `/bin/bash` 3.2) reads the payload one byte per call. That takes about 0.35 s for 1 MiB,
  against 0.05 s. Only bash 5.2 has run the signal tests.

### Which Claude hooks are wrapped

`aw_hook_cost_wrapped <id>` in `config/hooks/adapters/install-lib.sh` holds the list. A wrapped hook runs at most once per turn,
or the wrapper's ~7 ms is under 10% of its own cost:

| Hook (owner tag) | Event |
|---|---|
| `aw:judge-health`, `aw:sindri-nudge` | SessionStart |
| `aw:prompt-sort`, `aw:sindri-tasks`, `aw:turn-origin` | UserPromptSubmit |
| `aw:done-gate`, `aw:trait-check-stop` | Stop |
| `aw:scope-gate` | PreToolUse `Agent` |
| `aw:send-gate` | PreToolUse `SendMessage` |
| `aw:trait-check-edit` | PostToolUse edits |

Never wrapped: the Bash safety group (`block-destructive`, `block-push-main`, `detect-secrets`, `rtk-rewrite`, written by
`providers/claude/install-hooks.sh`, whose command lines do not change), the policy hooks (`retry-gate`, `dup-script-gate`), the
per-tool hooks (`context-guard`, `external-write-guard`, `retry-record`, `fleet-state`) and every other hook. Why: on Claude a
missing wrapper exits 127, a non-blocking error, so the call goes through. And a hook on every Bash call would pay ~7 ms each
time. `git-context` and `prism-context` stay unwrapped too: their installer adds them only when absent, so a wrap would reach
fresh installs only.

## Fixture

`config/hooks/tests/fixtures/hook-costs/` holds a state folder's worth of records for readers' tests:

- `sess-a1b2c3.jsonl`: Claude hooks, one `"us":null` row and one deny (`"rc":2`).
- `019a7c2e-codex-0001.jsonl`: Codex hooks (safety hooks included, through the adapter), one `"hv":null` row, and a truncated
  last line with no newline (a write cut short). A reader skips that line and counts it.
- `_nosid.jsonl`: one Cursor row with `"sid":null`.
