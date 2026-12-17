#!/usr/bin/env bash
# Tests for skills/review/scripts/gate-reopen.sh: may a closed proof gate finding reopen (#5327 review round 1).
# The first part walks /review -> /addressReview -> /review on a throwaway repo with the real scripts: a gate finding
# closed `fixed` must not reopen on its own fix commit, and a later change to its path must reopen it.
# Git repos and files live under one temp dir, removed on exit. No network, no gh, no model.
set -eu

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SKILLS="$(cd "$HERE/../.." && pwd)"
GR="$HERE/gate-reopen.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-gate-reopen.XXXXXX")"
trap 'cd / && find "$T" -delete' EXIT
export GIT_CONFIG_NOSYSTEM=1 GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid

fails=0 passes=0
ok() { passes=$((passes + 1)); }
bad() { echo "FAIL: $*"; fails=$((fails + 1)); }
same() { if [ "$2" = "$3" ]; then ok; else bad "$1: got '$2', want '$3'"; fi; } # name, got, want
holds() { if grep -qF -- "$3" <<< "$2"; then ok; else bad "$1: '$3' not in: $2"; fi; } # name, text, fixed string
need() { if [ "$2" != "$3" ]; then bad "setup, $1: got '$2', want '$3'"; fi; } # like same, for the setup of a row: not counted
doc_has() { if grep -qF -- "$3" "$SKILLS/$2"; then ok; else bad "$1: '$3' not in $2"; fi; } # name, file, fixed string
if ! command -v jq > /dev/null 2>&1; then echo "SKIP: gate-reopen.sh rows (no jq on PATH)"; exit 0; fi

new_repo() {
  mkdir -p "$T/$1" && cd "$T/$1"
  git init -q -b main .
  git config commit.gpgsign false
}
commit() { git add -A && git commit -q -m "$1"; }
sha() { git rev-parse "${1:-HEAD}"; }
decide() { bash "$GR" "$1" "$2" 2>&1 | awk -F'\t' -v id="$3" '$1 == id { print $2 }'; } # file, head, id
why() { bash "$GR" "$1" "$2" 2>&1 | awk -F'\t' -v id="$3" '$1 == id { print $3 }'; }

# The entry as /review Step 8 leaves it after a reopen. The fields that go are read out of SKILL.md, so a text that also
# clears `fix_commit` or `addressed_at` turns the rows below red.
reopened() { # review file: prints the first entry
  local gone
  gone="$(sed -n '/^   - `reopen`: /,/takes it up again/p' "$SKILLS/review/SKILL.md" | sed 's/takes it up again.*//' | grep -oE '`[a-z_]+(: null)?`' | tr -d '`' | sed 's/: null//' | grep -vx reopen || true)"
  jq -c --arg gone "$gone" '.reviewers[0].issues[0] | reduce ($gone | split("\n")[]) as $f (.; del(.[$f])) | .addressed = false' "$1"
}

tab="$(printf '\t')"
# --- the six steps of the review ------------------------------------------------------------------------------------
new_repo walk
R="$T/walk-aw/reviews"; mkdir -p "$R/77-evidence"
mkdir src
printf 'old\n' > src/csv.js; printf 'x\n' > README.md; commit base
git checkout -q -b feat
printf 'new\n' > src/csv.js; commit "feat"
H1="$(sha)"
d1="$(bash "$HERE/prepare-diff.sh" --base-ref main --head "$H1" --pr 77 --out "$R")"
id=csv-no-changed-path-run
# Step 1: review 1 raises it, /addressReview fixes it in commit F and closes it at the pushed head.
printf 'new, quoted\n' > src/csv.js; commit "fix: csv"
F="$(sha)"
printf '$ node src/csv.js\n"a,b"\n' > "$R/77-evidence/$id.md"
need "walk 1: gate-close closes the fix" "$(bash "$SKILLS/addressReview/scripts/gate-close.sh" --gate proof --status fixed --evidence "$R/77-evidence/$id.md" | sed -n 1p)" "decision=close"
jq -n --arg h1 "$H1" --arg f "$F" --arg d "$(sed -n 's/^diff_id=//p' <<< "$d1")" --arg id "$id" --arg e "$R/77-evidence/$id.md" '
  {commit_sha: $h1, last_reviewed_sha: $h1, reviewed_diff_id: $d, reviewers: [{agent: "proof-and-performance", issues: [
    {id: $id, gate: "proof", path: "src/csv.js", line: 1, addressed: true, outcome: "fixed", fix_commit: $f, closed_head_sha: $f, evidence: $e}]}]}' > "$R/77.json"
