#!/usr/bin/env bash
# Tests of scripts/check-error-codes.sh on fixture trees. CI runs the check on this repo in its gate job, as a warning.
# Bash 3.2.
set -uo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
check="$repo/scripts/check-error-codes.sh"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failed=0

# expect <name> <exit> <text that must be in the output, or ""> <args...>
expect() {
    local name="$1" want="$2" text="$3" out rc
    shift 3
    out="$(bash "$check" "$@" 2>&1)"
    rc=$?
    if [ "$rc" -ne "$want" ] || { [ -n "$text" ] && ! grep -qF -- "$text" <<<"$out"; }; then
        echo "FAIL $name: exit $rc (want $want), want text '$text'"
        printf '%s\n' "$out" | head -20
        failed=1
    else
        echo "PASS $name"
    fi
}

# tree <name>: a root with one raised code and its row
tree() {
    local root="$tmp/$1"
    mkdir -p "$root/src/App" "$root/src/App/obj" "$root/docs/sindri" "$root/scripts"
    printf '%s\n' 'class Errors { const string A = "SND-AB-001"; }' > "$root/src/App/Errors.cs"
    printf '%s\n' '| Code | Meaning | Fix |' '|---|---|---|' '| `SND-AB-001` | Broke. See `SND-AB-777`. | Fix it. |' > "$root/docs/sindri/errors.md"
    echo "$root"
}

r="$(tree clean)"
printf '%s\n' '// SND-AB-002 in a comment' '/// <summary>SND-AB-003</summary>' 'var x = 1; // SND-AB-004' 'var y = "SND-CONTEXT-242";' >> "$r/src/App/Errors.cs"
printf '%s\n' 'var z = "SND-AB-005";' > "$r/src/App/obj/Built.cs"
expect "comments, build output and inside codes need no row" 0 "" --root "$r"

r="$(tree norow)"
printf '%s\n' 'var x = "see SND-AB-002, then SND-AB-002";' >> "$r/src/App/Errors.cs"
expect "a code without a row is named at its line" 1 "src/App/Errors.cs:2: SND-AB-002 has no row" --root "$r"
expect "the finding says which row to add" 1 'add | `SND-AB-002` | Meaning | Fix | to docs/sindri/errors.md' --root "$r"
printf '%s\n' 'SND-AB-002 not written yet' > "$r/scripts/check-error-codes.known"
expect "a known finding passes" 0 "" --root "$r"

r="$(tree script)"
printf '%s\n' 'fail("SND-AB-006");' > "$r/src/App/page.js"
expect "a code in a script counts" 1 "src/App/page.js:1: SND-AB-006 has no row" --root "$r"

r="$(tree unraised)"
printf '%s\n' '| `SND-AB-008`, `SND-AB-009` | Gone. | None. |' >> "$r/docs/sindri/errors.md"
expect "a row nobody raises is named at its line" 1 "docs/sindri/errors.md:4: SND-AB-009 has a row" --root "$r"

r="$(tree stale)"
printf '%s\n' '# a comment' 'SND-AB-001 not written yet' > "$r/scripts/check-error-codes.known"
expect "a known line that is no finding is one" 1 "scripts/check-error-codes.known:2: SND-AB-001 is listed as known" --root "$r"
printf '%s\n' 'SND-AB-002' > "$r/scripts/check-error-codes.known"
expect "a known line needs a reason" 1 "SND-AB-002 is listed without a reason" --root "$r"

# xargs is non-zero when one of its batches has no hit; the stand-in makes a batch of each file
r="$(tree batch)"
printf '%s\n' 'class Quiet {}' > "$r/src/App/Quiet.cs"
mkdir -p "$tmp/bin"
printf '%s\n' '#!/bin/sh' "exec '$(command -v xargs)' -n 1 \"\$@\"" > "$tmp/bin/xargs"
chmod +x "$tmp/bin/xargs"
PATH="$tmp/bin:$PATH" expect "a batch of files without a code is no failure" 0 "" --root "$r"

r="$(tree nocode)"
printf '%s\n' 'class Errors {}' > "$r/src/App/Errors.cs"
expect "no code at all is an error, not a list of dead rows" 2 "no SND- code found" --root "$r"

r="$(tree retired)"
printf '%s\n' '' '## Retired (reserved, never reused)' '' '| `SND-AB-010` | Gone. |' '| `SND-AB-011` | Gone. |' '' '## Later' '' \
    '| `SND-AB-012` | Broke. | Fix it. |' >> "$r/docs/sindri/errors.md"
printf '%s\n' 'var x = "SND-AB-011";' >> "$r/src/App/Errors.cs"
expect "a retired row needs no code, the next section does" 1 "SND-AB-012 has a row" --root "$r"
expect "a retired code used again is a finding" 1 "src/App/Errors.cs:2: SND-AB-011 has no row" --root "$r"

expect "an unknown argument is usage" 2 "usage:" --nope
expect "--root without a folder is usage" 2 "usage:" --root
expect "a root without the page" 2 "no docs/sindri/errors.md" --root "$tmp"

exit "$failed"
