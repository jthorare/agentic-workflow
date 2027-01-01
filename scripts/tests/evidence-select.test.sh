#!/usr/bin/env bash
# skills/_shared/scripts/evidence-select.sh (issue 5000): review, shipRelease and bugHunt took the newest verification
# pack of the whole state dir, whatever PR it proved. The selector returns only a pack whose record names the PR at hand
# (the match rule /postReview used since issue 4990), or nothing. Also checked here: `stamp` prints the three
# fields a producer copies into its record, the consumers call the selector, and the producers call `stamp`.
# Runs on bash 3.2 (the macos-15 runner): no mapfile, no ${x,,}, no associative arrays.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SEL="$ROOT/skills/_shared/scripts/evidence-select.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-evidence-select.XXXXXX")"
trap 'rm -rf "$T"' EXIT
passes=0; fails=0
ok()  { passes=$((passes + 1)); echo "PASS: $1"; }
bad() { fails=$((fails + 1)); echo "FAIL: $1"; }

HEAD_A="aaaaaaa1111111111111111111111111111111aa"
HEAD_B="bbbbbbb2222222222222222222222222222222bb"

# pack ROOT RUN-ID MTIME JSON [FILE]: one run folder with its record, the folder's mtime set to MTIME ([[CC]YY]MMDDhhmm).
pack() {
  mkdir -p "$1/$2"
  [ -z "$4" ] || printf '%s\n' "$4" > "$1/$2/${5:-pack.json}"
  touch -t "$3" "$1/$2"
}
# pick ROOT: what the selector prints for PR B (12, feat/b, HEAD_B).
pick_b() { bash "$SEL" pick --root "$1" --pr 12 --branch feat/b --head "$HEAD_B" 2>&1; }
# expect LABEL GOT WANT
expect() { if [ "$2" = "$3" ]; then ok "$1"; else bad "$1: got '$2', want '$3'"; fi; }

# 1. The issue's bad case: PR A was proven at 10:00; PR B, with no pack of its own, asks at 11:00.
R="$T/bad/verification"
pack "$R" 20261216-100000-a 202612161000 "{\"verdict\":\"PASS\",\"pr\":11,\"branch\":\"feat/a\",\"head\":\"$HEAD_A\"}"
expect "PR B gets nothing when the only pack proves PR A" "$(pick_b "$R")" ""
bash "$SEL" pick --root "$R" --pr 12 --branch feat/b --head "$HEAD_B" > /dev/null 2>&1
expect "no match is exit 0" "$?" "0"
expect "PR A gets its own pack" "$(bash "$SEL" pick --root "$R" --pr 11 --branch feat/a --head "$HEAD_A" 2>&1)" "$R/20261216-100000-a"

# 2. A's pack is newer than B's: B still gets B's.
R="$T/newer/verification"
pack "$R" 20261216-090000-b 202612160900 "{\"pr\":12,\"branch\":\"feat/b\",\"head\":\"$HEAD_B\"}"
pack "$R" 20261216-100000-a 202612161000 "{\"pr\":11,\"branch\":\"feat/a\",\"head\":\"$HEAD_A\"}"
expect "an older pack of PR B wins over a newer pack of PR A" "$(pick_b "$R")" "$R/20261216-090000-b"

# 3. Two packs of PR B: the newest.
R="$T/two/verification"
pack "$R" 20261216-090000-b1 202612160900 '{"branch":"feat/b"}'
pack "$R" 20261216-100000-b2 202612161000 '{"branch":"feat/b"}'
expect "the newest of two matching packs" "$(pick_b "$R")" "$R/20261216-100000-b2"

