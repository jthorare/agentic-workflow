#!/usr/bin/env bash
# Tests for the evidence pick of /postReview (issue 4990): /postReview attaches only an evidence.md that names the
# reviewed PR. Since issue 5001 the pick is the shared `evidence-select.sh pick --record evidence.md`, so review and
# postReview hold one match rule. The old pick was the newest proof/*/evidence.md of the whole state dir, any PR.
# A file belongs to the PR by its front matter: `pr:` (number, #number or the PR link), else `branch:` (the PR's head
# branch) or `head:` (7 or more hex characters that start the PR's head sha). No match prints nothing, and the built
# review body then has no Evidence section. `build` leaves the front matter out of the body.
# Issue 5019: a field name matches in any case and may be indented, backticks around a value are dropped, and a file
# that belongs by `pr:` or `branch:` with an older `head:` still attaches, under a "Proved at <sha>" line.
# Bash 3.2 compatible (the macOS runner).
set -euo pipefail

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
SCRIPT="$REPO/skills/postReview/scripts/post-review.sh"
SEL="$REPO/skills/_shared/scripts/evidence-select.sh"
SKILL="$REPO/skills/postReview/SKILL.md"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/post-review-evidence-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

HEAD_SHA="aaaa1111bbbb2222cccc3333dddd4444eeee5555"
PR="$TMPROOT/4987.pr.json"
cat > "$PR" <<EOF
{"number": 4987, "title": "Mine", "url": "https://github.com/acme/api/pull/4987", "headRefOid": "$HEAD_SHA",
 "headRefName": "feat/mine", "baseRefName": "main", "author": {"login": "someone"}, "reviews": []}
EOF

case_no=0
# new_proof: a fresh, empty proof dir in $P.
new_proof() { case_no=$((case_no + 1)); P="$TMPROOT/case$case_no/proof"; mkdir -p "$P"; }
# put <slug> <mtime as touch -t> <line>...: $P/<slug>/evidence.md holding those lines, with that mtime.
put() {
  local slug="$1" stamp="$2"; shift 2
  mkdir -p "$P/$slug"
  printf '%s\n' "$@" > "$P/$slug/evidence.md"
  touch -t "$stamp" "$P/$slug/evidence.md"
}
# evidence_for <pr.json>: the evidence.md Step 3 attaches, the way Step 3 asks for it: the same jq filters for the
# branch and the head (a row under "the skill text" holds SKILL.md to them).
evidence_for() {
  local dir
  dir="$(bash "$SEL" pick --root "$P" --record evidence.md --pr "$(jq -r '.number // ""' "$1")" \
    --branch "$(jq -r '.headRefName // ""' "$1")" --head "$(jq -r '.headRefOid // ""' "$1")")" || return
  printf '%s' "${dir:+$dir/evidence.md}"
}
# pick: "<exit> <stdout>" of the evidence pick on $P and the PR file.
pick() { local out rc=0; out="$(evidence_for "$PR" 2>/dev/null)" || rc=$?; printf '%s %s' "$rc" "$out"; }
expect() { local want="$1" name="$2" got; got="$(pick)"; [ "$got" = "$want" ] && ok "$name" || fail "$name: want '$want', got '$got'"; }

OTHER=(--- "stage: M-3u S1 findings viewer" "pr: 4111" "branch: feat/other" "head: 9999000011112222333344445555666677778888" --- "# Other PR's proof")

echo "the reported bug: another PR's evidence is newer"
new_proof
put mine 202611010900 --- "pr: 4987" --- "# Mine" "Verdict: PASS"
put other "202612150900" "${OTHER[@]}"
expect "0 $P/mine/evidence.md" "the older file of this PR wins over a newer file of another PR"

new_proof
put other 202612150900 "${OTHER[@]}"
put legacy 202612160900 "# SB-7 evidence (head b4be598cd)" "Verdict: PASS"
expect "0 " "no file of this PR prints nothing (another PR's file and a file with no front matter)"

echo "what makes a file this PR's"
new_proof
put a 202611010900 --- "branch: feat/mine" --- "# By branch"
put other 202612150900 "${OTHER[@]}"
expect "0 $P/a/evidence.md" "branch: equals the PR's head branch"

new_proof
put a 202611010900 --- "head: aaaa1111bb (fixes found here), viewer built at 6fefd9642d" --- "# By head"
put other 202612150900 "${OTHER[@]}"
expect "0 $P/a/evidence.md" "head: starts the PR's head sha (text after the sha ignored)"

new_proof
put a 202611010900 --- "pr: https://github.com/acme/api/pull/4987" --- "# By link"
expect "0 $P/a/evidence.md" "pr: as the PR link"

new_proof
put a 202611010900 --- "pr: '#4987'" --- "# By #number"
expect "0 $P/a/evidence.md" "pr: as a quoted #number"

new_proof
put old 202611010900 --- "pr: 4987" --- "# Old run"
put new 202611020900 --- "pr: 4987" --- "# New run"
put other 202612150900 "${OTHER[@]}"
expect "0 $P/new/evidence.md" "two files of this PR: the newer one"

