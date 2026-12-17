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
- One line per call, 200 to 260 bytes (a real Claude line is 255, 261 with an `hv`, because the session id appears in `sid` and in `call`; the example below is 209), appended with one `printf >>`. Lines stay far under `PIPE_BUF`, so parallel hooks of one
  session never mix their lines.
- **Size cap.** Past `AW_HOOK_COST_MAX_BYTES` (default 4194304, 4 MiB) a session file gets a `<file>.full` marker, and from then
  on the writer stops at one `[ -e ]` test. The size is checked on about 1 write in 64 (one `wc -c`), so a file can pass the cap
  by up to about 64 lines before the marker appears.
- **Retention.** A file or marker older than 14 days (by mtime) is removed. A `SessionStart` (Cursor `sessionStart`)
  record runs that sweep, and so does the first record of each UTC day on the box, so a box whose sessions run for weeks
  still sweeps. An empty stamp file `.swept.<day>` (days since 1970) in `hook-costs/` marks the day as swept; every
  other record costs one `[ -e ]` test. The day comes from the record's time. bash below 4.2 has no
  clock builtin, so there it comes from `date +%s`. Only when that fails too is `ts` null, and then only a `SessionStart` sweeps.
- `AW_JUDGE_CHILD` set (a hook run by the judge's own model call): nothing is written. `AW_HOOK_COST_DISABLE=1`: nothing is
  written. The writer never calls judge, aw-meta or any other toolkit CLI.
- **A Sindri Step keeps no records.** The sandbox plan lists `hook-costs` as absent (`HookInventory`, `StatePathKind.Absent`): the
  folder is not mounted into a Step, by design. `config/lib/hook-cost.sh` therefore writes nothing there, and neither do the
  watchdog markers under `hook-costs/wd/` or the over flags under `meta/hook-costs/over/`. `aw-meta hook-costs` never shows
  a Step's hooks, so a Step's hook time is not measured at all.

## Fields

```json
{"v":1,"ts":1795510634,"hook":"done-gate","hv":"a8e6375f","provider":"codex","event":"Stop","sid":"019a7c2e-codex-0001","rc":0,"us":55087,"out":0,"err":139,"call":"019a7c2e-codex-0001:41210:1795510634.068369"}
```

| Field | Type | Meaning |
|---|---|---|
| `v` | integer | The record format, `1`. |
| `ts` | integer or null | Unix seconds when the call ended. On bash 3.2 (macOS `/bin/bash`), which has no clock builtin, one `date +%s` reads it; `null` only when that fails too. |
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

| `skip` | `1`, or absent | Present only on a call the budget skip answered: the hook did not run (see "Budget skip"). Such a record has `rc` 0, `out` 0 and `err` 0, and `us` is the time the check took. |
| `wd` | `1`, `0`, `null` or absent | `1` marks a call the hook's own watchdog ended (see "Watchdog kills"); such a record has `rc` 0, and `us` is about the watchdog's budget. The writer never writes `0` or `null`; a reader takes them, like an absent `wd`, as no kill. |

A line is left out and counted as invalid when its `ts` is neither absent, `null` nor a whole number from 0 to 253402300799 (the last second of
the year 9999): `99999999999999999999` and `2.5e11` are invalid lines, `0` is a record dated 1970. A line whose `wd` is present and is not `null`, `0` or `1`
is invalid too; `null` and `0` mean no kill, like an absent `wd`.

`judge` and `cache` fields stay absent until a later PR, when the hooks report them. A reader ignores a field it does not know.
`skip` and `wd` came in that way, so `v` is still `1`.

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

- `sid`: the session id when it passes the rule above, else `_nosid`. The lib checks the rule under `LC_ALL=C`, as the
  writer does, so a non-ASCII id is `_nosid` in every locale.
- `pid`: the process id of the shell that runs the hook: the wrapper on Claude, the adapter on Codex and Cursor.
- `t0`: the start time the record's `us` is measured from: `EPOCHREALTIME`, with a dot even where the locale prints a comma. With
  no `EPOCHREALTIME` (bash 3.2), whole seconds; only there does it fork, a `date +%s`.
- The shape is `^[A-Za-z0-9._-]{1,128}:[1-9][0-9]{0,9}:[0-9]{1,20}(\.[0-9]{1,9})?$`, what the judge's `HookCall` accepts.
- Not set with `AW_JUDGE_CHILD` set, with `AW_HOOK_COST_DISABLE=1`, or with `lib/hook-cost.sh` missing. A value the hook's
  caller had is never passed on in those cases.
- `aw_hook_cost_call <sid> <t0>` in `config/lib/hook-cost.sh` builds it, with builtins only. `hook-run.sh` exports it to the
  script; `aw_adapter_run` exports it in the subshell that runs the child hook. The command lines stay as they are.

## Watchdog kills

Four hooks end themselves after a wall-clock budget: `done-gate` (10000 ms), `prompt-sort` (4000 ms), `sindri-nudge`
(4000 ms) and `sindri-tasks` (1500 ms). The hook kills its own work, logs the fail-open cause `timeout` and exits 0. So
its record has `rc` 0 and a `us` near the budget: the same as a slow call that ended by itself. `"wd":1` tells the two
apart (issue 4630).

1. At the kill the hook calls `aw_failopen <hook> timeout` (`config/lib/failopen.sh`), as before. With `AW_HOOK_CALL`
   set, that call also makes the empty file `$AW_STATE_DIR/hook-costs/wd/<AW_HOOK_CALL>`. The folder is 0700.
2. `aw_hook_cost_record` tests for the file named by the record's `call`. When it is there, the record gets `"wd":1`
   and the file is removed.

The test is one `[ -f ]` per record. Only a kill forks: one `mkdir` the first time, one `rm`. No hook script and no
command line changed, and no exit code. A hook added later with its own watchdog gets the field when it logs the cause
`timeout` through `aw_failopen`.

What gets no `wd`:

- A call with no `AW_HOOK_CALL`: records are off (`AW_HOOK_COST_DISABLE=1`, `AW_JUDGE_CHILD`), or the hook runs bare.
  No marker is written, and no record either.
- A session past its size cap (`<session>.jsonl.full`): no marker and no record.
- A call the host's timeout ended. The hook's watchdog did not fire, so the call stays an ordinary timed call, inside
  the p95. Its `rc` is what the hook returned. `done-gate`, `prompt-sort` and `sindri-tasks` trap `TERM`, end their
  work and exit 0, so their record has `rc` 0. A hook with no trap for the signal ends by it, and the record has `rc`
  143 (`TERM`) or 130 (`INT`).
- An `AW_HOOK_CALL` of another shape than `<sid>:<pid>:<t0>` (a `/`, a newline, a missing part): nothing is written
  and nothing is read. The shape is the one under "`AW_HOOK_CALL`" above. Both sides check it under `LC_ALL=C`, so a
  call id with a non-ASCII character makes no marker in any locale.
- No state folder (`AW_STATE_DIR` and `HOME` unset or empty), or a `wd` folder that is a symlink: nothing is written.

Both sides follow a `hook-costs` folder that is a symlink to a folder: the marker goes where the records go.
A link that points nowhere gets no marker and no record.

One case gets a `wd` it should not have. The watchdog fires in the same instant the hook ends by itself: the marker
is there, so the record says `wd` 1 for a call that finished. The fail-open log has a `timeout` row for it too.

The marker never changes a hook's result. `aw_failopen` makes it in a subshell with its output discarded, and a failed
`mkdir` or write is ignored.

A marker whose record was never written stays until a sweep (a `SessionStart` or the day's first record) removes it, 14 days later. A marker has
no content, and a call id is never used twice, so a stale one marks no other call.

`aw-meta` counts these calls apart, out of the p50 and p95, against the `watchdogKills` budget (`docs/csharp/meta.md`
"Hook costs and budgets").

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
   code through unchanged. A missing script still exits 127 (the wrapper tests for it first, because bash 3.2's `exec` says 126).

### How the wrapper passes output

The wrapper uses pipes only, never a temp file (issue 4621). A full or unwritable `TMPDIR` can't empty a hook's output, and a
killed wrapper leaves no file behind.

- **stdin.** The payload reaches the script through a pipe, byte for byte, with no newline added.
- **stdout and stderr.** One reader per stream prints the text to the wrapper's own stdout or stderr and counts its bytes. A
  reader keeps the text until the stream ends, then prints it once.
- **Exit code.** The script's own. `1` when the result pipe ends without one.
- **`TERM` and `INT`.** The wrapper sends the signal on to the script's pid, so the script's own trap runs (`TERM` only on bash 3.2, see Limits). The wrapper ends
  when the script does and exits with what the script returned: `143` or `130` when the signal ended it. The wrapper still writes the record.
  The signal goes to the script's pid only, so a `TERM` sent to `hook-run.sh` alone (nothing does that today) makes a hook with a `TERM` trap wait for its foreground command before the trap runs.
- **What Claude Code sends at a hook timeout** (measured on Claude Code 2.1.333 at a `UserPromptSubmit` timeout, issue 4621;
  other events untested). It sends `TERM` to the whole process group of the `sh -c` that runs the command line.
  So the script and every child get it straight from the host (no hook leaves the group today). At a timeout it never sends
  `INT`. About 1.4 s later a `KILL` ends whatever is left. The `KILL` is a deduction: a hook that traps every other signal
  stops its heartbeat with nothing trapped. The host drops anything the hook prints after the `TERM`. A block that a `TERM`
  trap prints is not used, so a timeout fails open. Esc or Ctrl-C during a hook was not measured.
- A script whose `TERM` trap runs longer than about 1.4 s dies by that `KILL` before the wrapper writes its record. That loses the
  record; it doesn't change the result.

Limits:

- The wrapper drops a NUL byte in the payload or in the output. bash can't hold one in a variable. The 10 wrapped hooks read and
  write JSON, which has none.
- The wrapper returns when both streams end. A script that leaves a background process with its stdout or stderr open keeps
  the wrapper waiting for that process, so a wrapped hook redirects its background jobs. The wrapped hooks send such output to
  `/dev/null` or a file. A `TERM` or `INT` after the script has exited still ends the wrapper at once (exit `143` or `130`,
  record written), whatever child holds the streams.
- On bash older than 4.1 a NUL byte ends the text read at that point (the rest of that stream is lost, not skipped).
- A hook can end on `TERM` or `INT` while a background child still holds its stderr. bash 3.2 does that to a redirected `&`
  job: its saved descriptors stay open. The wrapper then waits 1 s for the result and ends with the hook's exit code, with `err` null. When
  the child holds stdout, the wrapper ends with `143` or `130` after that 1 s, and `out` and `err` are null. The hook's stderr
  can then arrive after the wrapper has exited.
- bash older than 4.1 (macOS `/bin/bash` 3.2) reads the payload one byte per call. That takes about 0.35 s for 1 MiB,
  against 0.05 s.
- On bash 3.2 the script starts with `INT` and `QUIT` ignored, because bash 3.2 starts a process substitution that way. A
  shell can't trap a signal it inherits as ignored, so an `INT` never reaches the script's trap and the script runs on.
  `TERM` works. At a timeout the host sends only `TERM`, so a timeout works the same as on bash 5.
- bash 3.2.57 (the `bash:3.2` Docker image, on Linux) ran eight checks by hand. They were passthrough, a NUL in the payload
  and in the output, closed stdin, 1 MiB of stdin, a missing script, `TERM` and `INT`. All match bash 5.2 except `INT`,
  above. Nobody has run them on a Mac yet.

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
time. `git-context` stays unwrapped too: its installer adds it only when absent, so a wrap would reach
fresh installs only.

## Budget skip

Off by default: a hook's `enforce` setting is `notice`, so a hook over its budget only gets a notice
(`docs/csharp/meta.md` "Hook costs and budgets"). The owner can set `enforce` to `skip` for one advisory hook. Then the wrapper and the adapters stop running that hook in a session
in which it is over. The skip lasts as long as the session's flag stays ("How long it lasts, and the way back").

**What must hold.** `aw_hook_cost_skip <hook> <event> <sid> <t0> [call]` in `config/lib/hook-cost.sh` is the one check.
`hook-run.sh` (Claude) and `aw_adapter_run` (Codex, Cursor) call it right before they would run the hook. It says skip only
when all of these hold:

1. The hook is on the lib's advisory list (`aw_hook_cost_advisory`): `judge-health`, `sindri-nudge` and `sindri-tasks`.
   These hooks only print context for the model. They never deny, and they write nothing another hook reads. The list is
   the `advisory` list of `config/policy/hook-budgets.json`; `config/hooks/tests/hook-budget-skip.test.sh` pins the two
   together. `prompt-sort` is not on it: `judge prompt-sort` writes the session's sort file, and `done-gate` reads
   `requirements.uiEvidence` from that file. A skipped `prompt-sort` would take away a gate's input.
2. The payload has a session id that passes the record's rule.
3. `$AW_STATE_DIR/meta/hook-costs/over/<session>.<hook>` is a regular file whose first line is `enforce skip`. `aw-meta`
   writes that line when three things hold. The hook is over a budget in that session. Its `enforce` setting is `skip`.
   And the session holds at least 20 timed calls of the hook (`MinTimedCallsToSkip` in `HookBudgetRules.cs`): calls the
   hook ran, with a known time. Under 20 calls the p95 is the slowest call, so one slow call would turn the hook off for
   the whole session. The over notice and the flag file don't wait for the 20 calls; only the skip line does.
4. `AW_HOOK_SKIP_DISABLE` is not `1` in the session's environment.
5. Records are on: `AW_HOOK_COST_DISABLE` is not `1` and `AW_JUDGE_CHILD` is not set. `AW_HOOK_COST_DISABLE=1` turns the
   whole feature off, the skip too, so the hook runs. Each skipped call then has its record, and `skip:N` in
   `aw-meta hook-costs` counts them all.

Any doubt runs the hook: no state folder, a symlink at the flag's path, a flag that can't be read.

**A mandatory hook is never skipped.** The lib has no list of mandatory hooks to get wrong: it skips only the three names
above, so the safety group, the gates and every hook added later always run. No file and no environment variable changes
that. `aw-meta` also never writes a flag for a hook on the `mandatory` list. The suite forges a skip flag for every name on
that list and checks that the hook still runs and still denies, through the wrapper and through the Codex adapter.

**What a skipped call does.** The caller exits 0 and prints nothing, as if the hook had nothing to say. The lib writes two
lines:

- One cost record with `"skip":1`, `rc` 0 and no bytes.
- One row in `failopen.log` with cause `budget-skip`, the way a hook logs its other fail-open causes:
  `{"ts":"…Z","event":"HOOK-FAILOPEN","hook":"sindri-tasks","cause":"budget-skip","provider":"claude"}`.
  Sindri leaves rows with the cause `budget-skip` out of `sindri sandbox denials` (`FailOpenLog`): the hook did not break, the
  owner's setting skipped it.

One skipped call has no record: a call in a session past its `.full` marker (the size cap). The hook is still over
its budget in that session, so the skip applies. The record file takes no more lines, so that call gets the failopen
row only, and `skip:N` in `aw-meta hook-costs` leaves it out. A session reaches the cap after about 20000 calls.

On Claude Code only the wrapped hooks pass the check ("Which Claude hooks are wrapped"). All three advisory hooks are
wrapped.

**Cost.** With no flag the check is one `case`, one match and one file test: builtins only, no fork, no `jq`, no `aw-meta`
call. A skip reads one line of the flag with `read`, then pays for the record and one `date` for the failopen row.

**How long it lasts, and the way back.** A flag is per session id and hook, so the hook runs again in a new session. A
resumed session keeps its id and stays skipped. Nothing detects the end of a session. A skipped call is out of the p95
and every other budget figure, so the hook never comes back under its budget by itself. The flag stays until one of these:

- The retention sweep removes the session's cost file, 14 days after its last write. The next `aw-meta health` or
  `aw-meta hook-costs` then removes the flag.
- The budget is raised (below).
- `enforce` goes back to `notice` (below).

To run the hook again sooner:

- Set `enforce` back to `notice`. The next `aw-meta health` or `aw-meta hook-costs` rewrites the flag without the skip
  line. Prefer the box file (`hooks.<hook>.enforce`). `AW_HOOK_BUDGET_<HOOK>_ENFORCE` counts only in the environment of
  the process that runs `aw-meta`; a hook never reads it. Two callers of `aw-meta` with different values (the owner's
  shell, a lane's health run) rewrite the flag back and forth.
- Or raise the budget: the same run removes the flag.
- Or set `AW_HOOK_SKIP_DISABLE=1` in the session's environment: no hook is skipped there, at once.
- Deleting the flag file works until the next `aw-meta health` or `aw-meta hook-costs`, which writes it again.

## `aw-meta hook-costs`: text and `--json`

The text table has one row per provider and hook, the most total wall time first, with the columns `provider`, `hook`, `calls`,
`p50 ms`, `p95 ms`, `total ms`, `untimed`, `killed`, `out B`, `err B` and `rc`. After it come one `over budget:` line per budget a
hook is over, and one `NOTICE` line per change this run saw. An over line ends in `[skipped: hooks.<hook>.enforce is skip]` when the
hooks' wrapper skips the hook in that session (`aw-meta health` writes `skipped` in the same place), and in `[must always run: no flag]`
for a hook with no flag file.

`--json` prints one object with these fields:

| Field | Type | What it holds |
|-------|------|---------------|
| `sessions` | number | Session files read. |
| `records` | number | Records the rows sum. |
| `skipped` | object | Lines left out: `cutOff`, `oversize`, `invalid` and `total`. |
| `rows` | array | One row per provider and hook: `provider`, `hook`, `calls`, `unknownTime`, `p50Ms`, `p95Ms`, `totalMs`, `outBytes`, `errBytes`, `rc` (an array of `{rc, calls}`), `budgetSkips` and `watchdogKills`. |
| `over` | array | Every budget a hook is over now: `session`, `hook`, `key`, `value`, `limit`, `flag` (an over flag file exists), `since`, `skipped` (the wrapper skips the hook in that session), and `flagHeldBy` (present when another hook of another session holds the flag's file name). |
| `notices` | array | The changes this run saw, each told once: `session`, `hook`, `key`, `over` (false when the hook came back under), `value`, `limit` and `text`. |

`aw-meta` keeps what it judged in `$AW_STATE_DIR/meta/hook-costs/state.json`. That folder is the box's, not a team's: every team's
`aw-meta health` shows the same `hooks:` line, and `team-migrate` leaves the folder where it is, because the hooks' wrapper reads the
flags at `meta/hook-costs/over/`. The state also holds the size and write time of each over session's file and a fingerprint of the
budget settings: a session whose file and settings did not change is not read again. Two flags that would share one file name
(session `a` with hook `b.c`, session `a.b` with hook `c`) get one file: the one that already holds it keeps it while it stays over (when none holds it, the first by session and hook gets it), the other has `flag`
false, `flagHeldBy` names the holder ("hook b.c of session a"), its `over budget:` line ends in `[no flag: the file name a.b.c belongs to hook b.c of session a]`
and its notice says so. A hook that had a flag and has none now (another hook took the name, or it must always run) gets one notice.

## Fixture

`config/hooks/tests/fixtures/hook-costs/` holds a state folder's worth of records for readers' tests:

- `sess-a1b2c3.jsonl`: Claude hooks, one `"us":null` row and one deny (`"rc":2`).
- `019a7c2e-codex-0001.jsonl`: Codex hooks (safety hooks included, through the adapter), one `"hv":null` row, and a truncated
  last line with no newline (a write cut short). A reader skips that line and counts it.
- `_nosid.jsonl`: one Cursor row with `"sid":null`.
