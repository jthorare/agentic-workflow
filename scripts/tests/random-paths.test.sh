#!/usr/bin/env bash
# No bash suite puts $RANDOM in a file or folder name (#7042): it has 32768 values, so a second round can draw a number
# again and read the files the first one left. `mktemp` makes a name that is new, or fails.
# Run: bash scripts/tests/random-paths.test.sh
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
fail=0
check() { if [ "$2" == "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1; fi; }

# hits <dir> <file>...: file:line:text for each $RANDOM or ${RANDOM after a slash in the same word; comment lines don't count.
# grep reads the files itself, so the slash of a file's own path never counts as one of the line.
PATTERN='/[^[:space:]"'\'';]*\$\{?RANDOM'
hits() { local dir="$1"; shift; (cd "$dir" && grep -nHE "$PATTERN" -- "$@") | grep -vE '^[^:]*:[0-9]+:[[:space:]]*#'; }
W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
mkdir -p "$W/scripts/tests"
flagged() {
  printf '%s\n' "$1" >"$W/scripts/tests/file.test.sh"
  if [ -n "$(hits "$W" scripts/tests/file.test.sh)" ]; then echo yes; else echo no; fi
}

R='$RANDOM' B='${RANDOM}' # the samples are built from these, so this file has no hit of its own
check "a folder name is flagged" "$(flagged "SRV=\"\$WORK/srv-\$1-$R\"; mkdir -p \"\$SRV\"")" "yes"
check "a folder in the middle of a path is flagged" "$(flagged "X=\$WORK/case-$R/hooks")" "yes"
check "the form with braces is flagged" "$(flagged "X=\"\$WORK/a-$B.log\"")" "yes"
check "a value that is no path passes" "$(flagged "echo \"$R\" >>\"\$W/f\"")" "no"
check "a variable at the start of a line passes" "$(flagged "N=$R")" "no"
check "a variable after a path and a semicolon passes" "$(flagged "cd /tmp;N=$R")" "no"
check "mktemp passes" "$(flagged 'SRV="$(mktemp -d "$WORK/srv-XXXXXX")"')" "no"
check "a comment line passes" "$(flagged "  # was \$WORK/srv-$R")" "no"

files=()
while IFS= read -r f; do files+=("$f"); done < <(git -C "$ROOT" ls-files '*.test.sh')
check "the suites were found" "$(printf '%s\n' "${files[@]}" | grep -c '^scripts/tests/agent-token.test.sh$')" "1"
check "no suite names a file or folder with a random number (use mktemp)" "$(hits "$ROOT" "${files[@]}")" ""
exit "$fail"
