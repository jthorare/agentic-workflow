#!/usr/bin/env bash
# Tests for scripts/worktree-kept.sh (issue 4604): the wrapper that keeps a worktree for the life of one command.
# Everything runs on a scratch repo with one linked worktree under mktemp -d. A stub `aw-meta` is first on PATH: it
# records each call and does the real `git worktree lock` / `unlock`, with the real verb's exit codes (0, and 2 with an
# AW-META-029 line for a path that can't be kept). Covers: keep and release around a passing command; a failing
# command's exit code passes through and the release still runs; TERM to the wrapper stops the command and releases;
# a tree that is already locked is not locked again and not released; a refused keep and a missing aw-meta do not run
# the command (exit 3), and AW_WORKTREE_KEPT_SOFT=1 runs it; the main checkout's refusal passes through; usage errors
# exit 2; --tree given, a subdirectory as --tree, and the default (the current directory's worktree); the command's
# stdout and stdin are its own; a start under `setsid nohup` with no terminal. Several jobs in one tree share the keep
# (one holder file per wrapper under <git-dir>/aw-kept): the first to end leaves the lock, the last one releases; two
# wrappers started in the same instant make one keep and one release; a holder file of a dead pid is dropped; a wrapper
# killed with -9 does not pin the tree once its job is gone, and its job holds the keep while it runs; TERM or -9 while
# aw-meta makes the keep leaves no lock that nobody owns; a lock set by hand is never released, also with a stale
# by-wrapper file; a box with no flock: the order of the queue, a live run is waited for, a dead one is not, TERM at any
# step leaves nothing behind (issue 5365); a git dir that can't be written ends the wait after a few tries, and a state
# folder that can't be written still gets its release, with flock and without (issues 5333, 5365).
# Run: bash scripts/tests/worktree-kept.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SCRIPT="$DIR/worktree-kept.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
has() {
  case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  expected to hold: $3"; echo "  actual:           $2"; fail=1 ;; esac
}
WORK="$(mktemp -d)" && [ -n "$WORK" ] || exit 1
WORK="$(cd "$WORK" && pwd -P)"
# An abort (an unset variable) keeps its own exit code: with a bare `exit $fail` it ended 0.
trap 'rc=$?; find "$WORK" -delete 2> /dev/null; [ "$fail" -eq 0 ] || rc=1; exit "$rc"' EXIT
unset AW_WORKTREE_KEPT_SOFT
. "$DIR/lib/test-portable.sh"   # timeout for macOS (no GNU timeout)

# --- the scratch repo: main checkout $WORK/repo, one linked worktree $WORK/wt ---
g() { git -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false -c init.defaultBranch=main "$@"; }
mkdir -p "$WORK/repo" "$WORK/bin" "$WORK/nobin"
g -C "$WORK/repo" init -q
g -C "$WORK/repo" commit -q --allow-empty -m first
g -C "$WORK/repo" worktree add -q -b job "$WORK/wt"
mkdir -p "$WORK/wt/sub"
REPO="$WORK/repo"; WT="$WORK/wt"
LOG="$WORK/calls.log"

# --- the stub aw-meta: worktree-keep <path> (--reason <text> | --release) ---
cat > "$WORK/bin/aw-meta" <<'SH'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$STUB_LOG"
[ "${1:-}" = worktree-keep ] || { echo "aw-meta stub: unknown command ${1:-}" >&2; exit 2; }
path="$2"
refuse() { echo "error: AW-META-029: The path is not a worktree that can be kept: $1" >&2; exit 2; }
[ -z "${STUB_SLOW:-}" ] || sleep "$STUB_SLOW"
[ "${STUB_REFUSE:-0}" = 1 ] && refuse "$path (refused by the test)"
top="$(git -C "$path" rev-parse --show-toplevel 2> /dev/null)" || refuse "$path is no worktree of the team repo"
[ "$top" = "$path" ] || refuse "$path is no worktree of the team repo"
[ -f "$path/.git" ] || refuse "$path is the main worktree"
case "$3" in
  --release) git -C "$path" worktree unlock "$path" 2> /dev/null && echo "released: $path" || echo "released: $path (was not kept)" ;;
  --reason)
    git -C "$path" worktree unlock "$path" 2> /dev/null
    git -C "$path" worktree lock --reason "$4" "$path" || exit 2
    echo "kept: $path ($4)" ;;
  *) echo "aw-meta stub: bad option $3" >&2; exit 2 ;;
esac
SH
chmod +x "$WORK/bin/aw-meta"
export STUB_LOG="$LOG"
STUB_PATH="$WORK/bin:$PATH"

# lock_of <tree>: "-" when the tree has no lock, else "locked" or "locked <reason>" as git prints it
lock_of() {
  git -C "$REPO" worktree list --porcelain | awk -v t="$1" '
    /^worktree / { cur = substr($0, 10) }
    /^locked/ && cur == t { print; found = 1 }
    END { if (!found) print "-" }'
}
GD="$REPO/.git/worktrees/wt"
reset() {
  git -C "$REPO" worktree unlock "$WT" 2> /dev/null; : > "$LOG"; find "$WORK" -maxdepth 1 -name 'out.*' -delete
  [ ! -d "$GD/aw-kept" ] || find "$GD/aw-kept" -delete
}
# holders: how many holder files the tree has now
holders() { ls "$GD/aw-kept" 2> /dev/null | grep -c '^[0-9][0-9]*$'; }
# hold <name> <reason>: a wrapper in the background whose command runs until $WORK/out.<name>.go exists; sets pid_<name>
hold() {
  PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "$2" -- bash -c 'echo $$ > "$1.pid"; while [ ! -e "$1.go" ]; do sleep 0.05; done' _ "$WORK/out.$1" > "$WORK/out.$1.1" 2> "$WORK/out.$1.2" &
  eval "pid_$1=$!"
  for _ in $(seq 1 100); do [ -s "$WORK/out.$1.pid" ] && break; sleep 0.1; done
}
# run <args...>: the wrapper with the stub first on PATH; stdout to out.1, stderr to out.2; sets rc
run() { PATH="$STUB_PATH" bash "$SCRIPT" "$@" > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?; }
calls() { tr '\n' '|' < "$LOG"; }