# The folder mtimes are the other way round: a pick by the newest folder would print a.
new_proof
put a 202611010900 --- "pr: 4987" --- "# Older file, newer folder"
put b 202611020900 --- "pr: 4987" --- "# Newer file, older folder"
touch -t 202612010900 "$P/b"
touch -t 202612150900 "$P/a"
expect "0 $P/b/evidence.md" "two files of this PR: the newest file wins, not the newest folder"

new_proof
put "ph1 due soon" 202611010900 --- "pr: 4987" --- "# Spaces"
expect "0 $P/ph1 due soon/evidence.md" "a stage folder with spaces in its name"

new_proof
put a 202611010900 --- "branch: \`feat/mine\`" --- "# Backticked branch"
expect "0 $P/a/evidence.md" "branch: in backticks"

new_proof
put a 202611010900 --- "Branch: feat/mine" --- "# Capital field name"
expect "0 $P/a/evidence.md" "a field name in another case"

STALE="9999000011112222333344445555666677778888"
new_proof
put a 202611010900 --- "pr: 4987" "head: $STALE" --- "# Stale head, by pr"
expect "0 $P/a/evidence.md" "pr: matches and head: is an older sha: still this PR's"

new_proof
put a 202611010900 --- "branch: feat/mine" "head: $STALE" --- "# Stale head, by branch"
expect "0 $P/a/evidence.md" "branch: matches and head: is an older sha: still this PR's"

echo "what does not"
new_proof
put a 202611010900 --- "PR: 4111" "branch: feat/mine" --- "# PR: names another PR"
expect "0 " "an uppercase PR: naming another PR wins over a matching branch"

new_proof
put a 202611010900 --- "  pr: 4111" "branch: feat/mine" --- "# indented pr: names another PR"
expect "0 " "an indented pr: naming another PR wins over a matching branch"

new_proof
put a 202611010900 --- "branch: other" "branch: feat/mine" --- "# branch: twice"
expect "0 " "a repeated branch: the first line wins, so a matching second line is no match"

new_proof
put a 202611010900 --- "pr: 49870" --- "# Longer number"
put b 202611020900 --- "pr: 498" --- "# Shorter number"
put c 202611030900 --- "pr: https://github.com/acme/api/pull/14987" --- "# Another link"
expect "0 " "a pr: number that only contains this one"

new_proof
put a 202611010900 --- "pr: 4111" "branch: feat/mine" "head: $HEAD_SHA" --- "# pr: names another PR"
expect "0 " "pr: naming another PR wins over a matching branch and head"

new_proof
put a 202611010900 --- "head: aaaa11" --- "# Short sha"
put b 202611020900 --- "head: aaaa1111zz" --- "# Not hex"
put c 202611030900 --- "branch: feat/mine-2" --- "# Longer branch"
expect "0 " "a head: under 7 characters or not a sha, and a branch that only starts the same"

new_proof
put a 202611010900 "# Evidence" "pr: 4987" "branch: feat/mine" "head: $HEAD_SHA"
put b 202611020900 --- "stage: x" --- "pr: 4987" "branch: feat/mine"
put c 202611030900 --- "pr: 4987" "# front matter never closed"
expect "0 " "the fields outside the front matter, and front matter with no closing line"

new_proof
printf '{"number": 4987, "headRefOid": "", "reviews": []}\n' > "$TMPROOT/nobranch.pr.json"
put a 202611010900 --- "branch:" "head:" --- "# Empty fields"
got="$(rc=0; out="$(evidence_for "$TMPROOT/nobranch.pr.json" 2>/dev/null)" || rc=$?; printf '%s %s' "$rc" "$out")"
[ "$got" = "0 " ] && ok "empty fields never match a PR file with no branch and no head" || fail "empty fields: got '$got'"

echo "inputs"
P="$TMPROOT/no-such-dir/proof"
expect "0 " "a proof dir that does not exist prints nothing"
new_proof
expect "0 " "an empty proof dir prints nothing"
for args in "--record pack.json" "--record" "--record evidence.md"; do
  rc=0; bash "$SEL" pick --root "$P" --pr 4987 $args >/dev/null 2>&1 || rc=$?
  want=2; [ "$args" = "--record evidence.md" ] && want=0
  [ "$rc" = "$want" ] && ok "pick $args exits $want" || fail "pick $args: rc=$rc"
done
put a 202611010900 --- "pr: 4987" --- "# Mine"
rc=0; bash "$SEL" pick --root "$P" --record evidence.md --pr "" --branch "" --head "" >/dev/null 2>&1 || rc=$?
[ "$rc" = 2 ] && ok "pick --record evidence.md with --pr, --branch and --head all empty is usage exit 2" || fail "pick --record evidence.md, nothing known: rc=$rc"
printf '{"reviews": []}\n' > "$TMPROOT/empty.pr.json"
got="$(rc=0; out="$(evidence_for "$TMPROOT/empty.pr.json" 2>/dev/null)" || rc=$?; printf '%s %s' "$rc" "$out")"
[ "$got" = "2 " ] && ok "a PR file with no number, branch or head is usage exit 2, never the text null" || fail "a PR file with no fields: got '$got'"
rc=0; bash "$SCRIPT" evidence --proof-dir "$P" --pr "$PR" >/dev/null 2>&1 || rc=$?
[ "$rc" = 2 ] && ok "post-review.sh has no evidence subcommand left (usage exit 2)" || fail "post-review.sh evidence: rc=$rc"

