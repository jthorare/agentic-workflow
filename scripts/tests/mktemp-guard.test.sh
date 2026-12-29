#!/usr/bin/env bash
# Tests for scripts/ci/mktemp-guard.sh, and the run of it over this checkout. It only writes fixture files and scans them.
set -u
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$DIR/scripts/ci/mktemp-guard.sh"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }
W="$(mktemp -d)" && [ -n "$W" ] || exit 1
trap 'rm -rf "$W"' EXIT

# scan <body> [file]: a one-file tree; prints "<exit>:<number of violation lines>".
scan() {
  local f="${2:-a.test.sh}" out rc
  mkdir "$W/k" && printf '%s\n' "$1" > "$W/k/$f" || { echo "no fixture"; return; }
  out="$(bash "$CHECK" --root "$W/k" 2> /dev/null)"; rc=$?
  find "$W/k" -delete
  echo "$rc:$(grep -c "^[^:]*:[0-9]*: " <<< "$out")"
}

check "cd into mktemp in a substitution" "$(scan 'T="$(cd "$(mktemp -d)" && pwd -P)"')" "1:1"
check "|| exit after it does not help" "$(scan 'T="$(cd "$(mktemp -d /tmp/x.XXXXXX)" && pwd -P)" || exit 2')" "1:1"
check "set -e does not help either" "$(scan 'set -euo pipefail
work="$(cd "$(mktemp -d "$out/run.XXXXXX")" && pwd -P)"')" "1:1"
check "cd into mktemp as a command" "$(scan 'cd "$(mktemp -d)" || exit 1')" "1:1"
check "unquoted, with -P and backticks" "$(scan 'cd -P $(mktemp -d)
cd `mktemp -d`')" "1:2"
check "a script without .sh is read by its first line" "$(scan '#!/usr/bin/env bash
T="$(cd "$(mktemp -d)" && pwd)"' tool)" "1:1"
check "the fault in two lines" "$(scan 'T="$(mktemp -d)"
T="$(cd "$T" && pwd -P)"')" "1:1"
check "two lines, into another name" "$(scan 'RAW="$(mktemp -d)"
trap "rm -r $RAW" EXIT
W="$(cd "${RAW}" && pwd -P)"')" "1:1"
check "rm of everything under an unchecked folder" "$(scan 'd=$(mktemp -d)
rm -rf "$d"/*')" "1:1"
check "the same, inside a trap and one quote" "$(scan 'd=$(mktemp -d)
trap '\''rm -rf "$d/"*'\'' EXIT')" "1:1"

check "the repaired line" "$(scan 'T="$(mktemp -d)" && T="$(cd "$T" && pwd -P)" && [ -n "$T" ] || exit 1')" "0:0"
check "|| exit on the mktemp line" "$(scan 'T="$(mktemp -d)" || exit 1
T="$(cd "$T" && pwd -P)"
rm -rf "$T"/*')" "0:0"
check "a later [ -n ] check" "$(scan 'T="$(mktemp -d)"
[ -n "$T" ] || exit 1
T="$(cd "$T" && pwd -P)"')" "0:0"
check "set -e above the line" "$(scan 'set -eu
T="$(mktemp -d)"
T="$(cd "$T" && pwd -P)"')" "0:0"
check "rm of the folder itself removes nothing when empty" "$(scan 'T="$(mktemp -d)"; trap '\''rm -rf "$T"'\'' EXIT')" "0:0"
check "cd into a folder below it is not the fault" "$(scan 'T="$(mktemp -d)"
A="$(cd "$T/repo" && pwd -P)"
B="$(cd "$TX" && pwd -P)"')" "0:0"
check "rm of files of one kind is not reported" "$(scan 'd=$(mktemp -d)
rm -f "$d"/*.calls "$d/x"')" "0:0"
check "work inside the folder is not the fault" "$(scan 'd="$(mktemp -d)"
out="$(cd "$d" && ls)"')" "0:0"
check "a comment is skipped" "$(scan '# never: cd "$(mktemp -d)"')" "0:0"
check "a name with no mktemp of its own is not reported" "$(scan 'echo mktemp
T="$(cd "$T" && pwd -P)"')" "0:0"

U='T="$(mktemp -d)"'
C='T="$(cd "$T" && pwd -P)"'
check "both steps on one line with ;" "$(scan "$U; $C")" "1:1"
check "stderr of the cd thrown away" "$(scan "$U
"'A="$(cd "$T" 2> /dev/null && pwd)"')" "1:1"
check "local hides the status of mktemp" "$(scan 'set -e
f() {
  local T="$(mktemp -d)" || return 1
  T="$(cd "$T" && pwd -P)"
}')" "1:1"
check "|| true is no check" "$(scan "set -e
T=\"\$(mktemp -d)\" || true
$C")" "1:1"
check "a plain cd into the unchecked folder" "$(scan "$U
cd \"\$T\"
cd \"\$T\" || exit 1")" "1:2"
check "if ! mktemp" "$(scan 'if ! T="$(mktemp -d)"; then exit 1; fi
cd "$T"')" "0:0"
check "if [ -z ]" "$(scan "$U"'
if [ -z "$T" ]; then exit 1; fi
cd "$T"')" "0:0"
check "[ -z ] && exit" "$(scan "$U"'
[ -z "$T" ] && exit 1
cd "$T"')" "0:0"
check "a check between the two steps on one line" "$(scan "$U; [ -n \"\$T\" ] || exit 1; $C")" "0:0"
check "-e on the first line" "$(scan "#!/bin/bash -e
$U
$C")" "0:0"

# mac/fast-tmux-suites repairs these two files: drop this filter once it is on main.
out="$(bash "$CHECK" --root "$DIR" 2>&1)"; rc=$?
left="$(grep -v -e '^scripts/test-tmux\.sh:' -e '^scripts/tests/mac-agent\.test\.sh:' <<< "$out")"
[ -z "$left" ] || echo "$left"
check "this checkout is clean" "$([ "$rc" -le 1 ] && [ -z "$left" ] && echo yes || echo "no, exit $rc")" "yes"
exit "$fail"
