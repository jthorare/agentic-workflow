# Lens: `fault-handling`

Focus: what happens when a call fails, a file is missing, or the process dies halfway.
Runs when backend, service, async or IO code, a script, or multi-step setup and teardown changes.

## Look for

1. Swallowed errors: an empty `catch`, `except: pass`, `|| true`, a logged error the caller never sees.
2. Catch-to-default: a failure turned into `null`, `[]`, `0` or `false`, so the caller can't tell "nothing" from "broke".
3. Missing cleanup: a file, lock, connection, temp dir or subprocess that stays open when a later step throws.
4. Partial writes: two writes that must both land, with no transaction, rollback or idempotent retry between them.
5. Retries: a retry of a call that isn't idempotent, a retry with no limit or backoff, a retry that hides a real error.
6. Scripts: no `set -e` or an unchecked exit code, an unquoted variable that splits on spaces, a `cd` that can fail
   before a destructive command.
7. Timeouts: a network or subprocess call that can hang forever.

## Do not flag

- An error the caller catches one level up. Read the caller first.
- A generic "add logging" or "add a try/catch" wish with no failure case.

## Proof

Name the failure, the line that misses it and what the user or the data ends up with. Example: "`send()` raises on
the third member: the loop stops, members 4 to 10 get no reminder, and `send_reminders` returns nothing to say so."