# Step 2: the next review's diff holds the fix commit and nothing else.
d2="$(bash "$HERE/prepare-diff.sh" --base-ref main --head "$F" --pr 77 --out "$R" --prev-sha "$H1" --prev-diff-id "$(jq -r .reviewed_diff_id "$R/77.json")")"
need "walk 2: the second review is incremental" "$(sed -n 1p <<< "$d2")" "mode=incremental"
need "walk 2: its file list names the fixed path" "$(cat "$R/77-files.txt")" "M${tab}src/csv.js"
# Steps 3 and 4: the lens reads that the code is unchanged and where the evidence is, and Step 8 keeps the close.
line="$(bash "$GR" --lines "$R/77.json" "$F" 2>&1 || true)"
holds "walk 3: the CLOSED_GATE line names the finding" "$line" "- CLOSED_GATE $id src/csv.js — proof gate, closed as fixed on this PR"
holds "walk 3: the CLOSED_GATE line names the evidence file" "$line" "evidence: $R/77-evidence/$id.md"
holds "walk 3: the CLOSED_GATE line says keep" "$line" "; keep: "
same "walk 4: the fix commit does not reopen its own finding" "$(decide "$R/77.json" "$F" "$id")" keep
jq '.reviewers[].issues[].path = null' "$R/77.json" > "$R/77-nopath.json"
same "walk 4: nor with path null" "$(decide "$R/77-nopath.json" "$F" "$id")" keep
# The same review in full mode: the last reviewed head is not in the clone, so the whole PR is the diff.
gone=1234567890123456789012345678901234567890
d2="$(bash "$HERE/prepare-diff.sh" --base-ref main --head "$F" --pr 77 --out "$R" --prev-sha "$gone" --prev-diff-id other)"
need "walk 4: this review is full" "$(sed -n 1p <<< "$d2")" "mode=full"
for f in 77 77-nopath; do
  jq --arg g "$gone" '.last_reviewed_sha = $g | .commit_sha = $g' "$R/$f.json" > "$R/full.json"
  same "walk 4: full mode keeps the close ($f)" "$(decide "$R/full.json" "$F" "$id")" keep
  jq 'del(.reviewers[].issues[].closed_head_sha)' "$R/$f.json" > "$R/old.json"
  same "walk 4: an old file with no closed_head_sha keeps the close ($f)" "$(decide "$R/old.json" "$F" "$id")" keep
done
# A commit that leaves the path alone keeps it closed, and a real change to the path reopens it.
printf 'other\n' > src/other.js; commit "other file"; O="$(sha)"
same "walk 5: another file's commit keeps it closed" "$(decide "$R/77.json" "$(sha)" "$id")" keep
printf 'new, quoted, streamed\n' > src/csv.js; commit "change the path again"
same "walk 6: a later change to the path reopens it" "$(decide "$R/77.json" "$(sha)" "$id")" reopen
holds "walk 6: the line says reopen" "$(bash "$GR" --lines "$R/77.json" "$(sha)" 2>&1 || true)" "; reopen: "
same "walk 6: with path null a later source change reopens it" "$(decide "$R/77-nopath.json" "$O" "$id")" reopen
# After the reopen the implementer only reruns the path, so there is nothing to commit. Step 7.1 check 1 needs the
# fix_commit of the reopened entry. Then the item closes as `fixed` again, and that close holds too.
for f in 77 77-nopath; do
  fix="$(reopened "$R/$f.json" | jq -r '.fix_commit // empty')"
  same "walk 7: check 1 finds the fix of the reopened entry ($f)" "$(git merge-base --is-ancestor "${fix:-none}" HEAD 2> /dev/null && echo yes)" yes
  same "walk 7: the reopened entry holds no old close ($f)" "$(reopened "$R/$f.json" | jq -r '[.closed_head_sha, .outcome, .evidence] | map(. // "-") | join(" ")')" "- - -"
  jq --arg h "$(sha)" '.reviewers[].issues[].closed_head_sha = $h' "$R/$f.json" > "$R/78.json"
  same "walk 7: closed again at the new head, it stays closed ($f)" "$(decide "$R/78.json" "$(sha)" "$id")" keep
