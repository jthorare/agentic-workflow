#!/usr/bin/env bash
# scripts/ci/mktemp-guard.sh — static check: a failed mktemp never turns a temp folder into the current folder.
#
# When mktemp fails (a full disk), `cd ""` succeeds in bash 3.2, so `T="$(cd "$(mktemp -d)" && pwd -P)"` sets T to the current
# folder, and the suite's cleanup trap deletes it. `|| exit` after that line does not help: nothing on it fails.
# Write instead:  T="$(mktemp -d)" && T="$(cd "$T" && pwd -P)" && [ -n "$T" ] || exit 1
#
# Scanned: every tracked shell script and suite (*.sh, or a sh/bash first line) that names mktemp. Comment lines are skipped.
#   1. cd or pushd straight into $(mktemp ...). Always a violation.
#   2. X="$(cd "$V" && pwd)" where V came from an unchecked mktemp: the same fault in two lines.
#   3. rm -r or -f of "$V"/* where V came from an unchecked mktemp: an empty V deletes from /.
# V is checked when its line has || or &&, a later line has [ -n "$V" ] ||, [ -d "$V" ] || or ${V:?, or `set -e` stands at the
# start of a line above it. Not reported: `rm -rf "$V"` or "$V"/name with an empty V, which remove nothing of yours.
# Usage: scripts/ci/mktemp-guard.sh [--root DIR]   prints file:line: text for each violation; exit 0 clean, 1 violations, 2 usage.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
while [ $# -gt 0 ]; do
  case "$1" in
    --root) [ $# -ge 2 ] && [ -n "$2" ] || { echo "mktemp-guard: --root needs a directory" >&2; exit 2; }; ROOT="$(cd "$2" && pwd)" || exit 2; shift 2 ;;
    *) echo "usage: mktemp-guard.sh [--root DIR]" >&2; exit 2 ;;
  esac
done
cd "$ROOT" || exit 2

# Inside a git checkout, what git tracks or would track; outside one, every file under the root.
git_top="$(git rev-parse --show-toplevel 2> /dev/null || true)"
if [ -n "$git_top" ] && [ "$(cd "$git_top" && pwd -P)" = "$(pwd -P)" ]; then
  listing="$(git ls-files --cached --others --exclude-standard 2> /dev/null)"
else
  listing="$(find . -type f -print 2> /dev/null | sed 's|^\./||')"
fi
# This check and its test hold the bad forms as text.
files="$(grep -v -x -e 'scripts/ci/mktemp-guard.sh' -e 'scripts/tests/mktemp-guard.test.sh' <<< "$listing" \
  | tr '\n' '\0' | xargs -0 grep -lI -e mktemp /dev/null 2> /dev/null | sort \
  | while IFS= read -r f; do
      case "$f" in
        (*.sh) printf '%s\n' "$f" ;;
        (*) IFS= read -r first < "$f"; case "$first" in ('#!'*bash* | '#!'*/sh | '#!'*'env sh') printf '%s\n' "$f" ;; esac ;;
      esac
    done)"
[ -n "$files" ] || exit 0

# Plain awk (macOS, gawk, mawk): no \b, \s, {n} or POSIX classes.
out="$(tr '\n' '\0' <<< "$files" | xargs -0 awk '
  function report() { printf "%s:%d: %s\n", FILENAME, FNR, $0 }
  # all(t, w): t holds w as a whole word: the glob is all of the folder, not "$V"/*.log.
  function all(t, w,   i) {
    while ((i = index(t, w)) > 0) {
      t = substr(t, i + length(w))
      if (t == "" || t ~ /^[ \t;&|)\047]/) return 1
    }
    return 0
  }
  # word(t, w): t holds w and no name character follows it.
  function word(t, w,   i) {
    while ((i = index(t, w)) > 0) {
      t = substr(t, i + length(w))
      if (t !~ /^[A-Za-z0-9_\/]/) return 1
    }
    return 0
  }
  FNR == 1 { split("", unchecked); errexit = 0 }
  /^[ \t]*#/ { next }
  /^set -[a-zA-Z]*e/ || /^set -o errexit/ { errexit = 1 }
  {
    t = $0; gsub(/["{}]/, "", t); gsub(/ -P | -- /, " ", t)
    bad = (t ~ /(^|[^A-Za-z0-9_.-])(cd|pushd)[ \t]+(\$\(|`)[ \t]*(command[ \t]+)?mktemp/)
    for (v in unchecked) {
      if (index(t, "=$(cd $" v " && pwd") || index(t, "=$(cd $" v "; pwd") || index(t, "=$(cd $" v " 2>/dev/null && pwd")) bad = 1
      if (t ~ /(^|[^A-Za-z0-9_])rm[ \t]+-[a-zA-Z]*[rf]/ && all(t, "$" v "/*")) bad = 1
      if ((word(t, "[ -n $" v) || word(t, "[ -d $" v)) && index($0, "||") || index($0, "${" v ":?")) delete unchecked[v]
    }
    if (bad) report()
    rest = $0
    while (match(rest, /[A-Za-z_][A-Za-z0-9_]*="?(\$\(|`)[ \t]*(command[ \t]+)?mktemp/)) {
      name = substr(rest, RSTART, RLENGTH); sub(/=.*/, "", name)
      rest = substr(rest, RSTART + RLENGTH)
      tail = rest; sub(/;.*/, "", tail)
      if (errexit || index(tail, "||") || index(tail, "&&")) delete unchecked[name]
      else unchecked[name] = 1
    }
  }
')" || { echo "mktemp-guard: the scan failed" >&2; exit 2; }
[ -z "$out" ] && exit 0
printf '%s\n' "$out"
exit 1
