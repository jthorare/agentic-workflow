#!/usr/bin/env bash
# skills/_shared/scripts/evidence-select.sh `pick --cwd <dir>` (issue 5000): a caller that stands in the PR's checkout
# (shipRelease, bugHunt) asks with the fields `stamp` prints there. scripts/tests/evidence-select.test.sh holds the
# match rule and `stamp`; this suite holds only --cwd. Runs on bash 3.2: no mapfile, no ${x,,}, no associative arrays.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SEL="$ROOT/skills/_shared/scripts/evidence-select.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-evidence-select-co.XXXXXX")"
trap 'rm -rf "$T"' EXIT
passes=0; fails=0
ok()  { passes=$((passes + 1)); echo "PASS: $1"; }
bad() { fails=$((fails + 1)); echo "FAIL: $1"; }
expect() { if [ "$2" = "$3" ]; then ok "$1"; else bad "$1: got '$2', want '$3'"; fi; }
pack() { mkdir -p "$1/$2"; printf '%s\n' "$4" > "$1/$2/pack.json"; touch -t "$3" "$1/$2"; }

G="$T/repo"; BIN="$T/bin"; mkdir -p "$G" "$BIN"
git -C "$G" init -q 2> /dev/null
git -C "$G" checkout -q -b feat/b
git -C "$G" -c user.name=t -c user.email=t@example.invalid commit -q --allow-empty -m one
sha="$(git -C "$G" rev-parse HEAD)"
cat > "$BIN/gh" <<'SH'
#!/bin/bash
[ -z "${GH_STUB_OUT:-}" ] || printf '%s\n' "$GH_STUB_OUT"
exit "${GH_STUB_RC:-0}"
SH
chmod +x "$BIN/gh"
sel() { PATH="$BIN:$PATH" bash "$SEL" "$@" 2>&1; }

# The issue's bad case from a checkout: the only pack proves PR 11 on feat/a.
R="$T/bad/verification"
pack "$R" a 202612161000 '{"pr":11,"branch":"feat/a","head":"aaaaaaa1"}'
expect "a checkout of feat/b gets nothing from PR A's pack" "$(GH_STUB_OUT=12 sel pick --root "$R" --cwd "$G")" ""

# A run stamped in this checkout, before and after its PR opened.
R="$T/own/verification"
pack "$R" before 202612160900 "$(GH_STUB_RC=1 sel stamp --cwd "$G")"
expect "no PR yet: the branch finds the pack"                 "$(GH_STUB_RC=1 sel pick --root "$R" --cwd "$G")" "$R/before"
expect "the PR opened later: the branch still finds the pack" "$(GH_STUB_OUT=12 sel pick --root "$R" --cwd "$G")" "$R/before"
pack "$R" after 202612161000 "$(GH_STUB_OUT=12 sel stamp --cwd "$G")"
expect "a pack stamped with the PR is found by the checkout's PR" "$(GH_STUB_OUT=12 sel pick --root "$R" --cwd "$G")" "$R/after"
expect "the same pack with gh down falls back to the older one"   "$(GH_STUB_RC=1 sel pick --root "$R" --cwd "$G")" "$R/before"

# A given flag wins over the checkout's own value.
expect "--pr given wins over the checkout's PR" "$(GH_STUB_OUT=12 sel pick --root "$R" --cwd "$G" --pr 13)" "$R/before"
expect "--branch given wins over the checkout's branch" "$(GH_STUB_RC=1 sel pick --root "$R" --cwd "$G" --branch feat/zzz --head "")" ""

# A head-only pack and a detached HEAD.
R="$T/head/verification"
pack "$R" h 202612161000 "{\"head\":\"$sha\"}"
git -C "$G" checkout -q --detach
expect "a detached HEAD finds a pack by its head" "$(GH_STUB_OUT=12 sel pick --root "$R" --cwd "$G")" "$R/h"

# A pack with no PR on the checkout's default branch matches by head only (issue 5025). origin/HEAD names the default
# branch: here `develop`. The stale note goes to stderr, so these read stdout alone.
D="$T/dev"; mkdir -p "$D"
git -C "$D" init -q 2> /dev/null
git -C "$D" checkout -q -b develop
git -C "$D" -c user.name=t -c user.email=t@example.invalid commit -q --allow-empty -m one
old="$(git -C "$D" rev-parse HEAD)"
R="$T/default/verification"
pack "$R" base 202612161000 "$(PATH="$BIN:$PATH" GH_STUB_RC=1 bash "$SEL" stamp --cwd "$D")"
co() { PATH="$BIN:$PATH" GH_STUB_RC=1 bash "$SEL" pick --root "$R" --cwd "$D" 2> "$T/co.err"; }
expect "a no-PR pack of the checkout's branch at its head" "$(co)" "$R/base"
git -C "$D" -c user.name=t -c user.email=t@example.invalid commit -q --allow-empty -m two
expect "one commit later, a normal branch still finds it" "$(co)" "$R/base"
expect "and pick says the pack is stale" "$(cat "$T/co.err")" "evidence-select: stale: $R/base was recorded at $old, the caller asks at $(git -C "$D" rev-parse HEAD)"
git -C "$D" update-ref refs/remotes/origin/develop HEAD
git -C "$D" symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/develop
expect "origin/HEAD names develop: the same pack now needs the head" "$(co)" ""
git -C "$D" checkout -q --detach "$old"
expect "at the pack's own commit it matches again" "$(co)" "$R/base"

# No repository: nothing known, nothing printed, exit 0. A --cwd that is no folder is usage.
mkdir -p "$T/norepo"
out="$(PATH="$BIN:$PATH" GIT_CEILING_DIRECTORIES="$T" bash "$SEL" pick --root "$R" --cwd "$T/norepo" 2>&1)"; rc=$?
expect "outside a repository prints nothing" "$out" ""
expect "outside a repository is exit 0" "$rc" "0"
bash "$SEL" pick --root "$R" --cwd "$T/missing" > /dev/null 2>&1; expect "a --cwd that doesn't exist is usage" "$?" "2"

echo "evidence-select-checkout: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