done

# --- paths, outcomes, and what a finding compares with ----------------------------------------------------------------
new_repo cmp
mkdir -p src tests 'src/[id]'
printf '1\n' > src/a.js; printf '1\n' > 'src/[id]/page.js'; printf '1\n' > 'src/two words.js'; printf '1\n' > src/i; printf '1\n' > README.md
commit c0; C0="$(sha)"
J="$T/cmp.json"
one() { # path (or null), closed_head_sha, fix_commit, outcome, last_reviewed_sha: "" leaves a sha field out
  jq -n --arg p "$1" --arg c "$2" --arg f "$3" --arg o "$4" --arg l "$5" '
    {reviewers: [{agent: "x", issues: [{id: "g", gate: "performance", addressed: true, outcome: $o, path: (if $p == "null" then null else $p end)}
      + (if $c == "" then {} else {closed_head_sha: $c} end) + (if $f == "" then {} else {fix_commit: $f} end)]}]}
      + (if $l == "" then {} else {last_reviewed_sha: $l, commit_sha: $l} end)' > "$J"
}
printf '2\n' > README.md; commit readme; C1="$(sha)"
one null "$C0" "" fixed ""
same "path-less: a README-only commit keeps it closed" "$(decide "$J" "$C1" g)" keep
printf 't\n' > tests/a.test.js; commit "test only"; C2="$(sha)"
same "path-less: a test-only commit keeps it closed" "$(decide "$J" "$C2" g)" keep
printf '2\n' > 'src/[id]/page.js'; commit "bracket path"; C3="$(sha)"
same "path-less: a source change reopens it" "$(decide "$J" "$C3" g)" reopen
one "" "$C0" "" fixed ""
same "an empty path counts as no path" "$(decide "$J" "$C1" g)" keep
one 'src/[id]/page.js' "$C2" "" rejected ""
same "a path with brackets is read as written" "$(decide "$J" "$C3" g)" reopen
one src/i "$C2" "" rejected ""
same "a rejected finding on an untouched path keeps its close" "$(decide "$J" "$C3" g)" keep
printf '2\n' > 'src/two words.js'; commit "space path"; C4="$(sha)"
one 'src/two words.js' "$C3" "" n/a ""
same "a path with a space reopens an n/a" "$(decide "$J" "$C4" g)" reopen
cd src
same "from a subfolder the path still starts at the repo root" "$(decide "$J" "$C4" g)" reopen
one null "$C4" "" fixed ""
cd ..
printf '3\n' > src/i; commit "root source"; C5="$(sha)"
cd tests
same "from a subfolder a path-less finding still sees the whole tree" "$(decide "$J" "$C5" g)" reopen
cd ..
git rm -q src/a.js; git commit -q -m "delete"; C6="$(sha)"
one src/a.js "$C5" "" fixed ""
same "a deleted path reopens" "$(decide "$J" "$C6" g)" reopen
mkdir src/d; printf '1\n' > src/d/page.js; commit "a folder the brackets would match as a glob"; C7="$(sha)"
one 'src/[id]/page.js' "$C6" "" fixed ""
same "brackets in a path are no glob" "$(decide "$J" "$C7" g)" keep
git mv src/i src/j; git commit -q -m "rename only"; C8="$(sha)"
one null "$C7" "" fixed ""
same "path-less: a renamed source file reopens it" "$(decide "$J" "$C8" g)" reopen
printf '1\n' > 'src/a\b.js'; commit "backslash path"; C9="$(sha)"
one 'src/a\b.js' "$C8" "" fixed ""
same "a path with a backslash is read as written" "$(decide "$J" "$C9" g)" reopen

