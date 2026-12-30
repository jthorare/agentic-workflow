#!/usr/bin/env bash
# Tests for config/hooks/block-destructive.sh (#3621). Run: bash config/hooks/tests/block-destructive.test.sh
# 1. Only a real destructive command is judged: quoted text or a heredoc body that mentions one is allowed.
# 2. A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# Never touches $HOME.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/block-destructive.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"

# run_hook <command>: sets rc, out (stdout), err (stderr).
run_hook() {
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
allowed() { run_hook "$2"; check "$1: allowed (exit 0)" "$rc" "0"; }
blocked() {
  run_hook "$2"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: reason on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

# --- real destructive commands stay blocked, with the reason on stderr ---
blocked "rm -rf" "rm -rf /tmp/some-dir"
blocked "rm -r -f" "rm -r -f build"
blocked "rm --recursive --force" "rm --recursive --force build"
blocked "rm after cd and &&" "cd /tmp && rm -rf out"
blocked "reset --hard" "git reset --hard HEAD~1"
blocked "push --force" "git push --force origin feature"
blocked "checkout ." "git checkout ."
blocked "restore ." "git restore ."
blocked "clean -fd" "git clean -fd"
blocked "bash -c with rm -rf" 'bash -c "rm -rf /tmp/x"'

# --- #3679: wrapped, grouped and quoted forms stay blocked ---
blocked "timeout wrapper" "timeout 30 rm -rf x"
blocked "if / then" "if true; then git reset --hard; fi"
blocked "subshell" "( git clean -fd )"
blocked "brace group" "{ git checkout .; }"
blocked "quoted path" 'rm -rf "dir with space"'
blocked "nohup and a trailing &" "nohup rm -rf x &"
blocked "command substitution" 'x=$(git reset --hard)'
allowed "timeout wrapper around a harmless command" "timeout 30 ls -f"
allowed "echo in then" 'if true; then echo "rm -rf x"; fi'

# --- #7062: kill-server only with a full socket path; by name it can reach the server that holds every agent's terminal ---
blocked "kill-server by name" "tmux -L t1 kill-server"
blocked "kill-server without a socket" "tmux kill-server"
blocked "kill-server by name with TMUX_TMPDIR" 'TMUX_TMPDIR="$H/tmux" tmux -L sindri-launch kill-server 2>/dev/null'
blocked "kill-server after another command" "tmux -S /tmp/x/t.sock ls; tmux -L t1 kill-server"
blocked "kill-server behind env and timeout" "env -u TMUX timeout 5 tmux -L t1 kill-server"
blocked "kill-server in a command substitution" 'x=$(tmux -L t1 kill-server)'
blocked "kill-server with tmux's full path" "/usr/bin/tmux -L t1 kill-server"
blocked "kill-server through a variable" '$T kill-server'
blocked "kill-server in bash -c" "bash -c 'tmux -L t1 kill-server'"
blocked "kill-server after a tmux separator" 'tmux -L t1 kill-session -t a \; kill-server'
blocked "kill-server with a relative socket path" "tmux -S t.sock kill-server"
blocked "kill-server at the path of the agents' own server" "tmux -S /tmp/tmux-1000/sindri-launch kill-server"
blocked "the agents' own server, path in double quotes" 'tmux -S "/tmp/tmux-1000/sindri-launch" kill-server'
blocked "the agents' own server, path in single quotes" "tmux -S '/tmp/tmux-1000/sindri-launch' -f /dev/null kill-server"
blocked "the agents' own server, folder in a variable" 'env -u TMUX tmux -S "$d/sindri-launch" kill-server'
blocked "the agents' own server, only the folder quoted" 'tmux -S "$d"/sindri-launch kill-server'
blocked "the agents' own server, a command in the path" 'tmux -S /tmp/tmux-$(id -u)/sindri-launch kill-server'
blocked "the agents' own server, path in bash -c" "bash -c 'tmux -S /tmp/tmux-1000/sindri-launch kill-server'"
allowed "another home's server name with its hash" 'tmux -S "$d/sindri-launch-1a2b3c4d" kill-server'
allowed "adb's own kill-server" "adb kill-server"
allowed "adb's kill-server after a tmux command" "tmux -L t1 ls; adb kill-server && adb start-server"
allowed "adb's kill-server by its path" "/opt/android/platform-tools/adb kill-server"
allowed "adb's kill-server by a quoted path" '"$ANDROID_HOME/platform-tools/adb" kill-server'
allowed "adb's kill-server through a variable" '$ADB -s emulator-5554 kill-server'
allowed "adb's kill-server through a quoted variable" '"${ADB}" kill-server'
allowed "adb's kill-server in bash -c" "bash -c 'adb kill-server'"
allowed "kill-server with a full socket path" "tmux -S /tmp/x/t.sock kill-server"
allowed "kill-server with a quoted socket path" 'env -u TMUX tmux -S "$d/t.sock" -f /dev/null kill-server'
allowed "kill-server with a socket path in a variable" 'tmux -S $SOCK kill-server'
allowed "a search for kill-server" "grep -rn kill-server scripts/test-tmux.sh"
allowed "a commit message that names kill-server" 'git commit -m "fix: tmux -L x kill-server"'
allowed "another tmux command by name" "tmux -L t1 list-sessions"

# --- text that only mentions one is not one ---
allowed "grep with a quoted rm -rf pattern" 'grep -nE "TMPDIR|sandbox|rm -rf" notes.md'
allowed "grep with a single-quoted pattern" "grep -n 'git reset --hard' notes.md"
allowed "commit message that names rm -rf" 'git commit -m "docs: never run rm -rf here"'
allowed "heredoc body with rm -rf" $'cat > notes.md <<\'EOF\'\nrm -rf /tmp/x\ngit reset --hard\nEOF'
allowed "multi-line quoted text" $'git commit -m "first\nrm -rf /\nlast"'

# --- commands that are fine ---
allowed "rm of one file" "rm notes.txt"
allowed "rm -r without force" "rm -r build"
allowed "rm and an unrelated -f in another command" "rm notes.txt && ls -f"
allowed "push --force-with-lease" "git push --force-with-lease origin feature"
allowed "checkout .gitignore" "git checkout .gitignore"
allowed "clean dry run" "git clean -n"
allowed "reset --soft" "git reset --soft HEAD~1"
allowed "ls" "ls -la"

[ "$fail" = 0 ] && echo "all passed" || exit 1
