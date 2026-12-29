#!/usr/bin/env bash
# scripts/check-error-codes.sh — docs/sindri/errors.md is written by hand: every SND-… code in src/ needs a row, and every row needs a code.
#
# A code counts as raised when a .cs or .js file under src/ (not bin/ or obj/) holds it outside a comment. A row is a table line that
# starts with "| `SND-"; the codes in its first cell are its codes. A row under "## Retired" keeps a code
# from being used again: it needs no code, and it is the row of a code that src/ still names. Codes that never leave Sindri are listed below and need no row.
# Findings that were already there are listed in scripts/check-error-codes.known, one "CODE reason" per line; a line there that is no
# longer a finding is a finding itself, so the list only shrinks by hand.
#
# Usage: scripts/check-error-codes.sh [--root DIR]
# Exit: 0 clean, 1 findings (file:line per finding), 2 usage, a missing input or no code found in src/.
# Bash 3.2 compatible.
set -euo pipefail
export LC_ALL=C

usage() {
    echo "usage: check-error-codes.sh [--root DIR]" >&2
    exit 2
}

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
while [ $# -gt 0 ]; do
    case "$1" in
        --root)
            [ $# -ge 2 ] || usage
            root="$2"
            shift 2
            ;;
        *) usage ;;
    esac
done

page=docs/sindri/errors.md
known=scripts/check-error-codes.known
cd "$root" 2>/dev/null || { echo "check-error-codes: no folder $root" >&2; exit 2; }
[ -f "$page" ] || { echo "check-error-codes: no $page under $root" >&2; exit 2; }
[ -d src ] || { echo "check-error-codes: no src/ under $root" >&2; exit 2; }

work="$(mktemp -d "${TMPDIR:-/tmp}/check-error-codes.XXXXXX")"
trap 'rm -rf "$work"' EXIT

# These never leave Sindri, so they need no row.
cat > "$work/inside" <<'INSIDE'
SND-CONTEXT-060 only a code inside a report or an answer
SND-CONTEXT-061 only a code inside a report or an answer
SND-CONTEXT-083 only a code inside a report or an answer
SND-CONTEXT-090 only a code inside a report or an answer
SND-CONTEXT-152 only a code inside a report or an answer
SND-CONTEXT-161 only a code inside a report or an answer
SND-CONTEXT-153 never leaves Sindri
SND-CONTEXT-242 the map build goes on without Jev's choice
SND-CONTEXT-243 the map build goes on without Jev's choice
INSIDE

# "CODE file:line", the first place of each code
find src \( -name bin -o -name obj \) -prune -o -type f \( -name '*.cs' -o -name '*.js' \) -print0 |
    { xargs -0 grep -nF 'SND-' /dev/null || true; } | # a batch without a hit makes xargs fail
    awk '
        {
            first = index($0, ":")
            file = substr($0, 1, first - 1)
            rest = substr($0, first + 1)
            second = index(rest, ":")
            nr = substr(rest, 1, second - 1)
            line = substr(rest, second + 1)
            if (line ~ /^[[:space:]]*(\/\/|\/\*|\*)/) next
            sub(/(^|[[:space:]])\/\/.*/, "", line)
            while (match(line, /SND-[A-Z0-9]+-[0-9][0-9][0-9]/)) {
                print substr(line, RSTART, RLENGTH), file, nr
                line = substr(line, RSTART + RLENGTH)
            }
        }' |
    sort -k1,1 -k2,2 -k3,3n |
    awk '!seen[$1]++ { print $1, $2 ":" $3 }' > "$work/raised"
[ -s "$work/raised" ] || { echo "check-error-codes: no SND- code found in the .cs and .js files under $root/src" >&2; exit 2; }

awk -F'|' -v page="$page" '
    /^## / { retired = /^## Retired/ }
    /^\| *`SND-/ {
        cell = $2
        while (match(cell, /SND-[A-Z0-9]+-[0-9][0-9][0-9]/)) {
            code = substr(cell, RSTART, RLENGTH)
            if (!seen[code]++) print code, page ":" FNR, retired + 0
            cell = substr(cell, RSTART + RLENGTH)
        }
    }' "$page" > "$work/rows"

[ -f "$known" ] && cp "$known" "$work/known" || : > "$work/known"

awk -v known="$known" '
    FILENAME == ARGV[1] { inside[$1] = 1; next }
    FILENAME == ARGV[2] { if ($0 !~ /^(#|[[:space:]]*$)/) { listed[$1] = FNR; if (NF < 2) print known ":" FNR ": " $1 " is listed without a reason" }; next }
    FILENAME == ARGV[3] { row[$1] = $2; retired[$1] = $3; next }
    { raised[$1] = $2 }
    END {
        for (code in raised) {
            if (code in row || code in inside) continue
            if (code in listed) used[code] = 1
            else print raised[code] ": " code " has no row: add | `" code "` | Meaning | Fix | to docs/sindri/errors.md"
        }
        for (code in row) {
            if (code in raised || retired[code]) continue
            if (code in listed) used[code] = 1
            else print row[code] ": " code " has a row, and nothing in src/ raises it"
        }
        for (code in listed) if (!(code in used)) print known ":" listed[code] ": " code " is listed as known and is not a finding any more"
    }' "$work/inside" "$work/known" "$work/rows" "$work/raised" | sort > "$work/findings"

if [ -s "$work/findings" ]; then
    cat "$work/findings"
    echo "check-error-codes: $(wc -l < "$work/findings" | tr -d ' ') finding(s)" >&2
    exit 1
fi