# --- keep and release around a passing command ---
reset
run --tree "$WT" --reason "shots queued" -- bash -c 'git -C "$1" worktree list --porcelain | grep -c "^locked shots queued$"' _ "$REPO"
check "passing command: exit 0" "$rc" "0"
check "passing command: the tree was locked with the reason while it ran" "$(cat "$WORK/out.1")" "1"
check "passing command: the tree is free afterwards" "$(lock_of "$WT")" "-"
check "passing command: one keep, then one release" "$(calls)" "worktree-keep $WT --reason shots queued|worktree-keep $WT --release|"
check "passing command: no holder file is left" "$(holders)" "0"

# --- the command's stdout is its own, stdin reaches it ---
reset
out="$(printf 'from stdin\n' | PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason pipe -- cat 2> /dev/null)"
check "stdin reaches the command and stdout holds only the command's output" "$out" "from stdin"

# --- a failing command: its exit code passes through, the release still runs ---
reset
run --tree "$WT" --reason "gate" -- bash -c 'exit 7'
check "failing command: its exit code is the wrapper's" "$rc" "7"
check "failing command: the tree is free afterwards" "$(lock_of "$WT")" "-"
check "failing command: one keep, then one release" "$(calls)" "worktree-keep $WT --reason gate|worktree-keep $WT --release|"

# --- a command that is not found ---
reset
run --tree "$WT" --reason "gate" -- "$WORK/nobin/no-such-command"
check "missing command: exit 127" "$rc" "127"
check "missing command: the tree is free afterwards" "$(lock_of "$WT")" "-"

# --- TERM to the wrapper stops the command and releases ---
reset
PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "long job" -- bash -c 'echo $$ > "$1"; exec sleep 60' _ "$WORK/out.child" > "$WORK/out.1" 2> "$WORK/out.2" &
wrapper=$!
for _ in $(seq 1 100); do [ -s "$WORK/out.child" ] && break; sleep 0.1; done
child="$(cat "$WORK/out.child" 2> /dev/null)"
check "TERM: the tree is locked while the command runs" "$(lock_of "$WT")" "locked long job"
kill -TERM "$wrapper"
wait "$wrapper"; rc=$?
check "TERM: the wrapper exits 143" "$rc" "143"
check "TERM: the tree is free afterwards" "$(lock_of "$WT")" "-"
check "TERM: one keep, then one release" "$(calls)" "worktree-keep $WT --reason long job|worktree-keep $WT --release|"
check "TERM: no holder file is left" "$(holders)" "0"
if [ -n "$child" ] && kill -0 "$child" 2> /dev/null; then alive=yes; kill -KILL "$child" 2> /dev/null; else alive=no; fi
check "TERM: the command was stopped" "$alive" "no"

# --- a tree that is already locked: no second lock, no release ---
reset
git -C "$REPO" worktree lock --reason "first job" "$WT"
run --tree "$WT" --reason "second job" -- bash -c 'exit 5'
check "already kept: the command ran and its exit code passes through" "$rc" "5"
check "already kept: aw-meta was never called" "$(calls)" ""
check "already kept: the first job's lock and reason are still there" "$(lock_of "$WT")" "locked first job"
check "already kept: one stderr line names the tree and the reason" "$(cat "$WORK/out.2")" "worktree-kept: $WT is already kept (first job); this run releases nothing"
check "already kept: no holder file is left" "$(holders)" "0"

# --- two jobs in one tree share the keep: the first to end leaves the lock, the last one releases ---
reset
hold a "job a"
hold b "job b"
check "shared, both run: locked with the first job's reason" "$(lock_of "$WT")" "locked job a"
check "shared, both run: one keep, two holders" "$(calls)|$(holders)" "worktree-keep $WT --reason job a||2"
check "shared: the second job says it shares the keep" "$(cat "$WORK/out.b.2")" "worktree-kept: $WT is already kept (job a); this run shares the keep, the last job to end releases it"
: > "$WORK/out.a.go"; wait "$pid_a"
check "shared, the first job ended: still locked" "$(lock_of "$WT")" "locked job a"
check "shared, the first job ended: no release yet, one holder" "$(calls)|$(holders)" "worktree-keep $WT --reason job a||1"
: > "$WORK/out.b.go"; wait "$pid_b"
check "shared, the last job ended: the tree is free" "$(lock_of "$WT")" "-"
check "shared, the last job ended: one keep, then one release, no holder" "$(calls)|$(holders)" "worktree-keep $WT --reason job a|worktree-keep $WT --release||0"

# --- two wrappers started in the same instant: one keep, one release after both (the stub keep is slow) ---
reset
for n in 1 2; do
  STUB_SLOW=0.4 PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "twin" -- bash -c 'git -C "$1" worktree list --porcelain | grep -c "^locked twin$"; sleep 0.3' _ "$REPO" > "$WORK/out.t$n.1" 2> "$WORK/out.t$n.2" &
  eval "pid_t$n=$!"
done
wait "$pid_t1"; rc1=$?; wait "$pid_t2"; rc2=$?
check "twins: both exit 0 and both ran in a kept tree" "$rc1|$rc2|$(cat "$WORK/out.t1.1")|$(cat "$WORK/out.t2.1")" "0|0|1|1"
check "twins: one keep, then one release" "$(calls)" "worktree-keep $WT --reason twin|worktree-keep $WT --release|"
check "twins: the tree is free, no holder" "$(lock_of "$WT")|$(holders)" "-|0"

# --- a holder file of a dead pid is dropped ---
reset
sleep 0 & dead=$!; wait "$dead"
mkdir -p "$GD/aw-kept"; : > "$GD/aw-kept/$dead"
run --tree "$WT" --reason "after a dead one" -- true
check "dead holder: one keep, then one release" "$rc|$(calls)" "0|worktree-keep $WT --reason after a dead one|worktree-keep $WT --release|"
check "dead holder: its file is gone and the tree is free" "$(holders)|$(lock_of "$WT")" "0|-"

