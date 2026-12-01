# Problem feed: how a hook reports a repeating problem to aw-meta

A hook that tells the agent the same thing again and again can report it as a problem. aw-meta turns the report into
`problem.opened`, `problem.changed` and `problem.resolved` events, on edges only (issue 4664, item 7). The retry guard
(`docs/hooks/retry-guard.md`) was the first producer. This page is the contract for the others.

## Where it lives

One file per producer per session: `$AW_STATE_DIR/problem-feed/<producer>/<session id>.json`. The folder is 0700 and the file
0600. A producer name matches `^[a-z][a-z0-9-]{0,63}$`. A session id matches `^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$`, or the
writer writes nothing. The retry guard keeps its own file, `retry-guard/<session>.json`, with its own shape and path.

Two hooks never share a file, so a hot hook on one producer never waits for another producer. The writer is
`pf_update` in `config/lib/problem-feed.sh`. It takes the mkdir lock `<file>.lock` (lifted from `rg_lock` in
`config/lib/retry-guard.sh`), reads the file, runs a jq program on it, writes `<file>.tmp.<pid>` and renames it over the file.
Readers take no lock and never see half a file. A hook sources the lib only when it has something to write.
`scripts/install-context-guard.sh` copies the lib, `locks.sh` and `heavy-config.sh` into `lib/` beside the installed hook.

turn-origin removes feed files older than 24 h, as it does for the guard files. The `<session>.synced` marker that
`meta-stop-gate.sh` leaves is the retry-guard folder's marker (`docs/csharp/meta.md` "Retry guard problems").

## Fields

The same fields the retry guard writes, in the same shape. aw-meta reads only the ones in the second row group.

| Field | Meaning |
|-------|---------|
| `version` | `1`. A file with another version never resolves anything (see "Corrupt files"). |
| `policy` | `<producer>/1`. |
| `session`, `provider`, `updatedAt` | Session id, provider (`AW_PROVIDER`, default `claude`), ISO time of the last write. |
| `problems` | Object, always present, `{}` when nothing is open. Each value has the fields below. |
| `problems.*.key` | `<session>\|<kind>\|<resource>\|<policy>`. The policy segment keeps producers apart. |
| `problems.*.kind`, `resource`, `tool` | What kind of problem, on what, with which tool (`""` when none). |
| `problems.*.failures`, `denies`, `advisories` | Counts. aw-meta tiers a problem by `failures`: `1`, `2-3`, `4+`. A producer that never denies counts the times it told the agent in `failures` and `advisories`, and `problem.escalated` never fires for it. |

## Producers

| Producer | Hook | Kind | Resource | Count |
|----------|------|------|----------|-------|
| `context-guard` | `config/hooks/context-guard.sh` | `context-high` | `main` | nudges so far |

`context-guard` writes after the byte-growth gate and the token read, never on the skip path, and takes no lock there. Past the
threshold, each nudge adds 1 to `failures` and `advisories` of the one problem
`<session>|context-high|main|context-guard/1`. The resource is always `main`: a subagent's hook reads the lead's transcript,
so the tokens belong to the session, and one key keeps a subagent from resolving the lead's problem. A full check under the threshold (a clear or a handoff) sets
`problems` to `{}`, but only when the feed file exists. The nudge text and `context-guard/fires.jsonl` do not change.

Lane sessions are skipped: with `AW_META_LANE` set the hook writes no feed file, because `aw-meta watch` already raises
`context.high` and `context.ok` for lanes.

## Corrupt files

`problem-sync` unions the problems of the retry guard file and every feed file of the session and does one claim on
`problem.sync.<session>`. A feed file that does not parse, has another version, has no `problems` object or cannot be opened
keeps that producer's remembered keys open (the policy segment of a key names the producer). It never resolves them. The
other files sync as usual and the response carries a warning. If every file of the session is unusable, nothing is written.
