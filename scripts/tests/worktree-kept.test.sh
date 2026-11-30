#!/usr/bin/env bash
# Tests for scripts/worktree-kept.sh (issue 4604): the wrapper that keeps a worktree for the life of one command.
# Everything runs on a scratch repo with one linked worktree under mktemp -d. A stub `aw-meta` is first on PATH: it
# records each call and does the real `git worktree lock` / `unlock`, with the real verb's exit codes (0, and 2 with an
# AW-META-029 line for a path that can't be kept). Covers: keep and release around a passing command; a failing
# command's exit code passes through and the release still runs; TERM to the wrapper stops the command and releases;
# a tree that is already locked is not locked again and not released; a refused keep and a missing aw-meta do not run
# the command (exit 3), and AW_WORKTREE_KEPT_SOFT=1 runs it; the main checkout's refusal passes through; usage errors
# exit 2; --tree given, a subdirectory as --tree, and the default (the current directory's worktree); the command's
# stdout and stdin are its own; a start under `setsid nohup` with no terminal.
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
WORK="$(mktemp -d)"
WORK="$(cd "$WORK" && pwd -P)"
trap 'find "$WORK" -delete 2> /dev/null; exit $fail' EXIT
unset AW_WORKTREE_KEPT_SOFT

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
reset() { git -C "$REPO" worktree unlock "$WT" 2> /dev/null; : > "$LOG"; find "$WORK" -maxdepth 1 -name 'out.*' -delete; }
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

# --- a wrapper inside a wrapper: the inner one frees nothing, the outer one releases ---
reset
run --tree "$WT" --reason "outer" -- env PATH="$STUB_PATH" bash "$SCRIPT" --tree "$WT" --reason "inner" -- bash -c 'git -C "$1" worktree list --porcelain | grep "^locked"' _ "$REPO"
check "nested: exit 0" "$rc" "0"
check "nested: the inner command saw the outer keep" "$(cat "$WORK/out.1")" "locked outer"
check "nested: only the outer wrapper called aw-meta" "$(calls)" "worktree-keep $WT --reason outer|worktree-keep $WT --release|"
check "nested: the tree is free afterwards" "$(lock_of "$WT")" "-"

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
check "refused keep: no release" "$(calls)" "worktree-keep $WT --reason gate|"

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

# --- a detached start with no terminal: setsid nohup ---
reset
if command -v setsid > /dev/null 2>&1; then
  PATH="$STUB_PATH" setsid nohup bash "$SCRIPT" --tree "$WT" --reason "detached gate" -- \
    bash -c 'git -C "$1" worktree list --porcelain | grep "^locked" > "$2.tmp"; mv "$2.tmp" "$2"' _ "$REPO" "$WORK/out.seen" > "$WORK/out.1" 2> "$WORK/out.2" < /dev/null &
  for _ in $(seq 1 100); do [ "$(calls)" = "worktree-keep $WT --reason detached gate|worktree-keep $WT --release|" ] && break; sleep 0.1; done
  check "setsid nohup: the command saw the keep" "$(cat "$WORK/out.seen" 2> /dev/null)" "locked detached gate"
  check "setsid nohup: one keep, then one release" "$(calls)" "worktree-keep $WT --reason detached gate|worktree-keep $WT --release|"
  check "setsid nohup: the tree is free afterwards" "$(lock_of "$WT")" "-"
else
  echo "skip - no setsid on this box (macOS); the detached row needs it"
fi

reset
if [ "$fail" -eq 0 ]; then echo "all worktree-kept tests passed"; else echo "worktree-kept tests FAILED"; fi
exit $fail