# --- a wrapper killed with -9 leaves its lock; the next wrapper shares it and releases ---
reset
hold k "killed job"
kill -KILL "$pid_k"; wait "$pid_k" 2> /dev/null
kill -KILL "$(cat "$WORK/out.k.pid")" 2> /dev/null
check "kill -9: the lock and the holder file stay" "$(lock_of "$WT")|$(holders)" "locked killed job|1"
run --tree "$WT" --reason "next job" -- true
check "kill -9: the next wrapper releases the tree" "$rc|$(lock_of "$WT")|$(holders)" "0|-|0"
check "kill -9: one keep by the killed wrapper, one release by the next" "$(calls)" "worktree-keep $WT --reason killed job|worktree-keep $WT --release|"

# --- a wrapper killed with -9 whose job still runs: the job holds the keep until it ends ---
reset
hold k "job a"
kill -KILL "$pid_k"; wait "$pid_k" 2> /dev/null
job="$(cat "$WORK/out.k.pid")"
run --tree "$WT" --reason "job b" -- true
check "kill -9, job alive: the job still runs" "$(kill -0 "$job" 2> /dev/null && echo alive || echo gone)" "alive"
check "kill -9, job alive: a second wrapper's end leaves the lock and the holder" "$rc|$(lock_of "$WT")|$(holders)" "0|locked job a|1"
check "kill -9, job alive: no release" "$(calls)" "worktree-keep $WT --reason job a|"
: > "$WORK/out.k.go"
for _ in $(seq 1 100); do kill -0 "$job" 2> /dev/null || break; sleep 0.1; done
run --tree "$WT" --reason "job c" -- true
check "kill -9, job ended: a later wrapper's end releases the tree" "$rc|$(lock_of "$WT")|$(holders)" "0|-|0"
check "kill -9, job ended: one keep, one release" "$(calls)" "worktree-keep $WT --reason job a|worktree-keep $WT --release|"

# --- TERM while aw-meta makes the keep: the command does not run and the lock does not stay ---
reset
STUB_SLOW=1 PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "slow keep" -- bash -c 'echo ran > "$1"' _ "$WORK/out.ran" > "$WORK/out.1" 2> "$WORK/out.2" &
wrapper=$!
for _ in $(seq 1 100); do [ "$(calls)" = "worktree-keep $WT --reason slow keep|" ] && break; sleep 0.1; done
kill -TERM "$wrapper"; wait "$wrapper"; rc=$?
check "TERM during the keep: exit 143, the command did not run" "$rc|$([ -e "$WORK/out.ran" ] && echo ran || echo not-run)" "143|not-run"
check "TERM during the keep: the tree is free, no holder" "$(lock_of "$WT")|$(holders)" "-|0"
check "TERM during the keep: one keep, then one release" "$(calls)" "worktree-keep $WT --reason slow keep|worktree-keep $WT --release|"

# --- -9 while aw-meta makes the keep: the lock lands with no wrapper alive; the next wrapper owns and releases it ---
reset
STUB_SLOW=1 PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "slow keep" -- true > "$WORK/out.1" 2> "$WORK/out.2" &
wrapper=$!
for _ in $(seq 1 100); do [ "$(calls)" = "worktree-keep $WT --reason slow keep|" ] && break; sleep 0.1; done
kill -KILL "$wrapper"; wait "$wrapper" 2> /dev/null
for _ in $(seq 1 100); do [ "$(lock_of "$WT")" != "-" ] && break; sleep 0.1; done
check "-9 during the keep: the lock landed" "$(lock_of "$WT")" "locked slow keep"
run --tree "$WT" --reason "next job" -- true
check "-9 during the keep: the next wrapper shares the keep" "$(head -1 "$WORK/out.2")" "worktree-kept: $WT is already kept (slow keep); this run shares the keep, the last job to end releases it"
check "-9 during the keep: and releases it at its end" "$rc|$(lock_of "$WT")|$(holders)" "0|-|0"
check "-9 during the keep: one keep, one release" "$(calls)" "worktree-keep $WT --reason slow keep|worktree-keep $WT --release|"

# --- a lock set by hand is never released: two jobs, and a stale by-wrapper file of an older keep ---
reset
git -C "$REPO" worktree lock --reason "by hand" "$WT"
hold a "job a"
hold b "job b"
: > "$WORK/out.b.go"; wait "$pid_b"; : > "$WORK/out.a.go"; wait "$pid_a"
check "hand lock, two jobs: no call, still locked, no holder" "$(calls)|$(lock_of "$WT")|$(holders)" "|locked by hand|0"
reset
git -C "$REPO" worktree lock --reason "by hand" "$WT"
mkdir -p "$GD/aw-kept"; echo "locked an older keep" > "$GD/aw-kept/by-wrapper"
run --tree "$WT" --reason "job" -- true
check "hand lock, stale by-wrapper file: no call, still locked" "$rc|$(calls)|$(lock_of "$WT")" "0||locked by hand"
check "hand lock, stale by-wrapper file: the message is the hand lock's" "$(cat "$WORK/out.2")" "worktree-kept: $WT is already kept (by hand); this run releases nothing"
check "hand lock, stale by-wrapper file: the file is gone" "$([ -e "$GD/aw-kept/by-wrapper" ] && echo there || echo gone)" "gone"

# --- a wrapper inside a wrapper: the inner one frees nothing, the outer one releases ---
reset
run --tree "$WT" --reason "outer" -- env PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "inner" -- bash -c 'git -C "$1" worktree list --porcelain | grep "^locked"' _ "$REPO"
check "nested: exit 0" "$rc" "0"
check "nested: the inner command saw the outer keep" "$(cat "$WORK/out.1")" "locked outer"
check "nested: only the outer wrapper called aw-meta" "$(calls)" "worktree-keep $WT --reason outer|worktree-keep $WT --release|"
check "nested: the tree is free afterwards" "$(lock_of "$WT")" "-"
check "nested: no holder file is left" "$(holders)" "0"

# --- a lock set by hand with no reason ---
reset
git -C "$REPO" worktree lock "$WT"
run --tree "$WT" --reason "second job" -- true
check "locked with no reason: exit 0, no call" "$rc|$(calls)" "0|"
check "locked with no reason: the stderr line says so" "$(cat "$WORK/out.2")" "worktree-kept: $WT is already kept (no reason); this run releases nothing"
check "locked with no reason: still locked" "$(lock_of "$WT")" "locked"