# --- entries closed before closed_head_sha existed --------------------------------------------------------------------
one 'src/[id]/page.js' "" "$C3" fixed "$C0"
same "old entry: the fix commit itself does not count as a change" "$(decide "$J" "$C4" g)" keep
one 'src/two words.js' "" "$C3" fixed "$C0"
same "old entry: a change after the fix commit reopens it" "$(decide "$J" "$C4" g)" reopen
one 'src/[id]/page.js' "" "" rejected "$C2"
same "old entry: a rejection compares with the last reviewed head" "$(decide "$J" "$C4" g)" reopen
one src/i "" "" rejected "$C2"
same "old entry: a rejection on an untouched path keeps its close" "$(decide "$J" "$C4" g)" keep
for f in last_reviewed_sha commit_sha; do
  one src/i "" "" rejected "$C2"
  jq --arg f "$f" 'del(.[$f])' "$J" > "$J.one"
  same "old entry: without $f the other one is the start" "$(decide "$J.one" "$C4" g)" keep
done
one src/i "" "" rejected ""
same "old entry: with no sha at all it reopens" "$(decide "$J" "$C4" g)" reopen

# --- a sha this clone does not hold -----------------------------------------------------------------------------------
one src/i "$gone" "" fixed ""
same "a missing sha is never read as unchanged" "$(decide "$J" "$C4" g)" reopen
holds "a missing sha is named in the reason" "$(why "$J" "$C4" g)" "closed_head_sha 1234567890 is not in this clone"
one src/i "$gone" "" rejected "$C2"
same "a missing sha falls back to the last reviewed head" "$(decide "$J" "$C4" g)" keep
holds "the fallback still names the missing sha" "$(why "$J" "$C4" g)" "closed_head_sha 1234567890 is not in this clone"
one src/d/page.js main "" fixed ""
same "a branch name is no sha: it moves with the branch" "$(decide "$J" "$(sha main)" g)" reopen
# git diff failing for another reason (exit 128, not 1) is not "unchanged" either.
mkdir "$T/bin"
printf '#!/bin/sh\nfor a in "$@"; do [ "$a" = diff ] && exit 128; done\nexec %s "$@"\n' "$(command -v git)" > "$T/bin/git"; chmod +x "$T/bin/git"
for p in src/i null; do
  one "$p" "$C2" "" fixed ""
  same "git diff failing reopens (path $p)" "$(PATH="$T/bin:$PATH" decide "$J" "$C2" g)" reopen
  holds "git diff failing is named (path $p)" "$(PATH="$T/bin:$PATH" why "$J" "$C2" g)" "exit 128"
done

# --- a rebase that rewrites the fix: the old head is still in the clone ------------------------------------------------
new_repo rb
mkdir src; printf 'a\n' > src/a.js; printf 'b\n' > b.js; commit base
git checkout -q -b feat; printf 'a2\n' > src/a.js; commit "fix"; OLD="$(sha)"
git checkout -q main; printf 'b2\n' > b.js; commit "main moves"; git checkout -q feat
GIT_COMMITTER_DATE="2031-01-02T00:00:00Z" git rebase -q main
one src/a.js "$OLD" "$OLD" fixed ""
same "after a rebase with the same code it stays closed" "$(decide "$J" "$(sha)" g)" keep
# /addressReview Step 7.1 for a finding that reopens later: the saved fix_commit is off the branch, and a local finding
# has no comment date. The kept addressed_at (here 2031-01-01, a day before the rebase) finds the rebased fix.
need "after a rebase the old fix_commit is off the branch" "$(git merge-base --is-ancestor "$OLD" HEAD || echo off)" off
jq '.reviewers[].issues[].addressed_at = "2031-01-01T00:00:00Z"' "$J" > "$J.at"
at="$(reopened "$J.at" | jq -r '.addressed_at // empty')"
same "the kept addressed_at finds the rebased fix" "$([ -z "$at" ] || git log -1 --format=%H --since="$at" HEAD -- src/a.js)" "$(sha)"
need "a start after the rebase finds nothing" "$(git log -1 --format=%H --since=2031-01-03T00:00:00Z HEAD -- src/a.js)" ""

