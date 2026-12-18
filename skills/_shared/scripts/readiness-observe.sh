#!/usr/bin/env bash
# Sindri's readiness decision for a pull request, observed only (issue 5222, position 04).
# prChampion and shipRelease print this line next to their own gates. Nothing acts on it: it never gates, never marks a
# PR ready and never writes to the forge. Acting on it waits for the project proof reader (position 08) and the pilot.
#
#   readiness-observe.sh <pr-link> <out-file>
#
# Runs `sindri review readiness <link> --json` once, saves its JSON to <out-file> and prints one line:
#   readiness (observe): held at <sha7>: CODE, CODE
#   readiness (observe): ready at <sha7>
#   readiness (observe): unavailable (sindri not installed | sindri exit N)
# Exit: always 0 once the arguments are there (observe only), 2 usage. Bash 3.2 safe.
set -uo pipefail
[ $# -eq 2 ] || { echo "usage: readiness-observe.sh <pr-link> <out-file>" >&2; exit 2; }
link="$1"; out="$2"
mkdir -p "$(dirname "$out")" 2>/dev/null || true
if ! command -v sindri >/dev/null 2>&1; then
  echo "readiness (observe): unavailable (sindri not installed)"
  exit 0
fi
sindri review readiness "$link" --json > "$out" 2>/dev/null
code=$?
if [ "$code" -ne 0 ] && [ "$code" -ne 1 ]; then
  echo "readiness (observe): unavailable (sindri exit $code)"
  exit 0
fi
jq -r '.decision | (.head // "")[0:7] as $h
  | if .ready then "readiness (observe): ready at \($h)"
    else "readiness (observe): held at \($h): \([.holds[].code] | join(", "))" end' "$out" 2>/dev/null \
  || echo "readiness (observe): unavailable (sindri answer unreadable)"
exit 0