# --- a refused keep does not run the command ---
reset
STUB_REFUSE=1 run --tree "$WT" --reason "gate" -- bash -c 'echo ran > "$1"' _ "$WORK/out.ran"
check "refused keep: exit 3" "$rc" "3"
check "refused keep: the command did not run" "$([ -e "$WORK/out.ran" ] && echo ran || echo not-run)" "not-run"
has "refused keep: aw-meta's message passes through" "$(cat "$WORK/out.2")" "AW-META-029"
has "refused keep: the wrapper says the command was not run" "$(cat "$WORK/out.2")" "worktree-kept: the keep failed (aw-meta exit 2); the command was not run"
check "refused keep: no release, no holder file" "$(calls)|$(holders)" "worktree-keep $WT --reason gate||0"

# --- soft mode runs it anyway ---
reset
STUB_REFUSE=1 AW_WORKTREE_KEPT_SOFT=1 run --tree "$WT" --reason "gate" -- bash -c 'echo ran; exit 4'
check "soft, refused keep: the command ran and its exit code passes through" "$rc|$(cat "$WORK/out.1")" "4|ran"
has "soft, refused keep: a warning names the unkept tree" "$(cat "$WORK/out.2")" "worktree-kept: warning: the keep failed (aw-meta exit 2); running the command in an unkept tree"
check "soft, refused keep: no release" "$(calls)" "worktree-keep $WT --reason gate|"

# --- aw-meta missing from PATH: same rule ---
reset
NO_META_PATH="$(dirname "$(command -v git)"):/usr/bin:/bin"
if PATH="$NO_META_PATH" command -v aw-meta > /dev/null 2>&1; then
  echo "skip - aw-meta is installed in a system directory; the missing aw-meta rows need a PATH without it"
else
  PATH="$NO_META_PATH" bash "$SCRIPT" --tree "$WT" --reason "gate" -- bash -c 'echo ran > "$1"' _ "$WORK/out.ran" > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
  check "no aw-meta: exit 3" "$rc" "3"
  check "no aw-meta: the command did not run" "$([ -e "$WORK/out.ran" ] && echo ran || echo not-run)" "not-run"
  has "no aw-meta: the message names it" "$(cat "$WORK/out.2")" "worktree-kept: aw-meta is not on PATH; the command was not run"
  AW_WORKTREE_KEPT_SOFT=1 PATH="$NO_META_PATH" bash "$SCRIPT" --tree "$WT" --reason "gate" -- bash -c 'exit 6' > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
  check "soft, no aw-meta: the command ran" "$rc" "6"
  has "soft, no aw-meta: a warning" "$(cat "$WORK/out.2")" "worktree-kept: warning: aw-meta is not on PATH; running the command in an unkept tree"
  check "soft, no aw-meta: the tree has no lock" "$(lock_of "$WT")" "-"
fi

# --- the main checkout and a path that is no worktree: aw-meta's refusal passes through ---
reset
run --tree "$REPO" --reason "gate" -- bash -c 'echo ran > "$1"' _ "$WORK/out.ran"
check "main checkout: exit 3, not run" "$rc|$([ -e "$WORK/out.ran" ] && echo ran || echo not-run)" "3|not-run"
has "main checkout: aw-meta's message passes through" "$(cat "$WORK/out.2")" "$REPO is the main worktree"
reset
run --tree "$WORK/nobin" --reason "gate" -- bash -c 'echo ran > "$1"' _ "$WORK/out.ran"
check "no worktree: exit 3, not run" "$rc|$([ -e "$WORK/out.ran" ] && echo ran || echo not-run)" "3|not-run"
has "no worktree: aw-meta's message passes through" "$(cat "$WORK/out.2")" "$WORK/nobin is no worktree of the team repo"

# --- --tree: a subdirectory names its worktree; the default is the current directory's worktree ---
reset
run --tree "$WT/sub" --reason "sub" -- true
check "--tree with a subdirectory keeps the worktree's top" "$rc|$(calls)" "0|worktree-keep $WT --reason sub|worktree-keep $WT --release|"
reset
(cd "$WT/sub" && PATH="$STUB_PATH" bash "$SCRIPT" --reason "default tree" -- bash -c 'git worktree list --porcelain | grep "^locked"' > "$WORK/out.1" 2> "$WORK/out.2"); rc=$?
check "default tree: exit 0" "$rc" "0"
check "default tree: the current directory's worktree was kept" "$(cat "$WORK/out.1")|$(calls)" "locked default tree|worktree-keep $WT --reason default tree|worktree-keep $WT --release|"
reset
(cd "$WORK/nobin" && PATH="$STUB_PATH" bash "$SCRIPT" --reason "nowhere" -- true > "$WORK/out.1" 2> "$WORK/out.2"); rc=$?
check "default tree outside a git checkout: exit 2, no call" "$rc|$(calls)" "2|"

# --- usage errors exit 2 and call nothing ---
usage_row() {
  local name="$1"; shift
  reset
  run "$@"
  check "usage: $name: exit 2" "$rc" "2"
  has "usage: $name: the usage line" "$(cat "$WORK/out.2")" "usage: worktree-kept.sh [--tree <path>] --reason <text> -- <command...>"
  check "usage: $name: no call" "$(calls)" ""
}
usage_row "no arguments"
usage_row "no --reason" --tree "$WT" -- true
usage_row "an empty --reason" --tree "$WT" --reason "" -- true
usage_row "--reason with no value" --tree "$WT" --reason
usage_row "--tree with no value" --reason x --tree
usage_row "no command" --tree "$WT" --reason x --
usage_row "no -- before the command" --tree "$WT" --reason x true
usage_row "an unknown option" --tree "$WT" --reason x --nope -- true
reset
run --help
check "--help: exit 0 and the usage line on stdout" "$rc|$(grep -c '^usage: worktree-kept.sh' "$WORK/out.1")" "0|1"