# 4. One record per folder, each tried alone against PR B.
n=0
# one LABEL JSON WANT(match|none) [FILE]
one() {
  n=$((n + 1))
  local r="$T/one-$n/verification" want=""
  pack "$r" run 202612161000 "$2" "${4:-pack.json}"
  [ "$3" = match ] && want="$r/run"
  expect "$1" "$(pick_b "$r")" "$want"
}
one "pr as a number"                               '{"pr":12}' match
one "pr as a string"                               '{"pr":"12"}' match
one "pr as #12"                                    '{"pr":"#12"}' match
one "pr as a PR link"                              '{"pr":"https://github.com/acme/api/pull/12"}' match
one "pr as a PR link with a trailing slash"        '{"pr":"https://github.com/acme/api/pull/12/"}' match
one "another PR's number"                          '{"pr":11}' none
one "pr 120 is not pr 12"                          '{"pr":120}' none
one "pr decides alone: the branch can't rescue it" "{\"pr\":11,\"branch\":\"feat/b\",\"head\":\"$HEAD_B\"}" none
one "pr decides alone: it matches with another branch" '{"pr":12,"branch":"feat/renamed"}' match
one "an empty pr names no PR"                      '{"pr":"","branch":"feat/b"}' none
one "a null pr is no pr: the branch decides"       '{"pr":null,"branch":"feat/b"}' match
one "branch equals headRefName"                    '{"branch":"feat/b"}' match
one "another branch"                               '{"branch":"feat/a"}' none
one "a branch that only starts the same"           '{"branch":"feat/b2"}' none
one "head: the full sha"                           "{\"head\":\"$HEAD_B\"}" match
one "head: 7 characters"                           '{"head":"bbbbbbb"}' match
one "head: upper case"                             '{"head":"BBBBBBB2"}' match
one "head: 6 characters is too short"              '{"head":"bbbbbb"}' none
one "head: another commit"                         '{"head":"aaaaaaa1"}' none
one "head: not hex"                                '{"head":"bbbbbbbz"}' none
one "head: longer than the PR's sha"               "{\"head\":\"${HEAD_B}0\"}" none
one "a wrong branch with the right head"           '{"branch":"feat/a","head":"bbbbbbb2"}' match
one "an old pack with none of the fields"          '{"schema":"evidence-pack/v1","verdict":"PASS"}' none
one "an empty object"                              '{}' none
one "a record that is not an object"               '["feat/b"]' none
one "a record that is not JSON"                    'branch: feat/b' none
one "a folder with no record"                      '' none
one "a design run's comparison-report.json"        '{"branch":"feat/b"}' match comparison-report.json
one "a design run of another branch"               '{"branch":"feat/a"}' none comparison-report.json
one "pr 12.0 is pr 12 (issue 5025)"                '{"pr":12.0}' match
one "pr 12.5 is no PR"                             '{"pr":12.5,"branch":"feat/b"}' none

# 4b. A record with no pr on a default branch matches by head only (issue 5025): a fork PR whose head branch is `main`
#     asks with --branch main, and a verify run on the base branch `main` recorded the same branch name.
m=0
# fork LABEL JSON WANT(match|none) [BRANCH]: PR 12 from a fork, head branch BRANCH (main), at HEAD_B. Stdout alone:
# an older head puts the stale note of 4c on stderr.
fork() {
  m=$((m + 1))
  local r="$T/fork-$m/verification" want=""
  pack "$r" run 202612161000 "$2"
  [ "$3" = match ] && want="$r/run"
  expect "$1" "$(bash "$SEL" pick --root "$r" --pr 12 --branch "${4:-main}" --head "$HEAD_B" 2> /dev/null)" "$want"
}
fork "fork PR on main: a no-PR pack of main at another commit" "{\"pr\":null,\"branch\":\"main\",\"head\":\"$HEAD_A\"}" none
fork "fork PR on main: a pack of main with no pr field"        "{\"branch\":\"main\",\"head\":\"$HEAD_A\"}" none
fork "fork PR on main: a pack of main with no head"            '{"pr":null,"branch":"main"}' none
fork "fork PR on main: a no-PR pack of main at the PR head"    "{\"pr\":null,\"branch\":\"main\",\"head\":\"$HEAD_B\"}" match
fork "fork PR on main: a pack that names the PR"               "{\"pr\":12,\"branch\":\"main\",\"head\":\"$HEAD_A\"}" match
fork "the normal case: a no-PR pack of feat/b at an older commit" "{\"pr\":null,\"branch\":\"feat/b\",\"head\":\"$HEAD_A\"}" match feat/b
fork "master counts as a default branch"                       "{\"pr\":null,\"branch\":\"master\",\"head\":\"$HEAD_A\"}" none master
fork "a branch that only starts with main is a normal branch"  "{\"pr\":null,\"branch\":\"main-fix\",\"head\":\"$HEAD_A\"}" match main-fix

