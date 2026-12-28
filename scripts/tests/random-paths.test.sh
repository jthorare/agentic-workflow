#!/usr/bin/env bash
# No bash suite puts $RANDOM in a file or folder name (#7042): it has 32768 values, so a second round can draw a number
# again and read the files the first one left. `mktemp` makes a name that is new, or fails.
# Run: bash scripts/tests/random-paths.test.sh
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }

# hits: the lines of stdin with $RANDOM or ${RANDOM after a slash in the same word; comment lines don't count.
hits() { grep -E '/[^[:space:]"'\'']*\$\{?RANDOM' | grep -vE '^([^:]*:[0-9]+:)?[[:space:]]*#'; }
flagged() { if printf '%s\n' "$1" | hits >/dev/null; then echo yes; else echo no; fi; }

R='$RANDOM' B='${RANDOM}' # the samples are built from these, so this file has no hit of its own
check "a folder name is flagged" "$(flagged "SRV=\"\$WORK/srv-\$1-$R\"; mkdir -p \"\$SRV\"")" "yes"
check "a folder in the middle of a path is flagged" "$(flagged "X=\$WORK/case-$R/hooks")" "yes"
check "the form with braces is flagged" "$(flagged "X=\"\$WORK/a-$B.log\"")" "yes"
check "a value that is no path passes" "$(flagged "echo \"$R\" >>\"\$W/f\"")" "no"
check "mktemp passes" "$(flagged 'SRV="$(mktemp -d "$WORK/srv-XXXXXX")"')" "no"
check "a comment line passes" "$(flagged "  # was \$WORK/srv-$R")" "no"

files="$(git -C "$ROOT" ls-files '*.test.sh')"
check "the suites were found" "$(grep -c '^scripts/tests/agent-token.test.sh$' <<<"$files")" "1"
check "no suite names a file or folder with a random number (use mktemp)" \
  "$(git -C "$ROOT" grep -n 'RANDOM' -- '*.test.sh' | hits)" ""
exit "$fail"