# --- the last release leaves no lock file and no state folder (flock path); a waiter on the removed file still gets one keep ---
reset
if command -v flock > /dev/null 2>&1; then
  for n in 1 2 3; do
    STUB_SLOW=0.2 PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "tidy" -- sleep 0.2 > "$WORK/out.t$n.1" 2> "$WORK/out.t$n.2" &
    eval "pid_t$n=$!"
  done
  wait "$pid_t1"; r1=$?; wait "$pid_t2"; r2=$?; wait "$pid_t3"; r3=$?
  check "flock, three at once: all exit 0" "$r1|$r2|$r3" "0|0|0"
  check "flock: the tree is free and aw-kept is gone" "$(lock_of "$WT")|$([ -e "$GD/aw-kept" ] && echo left || echo gone)" "-|gone"
  check "flock: every keep was released" "$(grep -c -- '--reason' "$LOG")|$(grep -c -- '--release' "$LOG")" "1|1"
else
  echo "skip - no flock on this box"
fi

# --- a PATH with no flock (macOS), on any box: a folder of links to the tools the wrapper and the stub need ---
mkdir -p "$WORK/tools"
for t in bash git awk rm mkdir rmdir cat sleep ls grep env sed; do ln -s "$(command -v "$t")" "$WORK/tools/$t"; done
NO_FLOCK_PATH="$WORK/bin:$WORK/tools"

# --- a git dir that can't be written: the wrapper goes on unlocked to the keep, it does not wait ---
# ro_run <PATH> <command...>: the wrapper with the git dir read-only, under a time limit; sets rc (124: it hung)
ro_run() {
  local path="$1"; shift
  : > "$LOG"
  chmod a-w "$GD"; [ ! -d "$GD/aw-kept" ] || chmod a-w "$GD/aw-kept"
  timeout 6 env PATH="$path" bash "$SCRIPT" --tree "$WT" --reason ro -- "$@" > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
  chmod u+w "$GD"; [ ! -d "$GD/aw-kept" ] || chmod u+w "$GD/aw-kept"
}
# ro_rows <name> <PATH>: the same rows for a box with flock and for one without
ro_rows() {
  local name="$1" path="$2" dead
  # The stub can't lock in a read-only git dir either, so the keep fails: exit 3, the command not run (as before the lock loop).
  local want="3||worktree-keep $WT --reason ro|" said="worktree-kept: the keep failed (aw-meta exit 2); the command was not run"
  reset; mkdir -p "$GD/aw-kept"
  ro_run "$path" echo RAN
  check "$name, read-only git dir: the wrapper does not hang" "$([ "$rc" = 124 ] && echo hung || echo done)" "done"
  check "$name, read-only git dir: the keep is tried, then exit 3 and the command is not run" "$rc|$(cat "$WORK/out.1")|$(calls)" "$want"
  check "$name, read-only git dir: the wrapper's one message" "$(grep '^worktree-kept:' "$WORK/out.2")" "$said"
  AW_WORKTREE_KEPT_SOFT=1 ro_run "$path" echo RAN
  check "$name, read-only git dir, soft: the command runs in an unkept tree" "$rc|$(cat "$WORK/out.1")|$(calls)" "0|RAN|worktree-keep $WT --reason ro|"
  reset
  ro_run "$path" echo RAN
  check "$name, read-only git dir with no state folder: the same exit and no mkdir error" "$rc|$(cat "$WORK/out.1")|$(calls)|$(grep -c 'mkdir' "$WORK/out.2")" "$want|0"
  # a dead run's place in the queue that nobody can remove (flock does not read it)
  sleep 0 & dead=$!; wait "$dead"
  mkdir -p "$GD/aw-kept"; echo 1 > "$GD/aw-kept/q.$dead"
  ro_run "$path" echo RAN
  check "$name, read-only git dir with a dead run's place in the queue: the same exit" "$rc|$(cat "$WORK/out.1")|$(calls)" "$want"
  reset
  # only aw-kept is read-only: aw-meta can lock the tree, but this run can't note that it did
  mkdir -p "$GD/aw-kept"; chmod a-w "$GD/aw-kept"
  timeout 10 env PATH="$path" bash "$SCRIPT" --tree "$WT" --reason ro -- echo RAN > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
  check "$name, read-only state folder: the keep is made, the command runs, the keep is released" "$rc|$(cat "$WORK/out.1")|$(calls)|$(lock_of "$WT")" "0|RAN|worktree-keep $WT --reason ro|worktree-keep $WT --release||-"
  : > "$LOG"; git -C "$REPO" worktree unlock "$WT" 2> /dev/null; git -C "$REPO" worktree lock --reason "by hand" "$WT"
  timeout 10 env PATH="$path" bash "$SCRIPT" --tree "$WT" --reason ro -- echo RAN > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
  check "$name, read-only state folder: a lock set by hand stays" "$rc|$(cat "$WORK/out.1")|$(calls)|$(lock_of "$WT")" "0|RAN||locked by hand"
  chmod u+w "$GD/aw-kept"
  reset
}
if [ "$(id -u)" = 0 ]; then
  echo "skip - running as root, chmod does not stop a write"
else
  if command -v flock > /dev/null 2>&1; then ro_rows "flock" "$STUB_PATH"; else echo "skip - no flock on this box"; fi
  ro_rows "no flock" "$NO_FLOCK_PATH"
fi

# --- a box with no flock (macOS): the same keep, shared keep and release ---
reset
if PATH="$WORK/tools" command -v flock > /dev/null 2>&1; then
  echo "skip - could not build a PATH without flock"