# 4c. The stale note (issue 5025): a match by pr or branch does not look at head. pick says on stderr when the record
#     picked was recorded at another commit than the caller's --head; stdout stays the folder alone.
R="$T/stale/verification"
pack "$R" old 202612161000 "{\"pr\":12,\"branch\":\"feat/b\",\"head\":\"$HEAD_A\"}"
expect "an older pack of the PR is still picked" "$(bash "$SEL" pick --root "$R" --pr 12 --branch feat/b --head "$HEAD_B" 2> "$T/stale.err")" "$R/old"
expect "and stderr says it is stale" "$(cat "$T/stale.err")" "evidence-select: stale: $R/old was recorded at $HEAD_A, the caller asks at $HEAD_B"
bash "$SEL" pick --root "$R" --pr 12 --branch feat/b > /dev/null 2> "$T/stale.err"
expect "no stale note when the caller gives no head" "$(cat "$T/stale.err")" ""
bash "$SEL" pick --root "$R" --pr 11 --branch feat/b --head "$HEAD_B" > /dev/null 2> "$T/stale.err"
expect "no stale note when nothing is picked" "$(cat "$T/stale.err")" ""
R="$T/fresh/verification"
pack "$R" short 202612161000 '{"pr":12,"head":"BBBBBBB2"}'
bash "$SEL" pick --root "$R" --pr 12 --head "$HEAD_B" > /dev/null 2> "$T/stale.err"
expect "no stale note when the pack's short head starts the caller's" "$(cat "$T/stale.err")" ""
pack "$R" nohead 202612161100 '{"pr":12}'
bash "$SEL" pick --root "$R" --pr 12 --head "$HEAD_B" > /dev/null 2> "$T/stale.err"
expect "no stale note when the pack records no head" "$(cat "$T/stale.err")" ""
mkdir -p "$T/stale-proof/s1"
printf -- '---\npr: 12\nhead: %s (old)\n---\ntext\n' "$HEAD_A" > "$T/stale-proof/s1/evidence.md"
bash "$SEL" pick --root "$T/stale-proof" --record evidence.md --pr 12 --head "$HEAD_B" > /dev/null 2> "$T/stale.err"
expect "the stale note for an evidence.md record" "$(cat "$T/stale.err")" "evidence-select: stale: $T/stale-proof/s1 was recorded at $HEAD_A, the caller asks at $HEAD_B"
# Issue 5093: the same commit, written with a different length or case, is not stale.
R="$T/same/verification"
pack "$R" full 202612161000 "{\"pr\":12,\"head\":\"$HEAD_B\"}"
bash "$SEL" pick --root "$R" --pr 12 --head "bbbbbbb2" > /dev/null 2> "$T/stale.err"
expect "no stale note when the caller's short head starts the pack's" "$(cat "$T/stale.err")" ""
bash "$SEL" pick --root "$R" --pr 12 --head "$(printf '%s' "$HEAD_B" | tr 'a-f' 'A-F')" > /dev/null 2> "$T/stale.err"
expect "no stale note for an upper-case caller head" "$(cat "$T/stale.err")" ""
R="$T/nothex/verification"
pack "$R" unk 202612161000 '{"pr":12,"head":"unknown"}'
bash "$SEL" pick --root "$R" --pr 12 --head "$HEAD_B" > /dev/null 2> "$T/stale.err"
expect "no stale note when the pack's head is not hex" "$(cat "$T/stale.err")" ""

# 5. What the caller knows. A pack with only a branch can't match a caller that knows only the number, and a pack that
#    names a PR can't match a caller with no number.
R="$T/caller/verification"
pack "$R" br 202612160900 '{"branch":"feat/b"}'
expect "caller with only --pr, pack with only branch" "$(bash "$SEL" pick --root "$R" --pr 12 2>&1)" ""
expect "caller with only --branch" "$(bash "$SEL" pick --root "$R" --branch feat/b 2>&1)" "$R/br"
expect "caller's --pr as #12 with a branch" "$(bash "$SEL" pick --root "$R" --pr '#12' --branch feat/b 2>&1)" "$R/br"
R="$T/caller2/verification"
pack "$R" pr 202612160900 '{"pr":12,"branch":"feat/b"}'
expect "pack names a PR, caller has no number" "$(bash "$SEL" pick --root "$R" --branch feat/b --head "$HEAD_B" 2>&1)" ""
expect "empty --pr and --head are 'not known'" "$(bash "$SEL" pick --root "$T/caller/verification" --pr "" --branch feat/b --head "" 2>&1)" "$T/caller/verification/br"

# 6. Roots that hold nothing, and usage.
expect "a root that doesn't exist prints nothing" "$(pick_b "$T/none/verification")" ""
mkdir -p "$T/empty/verification"
expect "an empty root prints nothing" "$(pick_b "$T/empty/verification")" ""
bash "$SEL" pick --pr 12 > /dev/null 2>&1;                              expect "no --root is usage" "$?" "2"
bash "$SEL" pick --root "$T/empty/verification" > /dev/null 2>&1;       expect "no PR, branch or head is usage" "$?" "2"
bash "$SEL" pick --root "$T/empty/verification" --pr abc > /dev/null 2>&1; expect "a --pr that is no number is usage" "$?" "2"
bash "$SEL" > /dev/null 2>&1;                                           expect "no command is usage" "$?" "2"

