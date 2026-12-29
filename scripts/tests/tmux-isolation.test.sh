#!/usr/bin/env bash
# Tests for scripts/ci/tmux-isolation.sh. Runs no tmux: it only writes fixture files and scans them.
set -u
unset TMUX
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$DIR/scripts/ci/tmux-isolation.sh"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
mkdir -p "$W/scripts/tests" "$W/tests/Aw.X.Tests"

# scan <name> <body>: a one-file fixture tree; prints "<exit>:<number of violation lines>".
scan() {
  rm -f "$W"/scripts/tests/*.sh "$W"/tests/Aw.X.Tests/*.cs
  case "$1" in
    *.sh) printf '%s\n' "$2" > "$W/scripts/tests/$1" ;;
    *.cs) printf '%s\n' "$2" > "$W/tests/Aw.X.Tests/$1" ;;
  esac
  local out rc
  out="$(bash "$CHECK" --root "$W" 2> /dev/null)"; rc=$?
  echo "$rc:$(grep -c "^[^:]*:[0-9]*: " <<< "$out")"
}

check "a bare tmux call is a violation" "$(scan a.test.sh 'tmux kill-server')" "1:1"
check "tmux after && or a subshell is a violation" "$(scan a.test.sh 'cd x && tmux ls')" "1:1"
check "tmux inside a command substitution is a violation" "$(scan a.test.sh 'x="$(tmux list-sessions)"')" "1:1"
check "env tmux is a violation" "$(scan a.test.sh '  env FOO=1 tmux new-session -d')" "1:1"
check "command tmux is a violation" "$(scan a.test.sh 'command tmux ls')" "1:1"
check "tmux after if is a violation" "$(scan a.test.sh 'if tmux has-session -t x; then echo y; fi')" "1:1"
check "tmux after while is a violation" "$(scan a.test.sh 'while tmux ls; do sleep 1; done')" "1:1"
check "tmux after until is a violation" "$(scan a.test.sh 'until tmux ls; do sleep 1; done')" "1:1"
check "tmux after ! is a violation" "$(scan a.test.sh '! tmux ls')" "1:1"
check "tmux after then is a violation" "$(scan a.test.sh 'then tmux ls')" "1:1"
check "tmux after do is a violation" "$(scan a.test.sh 'do tmux ls')" "1:1"
check "tmux after else is a violation" "$(scan a.test.sh 'else tmux ls')" "1:1"
check "tmux inside braces is a violation" "$(scan a.test.sh '{ tmux ls; }')" "1:1"
check "timeout tmux is a violation" "$(scan a.test.sh 'timeout 5 tmux ls')" "1:1"
check "timeout with a flag and tmux is a violation" "$(scan a.test.sh 'timeout -k 1 5 tmux ls')" "1:1"
check "a VAR= prefix does not hide tmux" "$(scan a.test.sh 'TMUX= tmux ls')" "1:1"
check "several prefixes do not hide tmux" "$(scan a.test.sh 'A=1 B=2 tmux ls')" "1:1"
check "if with -L is allowed" "$(scan a.test.sh 'if tmux -L t1-private has-session -t x; then :; fi')" "0:0"
check "tmux mentioned as an argument is not a call" "$(scan a.test.sh 'if command -v tmux > /dev/null; then :; fi')" "0:0"
check "a quoted VAR=value prefix does not hide tmux" "$(scan a.test.sh 'X="$(date)" tmux ls')" "1:1"
check "a single-quoted VAR prefix does not hide tmux" "$(scan a.test.sh "X='a b' tmux ls")" "1:1"
check "sudo -u x tmux is a violation" "$(scan a.test.sh 'sudo -u x tmux ls')" "1:1"
check "sudo -E tmux is a violation" "$(scan a.test.sh 'sudo -E tmux ls')" "1:1"
check "tmux with -L is allowed" "$(scan a.test.sh 'tmux -L t1-private ls')" "0:0"
check "tmux with -S is allowed (a private path the caller owns)" "$(scan a.test.sh 'tmux -S "$W/sock" ls')" "0:0"
check "ttmux is allowed" "$(scan a.test.sh 'ttmux new-session -d -s x')" "0:0"
check "a line with AW_TMUX is allowed" "$(scan a.test.sh 'AW_TMUX="$stub" tmux ls')" "0:0"
check "a waiver comment is allowed" "$(scan a.test.sh 'tmux -V  # tmux-isolation: ok (version only, no server)')" "0:0"
check "a comment line is skipped" "$(scan a.test.sh '# tmux ls would be bad')" "0:0"
check "a package name in a string is not a call" "$(scan a.test.sh 'echo "brew install tmux"')" "0:0"
check "a file that sources scripts/test-tmux.sh may call plain tmux" "$(scan a.test.sh '. "$DIR/test-tmux.sh" || exit 2
tmux new-session -d -s x')" "0:0"
check "the source form of the helper counts too" "$(scan a.test.sh 'source "$DIR/scripts/test-tmux.sh"
tmux ls')" "0:0"
check "a file that only mentions the helper in a comment does not" "$(scan a.test.sh '# see scripts/test-tmux.sh
tmux ls')" "1:1"
check "C# starting tmux is a violation" "$(scan ATests.cs 'var p = Process.Start("tmux", "ls");')" "1:1"
check "C# FileName tmux is a violation" "$(scan ATests.cs 'var i = new ProcessStartInfo { FileName = "tmux" };')" "1:1"
check "C# CommandRequest tmux without -L is a violation" "$(scan ATests.cs 'new CommandRequest(["tmux", "ls"], t)')" "1:1"
check "C# CommandRequest tmux with -L is allowed" "$(scan ATests.cs 'new CommandRequest(["tmux", "-L", "t1", "ls"], t)')" "0:0"
check "C# strings that only mention tmux are fine" "$(scan ATests.cs 'Assert.Equal("tmux send-keys -t x", line);')" "0:0"
check "the C# waiver is allowed" "$(scan ATests.cs 'Process.Start("tmux", "-V"); // tmux-isolation: ok (version only)')" "0:0"
# kill-server names its server by a full socket path (#7062): with -L, a TMUX_TMPDIR that is missing sends it to /tmp, where the agents' own server is.
# at <path> <body>: a one-file fixture tree with the file at <path>; prints "<exit>:<number of violation lines>".
at() {
  local k out rc
  k="$(mktemp -d "$W/k.XXXXXX")"; mkdir -p "$k/$(dirname "$1")"; printf '%s\n' "$2" > "$k/$1"
  out="$(bash "$CHECK" --root "$k" 2> /dev/null)"; rc=$?
  echo "$rc:$(grep -c "^[^:]*:[0-9]*: " <<< "$out")"
}
check "kill-server with -L is a violation in a test" "$(at scripts/tests/a.test.sh 'tmux -L t1 kill-server')" "1:1"
check "kill-server with -L is a violation in a script" "$(at scripts/a.sh 'TMUX_TMPDIR="$d" tmux -L t1 kill-server')" "1:1"
check "kill-server without a socket is a violation in a script" "$(at scripts/a.sh 'tmux kill-server')" "1:1"
check "kill-server through a variable is a violation" "$(at tests/perf/a.sh '"${T[@]}" kill-server')" "1:1"
check "kill-server with -L is a violation in a skill's text" "$(at skills/x/SKILL.md 'Then run `tmux -L t1 kill-server`.')" "1:1"
check "kill-server with -L is a violation in Python" "$(at tests/fixtures/a.py 'subprocess.run(["tmux", "-L", name, "kill-server"])')" "1:1"
check "a C# call that kills a server by its name is a violation" "$(at tests/Aw.X.Tests/ATests.cs '_ = Run(name, "kill-server");')" "1:1"
check "a relative socket path is a violation" "$(at scripts/a.sh 'tmux -S t.sock kill-server')" "1:1"
check "the path of the agents' own server is a violation" "$(at scripts/a.sh 'tmux -S "/tmp/tmux-1000/sindri-launch" kill-server')" "1:1"
check "the shared path without quotes is a violation" "$(at scripts/a.sh 'tmux -S /tmp/tmux-1000/sindri-launch kill-server')" "1:1"
check "the shared path in single quotes is a violation" "$(at scripts/a.sh "tmux -S '/tmp/tmux-1000/sindri-launch' kill-server")" "1:1"
check "the shared path with a command in it is a violation" "$(at scripts/a.sh 'tmux -S "/tmp/tmux-$(id -u)/sindri-launch" kill-server')" "1:1"
check "the shared path with a quoted folder is a violation" "$(at scripts/a.sh 'tmux -S "$d"/sindri-launch -f /dev/null kill-server')" "1:1"
check "the shared path is a violation in Python" "$(at tests/fixtures/a.py 'run(["tmux", "-S", os.path.join(d, "sindri-launch"), "kill-server"])')" "1:1"
check "the shared path is a violation in C#" "$(at tests/Aw.X.Tests/ATests.cs '_ = Exec(["-S", "/tmp/tmux-1000/sindri-launch", "kill-server"]);')" "1:1"
check "another home's server name with its hash is allowed by its path" "$(at scripts/a.sh 'tmux -S "$d/sindri-launch-1a2b3c4d" kill-server')" "0:0"
check "the kill-server of adb is not tmux's" "$(at scripts/a.sh '"$ANDROID_HOME/platform-tools/adb" kill-server; adb kill-server; $ADB kill-server')" "0:0"
check "-S on another command of the line does not count" "$(at scripts/a.sh 'tmux -S "$d/t.sock" ls; tmux -L t1 kill-server')" "1:1"
check "kill-server with a socket path in a variable is allowed" "$(at scripts/a.sh 'tmux -S "$d/t.sock" kill-server')" "0:0"
check "kill-server with an absolute socket path is allowed" "$(at scripts/a.sh 'env -u TMUX tmux -S /tmp/x/t.sock -f /dev/null kill-server')" "0:0"
check "kill-server with -S is allowed in Python" "$(at tests/fixtures/a.py 'subprocess.run(["tmux", "-S", sock, "kill-server"])')" "0:0"
check "kill-server with -S is allowed in C#" "$(at tests/Aw.X.Tests/ATests.cs '_ = Exec(["-S", SocketPath, "kill-server"]);')" "0:0"
check "C# data that only names the verb is not a call" "$(at tests/Aw.X.Tests/ATests.cs '    [InlineData("kill-server")]')" "0:0"
check "the helper's shim gives a full path, so a file that sources it may end its server" "$(at scripts/tests/a.test.sh '. "$DIR/test-tmux.sh" || exit 2
tmux kill-server; ttmux kill-server')" "0:0"
check "a kill-server waiver needs its reason" "$(at scripts/a.sh 'tmux_ kill-server  # tmux-isolation: ok')" "1:1"
check "a kill-server waiver with a reason is allowed" "$(at scripts/a.sh 'tmux_ kill-server  # tmux-isolation: ok (tmux_ gives -S "$SOCK")')" "0:0"
check "a comment behind a command that names kill-server is skipped" "$(at scripts/a.sh 'tmux -L t1 ls   # never kill-server here')" "0:0"
check "a line that both rules hit is reported once" "$(at scripts/tests/a.test.sh 'tmux kill-server')" "1:1"
check "a comment that names kill-server is skipped" "$(at scripts/a.sh '# never tmux kill-server here')" "0:0"
# an ignored nested directory is not scanned inside a git checkout; outside one, .claude/worktrees is skipped
G="$(mktemp -d)" && N="$(mktemp -d)" || exit 1; trap 'rm -rf "$W" "$G" "$N"' EXIT
git -C "$G" init -q 2> /dev/null && mkdir -p "$G/scripts/tests" "$G/other/scripts/tests" && printf 'other/\n' > "$G/.gitignore" \
  && printf 'tmux ls\n' > "$G/other/scripts/tests/bad.test.sh" && printf 'echo ok\n' > "$G/scripts/tests/good.test.sh"
check "a nested ignored directory with a bad tmux line is not flagged (git)" "$(bash "$CHECK" --root "$G" > /dev/null 2>&1; echo $?)" "0"
printf 'tmux ls\n' > "$G/scripts/tests/bad.test.sh"
check "an untracked, unignored bad file is flagged (git)" "$(bash "$CHECK" --root "$G" > /dev/null 2>&1; echo $?)" "1"
mkdir -p "$N/.claude/worktrees/lane/scripts/tests" && printf 'tmux ls\n' > "$N/.claude/worktrees/lane/scripts/tests/bad.test.sh"
check "outside git, files under .claude/worktrees are skipped" "$(bash "$CHECK" --root "$N" > /dev/null 2>&1; echo $?)" "0"
check "the real tree is clean" "$(bash "$CHECK" > /dev/null 2>&1; echo $?)" "0"
check "an unknown flag is a usage error" "$(bash "$CHECK" --nope > /dev/null 2>&1; echo $?)" "2"
exit "$fail"