else
  for n in 1 2; do
    STUB_SLOW=0.4 PATH="$NO_FLOCK_PATH" bash "$SCRIPT" --tree "$WT" --reason "twin" -- sleep 0.3 > "$WORK/out.t$n.1" 2> "$WORK/out.t$n.2" &
    eval "pid_t$n=$!"
  done
  wait "$pid_t1"; rc1=$?; wait "$pid_t2"; rc2=$?
  check "no flock, twins: both exit 0" "$rc1|$rc2" "0|0"
  check "no flock, twins: one keep, then one release" "$(calls)" "worktree-keep $WT --reason twin|worktree-keep $WT --release|"
  # a live owner holds the lock folder: the wrapper waits for as long as the owner runs, far past the tries for a git dir
  # that can't be written
  # lock_as <pid>: that process holds the lock; lock_gone: it lets go
  lock_as() { mkdir -p "$GD/aw-kept"; echo 1 > "$GD/aw-kept/q.$1"; }
  lock_gone() { rm -f "$GD/aw-kept/q.$owner"; }
  # owned: the live owner's lock is still there
  owned() { [ "$(cat "$GD/aw-kept/q.$owner" 2> /dev/null)" = 1 ] && echo owned || echo lost; }
  # Stubs ahead of the real tools. Each one does nothing special until its HOOK_ variable is set.
  #   sleep: adds a line to $HOOK_SLEEPS. The wrapper sleeps only in its wait for the lock, so a line is one pass of the wait.
  #   mkdir: HOOK_TERM_AT=<n>: the n-th call by the wrapper makes the folder, then sends TERM to the wrapper.
  #          HOOK_PAUSE=<file>: after it made a lock.d (the lock before #5365), writes <file> and waits for <file>.go.
  #   rm:    HOOK_TERM_RM=<file>: the first rm of the wrapper's lock sends TERM to the wrapper and removes nothing, as when TERM
  #          goes to the whole process group and ends the rm too.
  # Each stub sets PATH without the stubs, so a real tool that is itself a wrapper and looks for the next one on PATH finds it.
  mkdir -p "$WORK/hook"
  for t in sleep mkdir rm; do real="$(command -v "$t")"; printf '#!%s\nreal=%s\nexport PATH=%s\n' "$(command -v bash)" "$real" "$NO_FLOCK_PATH" > "$WORK/hook/$t"; done
  cat >> "$WORK/hook/sleep" <<'SH'
[ -z "${HOOK_SLEEPS:-}" ] || echo pass >> "$HOOK_SLEEPS"
exec "$real" "$@"
SH
  cat >> "$WORK/hook/mkdir" <<'SH'
"$real" "$@"; rc=$?
if [ -n "${HOOK_TERM_AT:-}" ]; then
  echo call >> "$HOOK_CALLS"; n=0; while read -r _; do n=$((n + 1)); done < "$HOOK_CALLS"
  [ "$n" -ne "$HOOK_TERM_AT" ] || kill -TERM "$PPID"
fi
if [ -n "${HOOK_PAUSE:-}" ] && [ "$rc" -eq 0 ]; then
  case "$*" in *aw-kept/lock.d) : > "$HOOK_PAUSE"; while [ ! -e "$HOOK_PAUSE.go" ]; do sleep 0.05; done ;; esac
fi
exit "$rc"
SH
  cat >> "$WORK/hook/rm" <<'SH'
if [ -n "${HOOK_TERM_RM:-}" ] && [ ! -e "$HOOK_TERM_RM" ]; then
  case "$*" in *aw-kept/lock.d/pid | *aw-kept/q.*) : > "$HOOK_TERM_RM"; kill -TERM "$PPID"; exit 143 ;; esac
fi
exec "$real" "$@"
SH
  chmod +x "$WORK/hook/sleep" "$WORK/hook/mkdir" "$WORK/hook/rm"
  HOOK_PATH="$WORK/bin:$WORK/hook:$WORK/tools"
  # passes <n>: waits until the wrapper made n passes of its wait (20 s at most, or until it is gone)
  passes() {
    local n
    for _ in $(seq 1 200); do
      n="$(grep -c pass "$WORK/out.sleeps" 2> /dev/null)"   # empty: no pass yet, so no file
      [ "${n:-0}" -lt "$1" ] && kill -0 "$wpid" 2> /dev/null || break
      sleep 0.1
    done
  }
  # wait_start <reason>: a sleep owns the lock; the wrapper starts and makes 12 passes of its wait, more than the 5 tries for a
  # folder that can't be written; sets owner and wpid. With RO=1 the state folder is read-only.
  wait_start() {
    sleep 60 & owner=$!
    lock_as "$owner"; [ "${RO:-0}" = 0 ] || chmod a-w "$GD/aw-kept"
    HOOK_SLEEPS="$WORK/out.sleeps" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason "$1" -- echo RAN > "$WORK/out.1" 2> "$WORK/out.2" &
    wpid=$!
    passes 12
  }
  # wait_end: the wrapper gets 10 s to end; sets rc (hung: it was still there and was killed)
  wait_end() {
    for _ in $(seq 1 100); do kill -0 "$wpid" 2> /dev/null || break; sleep 0.1; done
    if kill -0 "$wpid" 2> /dev/null; then kill -9 "$wpid" 2> /dev/null; wait "$wpid" 2> /dev/null; rc=hung; else wait "$wpid"; rc=$?; fi
  }
  waits() { kill -0 "$wpid" 2> /dev/null && echo waits || echo gone; }
  end_owner() { kill "$owner" 2> /dev/null; wait "$owner" 2> /dev/null; }
  reset
  wait_start "after a live one"
  check "no flock, a live owner: the wrapper waits and its place in the queue stays" "$(waits)|$(calls)|$(owned)" "waits||owned"
  lock_gone
  wait_end
  check "no flock, a live owner unlocks: the keep is made and released" "$rc|$(cat "$WORK/out.1")|$(calls)" "0|RAN|worktree-keep $WT --reason after a live one|worktree-keep $WT --release|"
  end_owner
  reset
  wait_start "stopped"
  kill -TERM "$wpid"; wait_end
  check "no flock, TERM to a waiter: exit 143 and the live owner's place in the queue stays" "$rc|$(calls)|$(owned)" "143||owned"
  end_owner
  # TERM at each mkdir of the wait for a live owner, then of a start with nobody there: nothing of the stopped run stays
  left() { ls "$GD/aw-kept" 2> /dev/null | tr '\n' ' '; }
  for at in 1 2 3 4; do
    reset
    sleep 60 & owner=$!
    lock_as "$owner"; before="$(left)"
    HOOK_TERM_AT=$at HOOK_CALLS="$WORK/out.calls" HOOK_SLEEPS="$WORK/out.sleeps" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason x -- true > "$WORK/out.1" 2> "$WORK/out.2" &
    wpid=$!
    passes 4; kill -TERM "$wpid" 2> /dev/null; wait_end
    check "no flock, TERM to a waiter at its mkdir $at: exit 143, only the owner's lock is left" "$rc|$(left)" "143|$before"
    end_owner
  done
  for at in 1 2; do
    reset
    HOOK_TERM_AT=$at HOOK_CALLS="$WORK/out.calls" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason x -- true > "$WORK/out.1" 2> "$WORK/out.2"
    check "no flock, TERM to a start at its mkdir $at: no lock and no holder is left" "$(left)|$(lock_of "$WT")" "|-"
  done
  reset
  mkdir -p "$GD/aw-kept/lock.d"
  HOOK_TERM_AT=4 HOOK_CALLS="$WORK/out.calls" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason x -- true > "$WORK/out.1" 2> "$WORK/out.2"
  check "no flock, TERM at mkdir 4 of a start on an empty lock folder: no file of the run is left" "$(left)|$(lock_of "$WT")" "lock.d |-"
  # TERM as the lock is let go: the run does not wait for itself
  reset
  HOOK_TERM_RM="$WORK/out.rm" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason "let go" -- true > "$WORK/out.1" 2> "$WORK/out.2" &
  wpid=$!
  wait_end
  check "no flock, TERM as the lock is let go: exit 143, the tree is free, nothing is left" "$rc|$(lock_of "$WT")|$(left)" "143|-|"
  # a full disk: the empty q.<pid> can be made, the number can't be written. BASH_ENV gives the wrapper an echo that fails on a
  # bare number, after the redirection emptied the file, and notes that state. The run has no place in the queue, and waits.
  reset
  cat > "$WORK/full.sh" <<'SH'