# 7. stamp: the fields of the checkout at hand, with a stub gh for the PR. This repo has no main, master or origin, so
# base is null here; evidence-check.test.sh covers a real base, a stacked one included.
G="$T/repo"; BIN="$T/bin"; mkdir -p "$G" "$BIN"
git -C "$G" init -q 2> /dev/null
git -C "$G" checkout -q -b feat/b
git -C "$G" -c user.name=t -c user.email=t@example.invalid commit -q --allow-empty -m one
sha="$(git -C "$G" rev-parse HEAD)"
cat > "$BIN/gh" <<'SH'
#!/bin/bash
# `gh pr view --json number,state --jq ...`: prints $GH_STUB_OUT and exits $GH_STUB_RC.
[ -z "${GH_STUB_OUT:-}" ] || printf '%s\n' "$GH_STUB_OUT"
exit "${GH_STUB_RC:-0}"
SH
chmod +x "$BIN/gh"
stamp() { PATH="$BIN:$PATH" bash "$SEL" stamp --cwd "$G" 2>&1; }
expect "stamp with an open PR"            "$(GH_STUB_OUT=12 stamp)"          "{\"pr\":12,\"branch\":\"feat/b\",\"head\":\"$sha\",\"base\":null}"
expect "stamp with no PR (gh fails)"      "$(GH_STUB_RC=1 stamp)"            "{\"pr\":null,\"branch\":\"feat/b\",\"head\":\"$sha\",\"base\":null}"
expect "stamp when gh prints no number"   "$(GH_STUB_OUT='no pull requests' stamp)" "{\"pr\":null,\"branch\":\"feat/b\",\"head\":\"$sha\",\"base\":null}"
git -C "$G" checkout -q --detach
expect "stamp on a detached HEAD has no branch and asks for no PR" "$(GH_STUB_OUT=12 stamp)" "{\"pr\":null,\"branch\":null,\"head\":\"$sha\",\"base\":null}"
mkdir -p "$T/norepo"
expect "stamp outside a repository" "$(PATH="$BIN:$PATH" GIT_CEILING_DIRECTORIES="$T" bash "$SEL" stamp --cwd "$T/norepo" 2>&1)" '{"pr":null,"branch":null,"head":null,"base":null}'
# A stamped record is found again by the same checkout's PR.
git -C "$G" checkout -q feat/b
R="$T/round/verification"
pack "$R" run 202612161000 "$(GH_STUB_OUT=12 stamp)"
expect "a stamped pack matches its PR" "$(bash "$SEL" pick --root "$R" --pr 12 --branch feat/b --head "$sha" 2>&1)" "$R/run"
expect "a stamped pack matches no other PR" "$(bash "$SEL" pick --root "$R" --pr 13 --branch feat/c --head "$HEAD_A" 2>&1)" ""

# 8. The consumers call the selector, and no skill picks the newest run folder of a verification root for a PR.
#    Allowed: the three skills that read back the run they started themselves a moment ago.
for f in skills/review/SKILL.md skills/shipRelease/SKILL.md skills/bugHunt/SKILL.md skills/_shared/evidence-pack.md; do
  if grep -q 'evidence-select\.sh" pick' "$ROOT/$f"; then ok "$f calls the selector"; else bad "$f does not call evidence-select.sh pick"; fi
done
hits="$(cd "$ROOT" && grep -rnE 'ls -1d?t "\$AW_DIR/(verification|design/verify)/"\*/ ' skills bootstrap 2> /dev/null \
  | grep -vE '^skills/(verify-app|design-verify|design-refine)/SKILL\.md:' || true)"
if [ -z "$hits" ]; then ok "no skill takes the newest run folder for a PR"; else bad "newest-folder picks left:"; printf '%s\n' "$hits" | sed 's/^/      | /'; fi

# 9. Every producer stamps its record.
for f in \
  skills/verify-app/references/web.md skills/verify-app/references/ios.md skills/verify-app/references/desktop.md \
  skills/design-verify/references/web.md skills/design-verify/references/ios.md skills/design-verify/references/desktop.md; do
  if grep -q 'evidence-select\.sh" stamp' "$ROOT/$f"; then ok "$f stamps its record"; else bad "$f does not call evidence-select.sh stamp"; fi
done

echo "evidence-select: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