# --- output and usage -------------------------------------------------------------------------------------------------
cat > "$J" <<'JSON'
{"reviewers": [{"agent": "x", "issues": [
  {"id": "open-one", "gate": "proof", "path": "src/a.js", "addressed": false},
  {"id": "plain", "path": "src/a.js", "addressed": true, "outcome": "fixed"}]}]}
JSON
rc=0; out="$(bash "$GR" "$J" "$(sha)" 2>&1)" || rc=$?
same "an open gate finding and an ordinary finding print nothing" "$rc:$out" "0:"
one src/a.js "$OLD" "" rejected ""
holds "a close with no evidence file says none" "$(bash "$GR" --lines "$J" "$(sha)" 2>&1 || true)" "evidence: none"
rc=0; bash "$GR" "$J" > /dev/null 2>&1 || rc=$?
same "no head is exit 2" "$rc" 2
rc=0; bash "$GR" "$J" "$gone" > /dev/null 2>&1 || rc=$?
same "a head this clone does not hold is exit 2" "$rc" 2
rc=0; bash "$GR" "$T/never.json" "$(sha)" > /dev/null 2>&1 || rc=$?
same "a missing review file is exit 2" "$rc" 2
printf 'not json\n' > "$T/bad.json"
rc=0; bash "$GR" "$T/bad.json" "$(sha)" > /dev/null 2>&1 || rc=$?
same "a file that is not JSON is exit 2" "$rc" 2

# --- the skill text uses the script and keeps the fields it reads -------------------------------------------------------
doc_has "/review Step 3 writes the lines with the script" review/SKILL.md 'gate-reopen.sh" --lines "$R/{number}.json" "{head_sha}"'
doc_has "/review Step 8 decides with the script" review/SKILL.md 'gate-reopen.sh" "$AW_DIR/reviews/{number}.json" "{head_sha}"'
doc_has "/review keeps fix_commit on a reopen" review/SKILL.md 'Keep `fix_commit` and `addressed_at`'
doc_has "/addressReview saves the head of the close" addressReview/SKILL.md '`closed_head_sha`'
doc_has "/addressReview finds a rebased fix by addressed_at" addressReview/SKILL.md "for a gate item that reopened, the entry's \`addressed_at\`"
doc_has "the review file names the field" _shared/review-file.md '| `closed_head_sha` |'
# One rule in every file (#5327 round 2): the old ones said "changed since the last review" and "only rejected or n/a".
doc_lacks() { if grep -qF -- "$3" "$SKILLS/$2"; then bad "$1: '$3' still in $2"; else ok; fi; } # name, file, fixed string
doc_lacks "the review file's outcome row holds for fixed too" _shared/review-file.md 'closed `rejected` or `n/a` is not raised again'
doc_has "the review file's re-run list names the reopen" _shared/review-file.md 'A closed gate finding is the exception'
doc_has "the gates doc says what an old file starts at" _shared/review-proof-gates.md '**An entry with no `closed_head_sha`**'
for f in review/lenses/proof-and-performance.md review/reviewer-prompt.md review/verifier-prompt.md review/SKILL.md _shared/review-proof-gates.md; do
  if grep -qE 'unless this diff changed|only when this diff changed|diff did not change the path|changed since the last' <<< "$(tr '\n' ' ' < "$SKILLS/$f" | tr -s ' ')"; then bad "$f still goes by the diff of this review"; else ok; fi
done
for f in review/lenses/proof-and-performance.md review/reviewer-prompt.md review/verifier-prompt.md; do
  doc_has "the lens text reads the decision off the line" "$f" '`reopen:`'
done

echo "gate-reopen: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