echo() {
  case "$*" in *[!0-9]* | "") builtin echo "$@"; return ;; esac
  if [ -f "${kd:-}/q.$$" ] && [ ! -s "$kd/q.$$" ]; then builtin echo "empty q file, number not written" >> "$HOOK_FULL"; fi
  return 1
}
SH
  HOOK_FULL="$WORK/out.full" BASH_ENV="$WORK/full.sh" wait_start "full"
  check "no flock, a full disk: the number was not written" "$(head -1 "$WORK/out.full" 2> /dev/null)" "empty q file, number not written"
  check "no flock, a full disk and a live owner: the wrapper waits, with no file of its own" "$(waits)|$(cat "$WORK/out.1")|$(calls)|$(left)" "waits|||q.$owner "
  lock_gone; wait_end
  check "no flock, a full disk, the owner unlocks: the keep is made and released" "$rc|$(cat "$WORK/out.1")|$(calls)" "0|RAN|worktree-keep $WT --reason full|worktree-keep $WT --release|"
  end_owner
  if [ "$(id -u)" != 0 ]; then
    reset
    RO=1 wait_start "ro"
    check "no flock, a live owner in a read-only state folder: the wrapper waits" "$(waits)|$(calls)" "waits|"
    end_owner; wait_end
    chmod u+w "$GD/aw-kept"
    check "no flock, that owner dies: the wrapper goes on unlocked" "$rc|$(cat "$WORK/out.1")|$(grep -c -- '--reason ro' "$LOG")" "0|RAN|1"
    # an old lock folder of a dead owner that can't be removed, in a state folder that can be written
    reset
    sleep 0 & dead=$!; wait "$dead"
    mkdir -p "$GD/aw-kept/lock.d"; echo "$dead" > "$GD/aw-kept/lock.d/pid"; chmod a-w "$GD/aw-kept/lock.d"
    timeout 8 env PATH="$NO_FLOCK_PATH" bash "$SCRIPT" --tree "$WT" --reason stuck -- echo RAN > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
    chmod u+w "$GD/aw-kept/lock.d"
    check "no flock, a dead owner's lock folder that can't be removed: the command runs, the tree is free" "$rc|$(cat "$WORK/out.1")|$(lock_of "$WT")" "0|RAN|-"
  fi
  # the place of a dead run, with its number or still empty, and the lock folder of the script before #5365: no wait for any
  sleep 0 & dead=$!; wait "$dead"
  leftover_row() {
    HOOK_SLEEPS="$WORK/out.sleeps" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason "after a leftover" -- true > "$WORK/out.1" 2> "$WORK/out.2"; rc=$?
    check "no flock, $1: no wait, one keep, one release" "$rc|$(grep -c pass "$WORK/out.sleeps" 2> /dev/null)|$(calls)|$(lock_of "$WT")" "0||worktree-keep $WT --reason after a leftover|worktree-keep $WT --release||-"
  }
  reset; lock_as "$dead"; leftover_row "a dead run's place in the queue"
  check "no flock, a dead run's place in the queue: nothing is left" "$(left)" ""
  reset; lock_as "$dead"; : > "$GD/aw-kept/q.$dead"; leftover_row "a dead run that had no number yet"
  reset; mkdir -p "$GD/aw-kept/lock.d"; echo "$dead" > "$GD/aw-kept/lock.d/pid"; leftover_row "an old lock folder"
  # the order of the queue. owner and other are live processes; the wrapper comes after owner and gets number 2.
  # queue_row <name> <number of other> <waits|ran>: other joins while the wrapper waits for owner, then owner leaves. The
  # command tells who went first: at its end the wrapper joins the queue again, behind other.
  turn() { if [ -s "$WORK/out.1" ]; then echo ran; else waits; fi; }
  # in_order <older> <newer>: the pids rise in start order. They don't when the pids wrapped in between (macOS: at 99999). Then the row
  # starts over with a new wrapper, 4 tries in all: one process started again would need a whole round of pids to get past the wrapper.
  # wrap_next=1: the next call says they wrapped, so every run of this suite starts a row over and does not wait for a real wrap.
  wrap_next=0
  in_order() { if [ "$wrap_next" = 1 ]; then wrap_next=0; return 1; fi; [ "$1" -lt "$2" ]; }
  # why -9: other was started just now and can still be a copy of this shell. A TERM then runs this suite's EXIT trap in it, and the
  # trap deletes $WORK. Clearing the traps in the child leaves the same gap before the clearing.
  start_over() {
    kill -9 "$other" 2> /dev/null; wait "$other" 2> /dev/null
    check "no flock, the queue: a row starts over, the suite's folder is still there" "$([ -d "$REPO" ] && echo there || echo gone)" "there"
    rm -f "$GD/aw-kept/q.$other"; lock_gone; wait_end; end_owner
  }
  queue_row() {
    local try
    for try in 1 2 3 4 wrapped; do
      [ "$try" != wrapped ] || { echo "ok - skipped: no flock, the queue: $1: the pids wrapped in 4 tries"; return; }
      reset
      : > "$WORK/out.sleeps"
      wait_start "in line"
      sleep 60 & other=$!
      ! in_order "$wpid" "$other" || break
      start_over
    done
    check "no flock, the queue: the wrapper's number is one above the highest" "$(cat "$GD/aw-kept/q.$wpid" 2> /dev/null)" "2"
    printf '%s' "$2" > "$GD/aw-kept/q.$other"
    lock_gone; : > "$WORK/out.sleeps"; passes 5
    check "no flock, the queue: $1" "$(turn)" "$3"
    kill "$other" 2> /dev/null; wait "$other" 2> /dev/null
    wait_end; end_owner
    check "no flock, the queue: $1, then the command ran" "$rc|$(cat "$WORK/out.1")" "0|RAN"
  }
  queue_row "a live run with no number yet is waited for" "" waits
  queue_row "a live run with a higher number is not waited for" 3 ran
  # the same number: the lower pid goes first. other started after the wrapper, so its pid is higher (queue_row sees to it).
  wrap_next=1
  queue_row "a live run with the same number and a higher pid is not waited for" 2 ran
  # and the other way round: other is older than the wrapper
  wrap_next=1
  for try in 1 2 3 4 wrapped; do
    [ "$try" != wrapped ] || { echo "ok - skipped: no flock, the queue: a lower pid: the pids wrapped in 4 tries"; break; }
    reset
    : > "$WORK/out.sleeps"
    sleep 60 & other=$!
    wait_start "in line"
    in_order "$other" "$wpid" || { start_over; continue; }
    echo 2 > "$GD/aw-kept/q.$other"
    lock_gone; : > "$WORK/out.sleeps"; passes 5
    check "no flock, the queue: a live run with the same number and a lower pid is waited for" "$(turn)" "waits"
    kill "$other" 2> /dev/null; wait "$other" 2> /dev/null
    wait_end; end_owner
    break
  done
  # two runs on an empty lock folder: the first one stops right after it made its own lock.d, then the second one comes
  reset
  mkdir -p "$GD/aw-kept/lock.d"
  HOOK_PAUSE="$WORK/out.paused" PATH="$HOOK_PATH" bash "$SCRIPT" --tree "$WT" --reason "first" -- bash -c ': > "$1.ran"; while [ ! -e "$1.go" ]; do sleep 0.05; done' _ "$WORK/out.first" > "$WORK/out.1" 2> "$WORK/out.2" &
  wpid=$!
  for _ in $(seq 1 200); do [ ! -e "$WORK/out.paused" ] && [ ! -e "$WORK/out.first.ran" ] || break; sleep 0.1; done
  STUB_SLOW=2 timeout 20 env PATH="$NO_FLOCK_PATH" bash "$SCRIPT" --tree "$WT" --reason "second" -- true > "$WORK/out.t2.1" 2> "$WORK/out.t2.2" &
  second=$!
  for _ in $(seq 1 200); do grep -q -- '--reason second' "$LOG" && break; kill -0 "$second" 2> /dev/null || break; sleep 0.1; done
  : > "$WORK/out.paused.go"
  wait "$second"; : > "$WORK/out.first.go"; wait_end
  check "no flock, two runs on an empty lock folder: one at a time, so one keep" "$(grep -c -- '--reason' "$LOG")|$(lock_of "$WT")" "1|-"
  reset
  for n in 1 2; do
    STUB_SLOW=0.4 PATH="$NO_FLOCK_PATH" bash "$SCRIPT" --tree "$WT" --reason "twin" -- sleep 0.3 > "$WORK/out.t$n.1" 2> "$WORK/out.t$n.2" &
    eval "pid_t$n=$!"
  done
  wait "$pid_t1"; wait "$pid_t2"
  check "no flock, twins: the tree is free, no holder, no state folder" "$(lock_of "$WT")|$(holders)|$([ -e "$GD/aw-kept" ] && echo left || echo gone)" "-|0|gone"
