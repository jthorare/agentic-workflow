#!/usr/bin/env bash
# A full disk makes `mktemp -d` fail. The tmux suites and scripts/test-tmux.sh must then stop before they make a trap that
# kills or removes: with an empty folder name, `pgrep -f "$WORK/"` matches every path on the computer, and `cd ""` stays in
# the current folder, which the trap then removes. Here mktemp fails and pgrep, kill, rm and tmux are stand-ins that only log.
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ML="$ROOT/scripts/tests/meta-launch.test.sh" MA="$ROOT/scripts/tests/mac-agent.test.sh"
T="$(mktemp -d)" && [ -n "$T" ] || exit 1
trap 'find "$T" -delete' EXIT
mkdir "$T/bin" "$T/cwd" "$T/tmp.own"
printf '#!/bin/sh\nexit 0\n' >"$T/bin/tmux"; chmod +x "$T/bin/tmux"
fail=0
check() { if [ "$2" = "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
# part FILE FIRST LAST: the lines of a suite from the first match to the last, closed as a function
part() { awk -v s="$2" -v e="$3" '$0 ~ s {f = 1} f {print} f && $0 ~ e {exit}' "$1"; echo '}'; }
# under CODE: run it where mktemp fails and nothing can signal or remove; $T/log gets every such call
under() {
  : >"$T/log"
  (
    cd "$T/cwd" || exit 9
    export PATH="$T/bin:$PATH"
    mktemp() { return 1; }
    pgrep() { echo "pgrep $*" >>"$T/log"; echo 999999999; }
    pkill() { echo "pkill $*" >>"$T/log"; }
    kill() { echo "kill $*" >>"$T/log"; }
    rm() { echo "rm $*" >>"$T/log"; }
    mac_stubs() { echo "went on" >>"$T/log"; exit 0; }
    ttmux_cleanup() { :; }
    eval "$1"
  ) >/dev/null 2>&1
  RC=$?
}
calls() { tr '\n' ';' <"$T/log"; }

setup="$(part "$ML" '^setup_part[(]' "^trap ")"
killer="$(awk '/^killstubs\(\)/ {f = 1} f {print} f && (/^}$/ || /sleep 0\.1; }$/) {exit}' "$ML")"
under "$killer
$setup
setup_part; echo 'went on' >>\"$T/log\""
check "meta-launch: a failed mktemp ends the part" "$RC" "1"
check "meta-launch: and signals and removes nothing" "$(calls)" ""
for bad in '' / /tmp "$T/cwd" /nowhere/tmp.gone; do
  under "$killer
WORK='$bad'; killstubs ''; killstubs"
  check "killstubs refuses the folder '$bad'" "$(calls)" ""
done
under "$killer
WORK='$T/tmp.own'; killstubs"
check "killstubs searches below the part's own temp folder" "$(grep -c "^pgrep -f $T/tmp.own/codex" "$T/log")" "1"

under "$(part "$MA" '^run_part[(]' 'mac_stubs ')
run_part start"
check "mac-agent: a failed mktemp ends the part" "$RC" "1"
check "mac-agent: before it sets anything up" "$(calls)" ""

under ". '$ROOT/scripts/test-tmux.sh' || exit 3"
check "test-tmux.sh: a failed mktemp is refused" "$RC" "3"
check "test-tmux.sh: and nothing is made or removed here" "$(calls)$(ls -A "$T/cwd")" ""
exit $fail