echo "the review body, built the way Step 3 builds it"
STATE="$TMPROOT/4987.json"
cat > "$STATE" <<EOF
{"last_reviewed_sha": "$HEAD_SHA", "reviewers": [{"agent": "correctness", "issues": [
  {"id": "orders-no-index", "type": "general", "severity": "issue", "summary": "No index", "body": "Add an index."}]}]}
EOF
# body_for: the review body /postReview would post with $P as the proof dir.
body_for() {
  local evidence
  evidence="$(evidence_for "$PR" 2>/dev/null || true)"
  bash "$SCRIPT" build --state "$STATE" --pr "$PR" --hunks none --viewer me \
    ${evidence:+--evidence "$evidence"} --out "$TMPROOT/post.json" > /dev/null
  jq -r .body "$TMPROOT/post.json"
}

new_proof
put other 202612150900 "${OTHER[@]}"
body="$(body_for)"
case "$body" in *"### Evidence"*|*"Other PR's proof"*) fail "another PR's evidence is in the body" ;; *) ok "only another PR's evidence: no Evidence section" ;; esac

put mine 202611010900 --- "pr: 4987" "head: $HEAD_SHA" --- "# Mine" "Verdict: PASS"
body="$(body_for)"
case "$body" in *"### Evidence"*"Verdict: PASS"*) ok "this PR's evidence is under ### Evidence" ;; *) fail "this PR's evidence is missing from the body" ;; esac
case "$body" in *"Other PR's proof"*) fail "another PR's evidence is in the body beside this PR's" ;; *) ok "and the other PR's is not" ;; esac
case "$body" in *"pr: 4987"*|*"head: $HEAD_SHA"*) fail "the front matter is in the body" ;; *) ok "the front matter stays out of the body" ;; esac

case "$body" in *"Proved at"*) fail "a head: that is the PR head got the older-head line" ;; *) ok "no older-head line when head: is the PR head" ;; esac

NOTE="### Evidence

Proved at 9999000; the PR head is now aaaa111.

# Stale"
new_proof
put a 202611010900 --- "pr: 4987" "head: $STALE" --- "# Stale" "Verdict: PASS"
body="$(body_for)"
case "$body" in *"$NOTE"*"Verdict: PASS"*) ok "pr: matches, older head: the older-head line is first under ### Evidence" ;; *) fail "pr: matches, older head: no older-head line first under ### Evidence" ;; esac

new_proof
put a 202611010900 --- "branch: feat/mine" "  Head: \`${STALE:0:10}\` (before the rebase)" --- "# Stale" "Verdict: PASS"
body="$(body_for)"
case "$body" in *"$NOTE"*"Verdict: PASS"*) ok "branch: matches, older head: the same line" ;; *) fail "branch: matches, older head: no older-head line first under ### Evidence" ;; esac

new_proof
put a 202611010900 --- "pr: 4987" --- "# No head" "Verdict: PASS"
body="$(body_for)"
case "$body" in *"Proved at"*) fail "a file with no head: got the older-head line" ;; *"Verdict: PASS"*) ok "no head: field: no older-head line" ;; *) fail "no head: field: evidence missing" ;; esac

echo "the skill text"
if grep -qF 'ls -1t "$AW_DIR"/proof' "$SKILL"; then fail "SKILL.md still picks the newest proof/*/evidence.md"; else ok "SKILL.md no longer picks the newest proof/*/evidence.md"; fi
if grep -qE 'evidence-select\.sh" pick --root "\$AW_DIR/proof" --record evidence\.md ' "$SKILL"; then ok "SKILL.md asks the shared selector for the evidence"; else fail "SKILL.md does not call evidence-select.sh pick --record evidence.md"; fi
if grep -qF -- "--branch \"\$(jq -r '.headRefName // \"\"' " "$SKILL" && grep -qF -- "--head \"\$(jq -r '.headRefOid // \"\"' " "$SKILL"; then ok "Step 3 reads the branch and the head with // \"\", like evidence_for"; else fail "Step 3 does not read headRefName and headRefOid with // \"\""; fi
if grep -q 'post-review\.sh" evidence' "$SKILL"; then fail "SKILL.md still calls post-review.sh evidence"; else ok "SKILL.md no longer calls post-review.sh evidence"; fi
if grep -qE 'gh pr view .*--json [a-zA-Z,]*headRefName' "$SKILL"; then ok "Step 2 saves the PR's head branch"; else fail "Step 2's gh pr view does not ask for headRefName"; fi

echo
echo "passed: $PASS, failed: $FAIL"
[ "$FAIL" -eq 0 ]