fi

# --- no $(...) once the traps can run. bash 5.2 runs a trap inside its parser when the signal lands as it reads a $(...) to
# expand it. The parser then still looks for the closing ")", the trap's text ends in "unexpected EOF", and the signal is lost.
# A signal can't be aimed at that moment without a debugger, so this row reads the script.
check "no command substitution after the state folder is set: bash 5.2 can lose a TERM in one" \
  "$(awk '/^if gd=/ { on = 1; next } on && !/^ *#/ && (/\$\([^(]/ || /[<>]\(/ || /`/) { printf "%d ", NR }' "$SCRIPT")" ""

# --- a detached start with no terminal: setsid nohup ---
reset
if command -v setsid > /dev/null 2>&1; then
  PATH="$STUB_PATH" setsid nohup bash "$SCRIPT" --tree "$WT" --reason "detached gate" -- \
    bash -c 'git -C "$1" worktree list --porcelain | grep "^locked" > "$2.tmp"; mv "$2.tmp" "$2"' _ "$REPO" "$WORK/out.seen" > "$WORK/out.1" 2> "$WORK/out.2" < /dev/null &
  for _ in $(seq 1 100); do [ "$(calls)" = "worktree-keep $WT --reason detached gate|worktree-keep $WT --release|" ] && break; sleep 0.1; done
  check "setsid nohup: the command saw the keep" "$(cat "$WORK/out.seen" 2> /dev/null)" "locked detached gate"
  check "setsid nohup: one keep, then one release" "$(calls)" "worktree-keep $WT --reason detached gate|worktree-keep $WT --release|"
  # the stub logs the release before it unlocks
  for _ in $(seq 1 100); do [ "$(lock_of "$WT")" = "-" ] && break; sleep 0.1; done
  check "setsid nohup: the tree is free afterwards" "$(lock_of "$WT")" "-"
else
  echo "skip - no setsid on this box (macOS); the detached row needs it"
fi

reset
if [ "$fail" -eq 0 ]; then echo "all worktree-kept tests passed"; else echo "worktree-kept tests FAILED"; fi
exit $fail
