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
# clears `fix_commit` turns the rows below red.
reopened() { # review file: prints the first entry
  local gone
  gone="$(sed -n '/^   - `reopen`: /,/takes it up again/p' "$SKILLS/review/references/state-file.md" | sed 's/takes it up again.*//' | grep -oE '`[a-z_]+(: null)?`' | tr -d '`' | sed 's/: null//' | grep -vx reopen || true)"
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
holds "walk 3: the CLOSED_GATE line names the finding and its line" "$line" "- CLOSED_GATE $id src/csv.js:1 — proof gate, closed as fixed on this PR"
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

# What numstat prints no count for, and a .txt that is no doc (#5341).
printf 'a\0b\n' > src/rules.bin; commit "a binary"; C10="$(sha)"
one null "$C9" "" fixed ""
same "path-less: a changed binary file reopens it" "$(decide "$J" "$C10" g)" reopen
printf 'a\0b\n' > shot.png; commit "a screenshot"; C11="$(sha)"
one null "$C10" "" fixed ""
same "path-less: an image keeps it closed" "$(decide "$J" "$C11" g)" keep
printf 'driver==2\n' > requirements-dev.txt; commit "a dependency"; C12="$(sha)"
one null "$C11" "" fixed ""
same "path-less: a requirements file reopens it" "$(decide "$J" "$C12" g)" reopen
kept() { # name, want, path: one commit that changes only that path, then the path-less decision
  local was; was="$(sha)"; mkdir -p "$(dirname "$3")"; printf 'a\0b %s\n' "$1" > "$3"; commit "$1"
  one null "$was" "" fixed ""; same "path-less: $1" "$(decide "$J" "$(sha)" g)" "$2"
}
kept "a doc whose name ends in requirements.txt keeps it closed" keep docs/user-requirements.txt
kept "requirements.txt in a folder reopens it" reopen api/requirements.txt
kept "a file of a requirements folder reopens it" reopen requirements/base.txt
kept "an image with a quote in its name keeps it closed" keep 'src/a"b.png'
one src/gone.js "$C11" "" fixed ""
same "a path at neither commit keeps its close" "$(decide "$J" "$C12" g)" keep
holds "and the reason does not call it the same" "$(why "$J" "$C12" g)" "src/gone.js is at neither commit"
# Two closed findings in one file: each compares from its own sha.
jq -n --arg a "$C0" --arg b "$C5" '{reviewers: [{agent: "x", issues: [
  {id: "g1", gate: "proof", addressed: true, outcome: "rejected", path: "src/two words.js", closed_head_sha: $a},
  {id: "g2", gate: "proof", addressed: true, outcome: "rejected", path: "src/two words.js", closed_head_sha: $b}]}]}' > "$J"
same "two closed findings compare from their own sha" "$(decide "$J" "$C12" g1) $(decide "$J" "$C12" g2)" "reopen keep"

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

# Nor is size-gate.sh failing.
printf '#!/bin/sh\ncase "$1" in */size-gate.sh) exit 1 ;; esac\nexec %s "$@"\n' "$(command -v bash)" > "$T/bin/bash"; chmod +x "$T/bin/bash"; rm -f "$T/bin/git"
one null "$C2" "" fixed ""
same "size-gate.sh failing reopens" "$(PATH="$T/bin:$PATH" decide "$J" "$C2" g)" reopen

# --- a rebase that rewrites the fix: the old head is still in the clone ------------------------------------------------
new_repo rb
mkdir src; printf 'a\n' > src/a.js; printf 'b\n' > b.js; commit base
git checkout -q -b feat; printf 'a2\n' > src/a.js; commit "fix"; OLD="$(sha)"
git checkout -q main; printf 'b2\n' > b.js; commit "main moves"; git checkout -q feat
GIT_COMMITTER_DATE="2031-01-02T00:00:00Z" git rebase -q main
one src/a.js "$OLD" "$OLD" fixed ""
same "after a rebase with the same code it stays closed" "$(decide "$J" "$(sha)" g)" keep

# --- the head a close saves: gate-close.sh head, after a push that landed and after a rejected one (#5327 round 2) --------
GC="$SKILLS/addressReview/scripts/gate-close.sh" GI="$SKILLS/addressReview/scripts/gate-items.sh"
field() { sed -n "s/^$1=//p" <<< "$2"; } # key, output
mkdir -p "$T/push/src" && cd "$T/push" && git init -q -b feat . && git config commit.gpgsign false
printf 'one query\n' > src/db.js; printf 'x\n' > b.js; commit base; BASE="$(sha)"
git init -q --bare "$T/origin.git"; git remote add origin "$T/origin.git"; git push -q origin feat
git clone -q -b feat "$T/origin.git" "$T/colleague"
(cd "$T/colleague"; git config commit.gpgsign false; printf 'one query\na second query\n' > src/db.js; commit "a colleague's query"; git push -q origin feat)
THEIRS="$(git -C "$T/colleague" rev-parse HEAD)"
need "our push is rejected" "$(git push -q origin feat 2> /dev/null && echo landed || echo rejected)" rejected
out="$(bash "$GC" head feat 2>&1 || true)"
same "a rejected push saves the newest commit both sides have" "$(field closed_head_sha "$out")" "$BASE"
same "nothing of ours is missing on the PR" "$(field on_pr "$out")" yes
one src/db.js "$(field closed_head_sha "$out")" "" rejected ""
same "the colleague's change to the path reopens the finding" "$(decide "$J" "$THEIRS" g)" reopen
printf 'ours\n' > b.js; commit "our fix"
out="$(bash "$GC" head feat 2>&1 || true)"
same "with our own commit not pushed it is still that commit" "$(field closed_head_sha "$out")" "$BASE"
same "and the code the evidence ran on is not on the PR" "$(field on_pr "$out")" no
git pull -q --no-rebase --no-edit origin feat; git push -q origin feat; OURS="$(sha)"
out="$(bash "$GC" head feat 2>&1 || true)"
same "a push that landed saves our HEAD" "$(field closed_head_sha "$out")" "$OURS"
same "and all of it is on the PR" "$(field on_pr "$out")" yes
(cd "$T/colleague"; git pull -q origin feat; printf 'late\n' > src/db.js; commit "after our push"; git push -q origin feat)
same "a colleague's push right after ours does not move it" "$(field closed_head_sha "$(bash "$GC" head feat 2>&1 || true)")" "$OURS"
rc=0; out="$(bash "$GC" head no-such-branch 2> /dev/null)" || rc=$?
same "a branch that can't be fetched saves nothing" "$rc:$out" "1:"
rc=0; bash "$GC" head > /dev/null 2>&1 || rc=$?
same "head with no branch is exit 2" "$rc" 2

# --- a fix that edits the flagged line: finding-id.sh gives a new id, gate-reopen.sh --ids gives the closed one back ------
new_repo edited
mkdir src; seq 1 60 | sed 's/^/line /' > src/db.js; commit base; B0="$(sha)"
sed -i.bak 's/^line 9$/line 9 fixed/' src/db.js; rm -f src/db.js.bak; commit "fix on the flagged line"; B1="$(sha)"
K="$T/edited.json"
jq -n --arg h "$B0" --arg f "$B1" '{commit_sha: $h, last_reviewed_sha: $h, reviewers: [{agent: "proof-and-performance", issues: [
  {id: "db-no-baseline", lens_id: "no-baseline", gate: "performance", path: "src/db.js", line: 9, addressed: true, outcome: "fixed", fix_commit: $f, closed_head_sha: $f}]}]}' > "$K"
raise() { # review file, head, lines of this run's no-baseline findings on src/db.js: the final ids, as /review Step 7.3 sets them
  local f="$1" h="$2" l ids="" run="" seen="" saved addressed from
  shift 2
  for l in "$@"; do run="$run no-baseline@$l"; done
  saved="$(jq -r '.reviewers[].issues[] | select(.path == "src/db.js") | "\(.id)=\(.lens_id)@\(if .line_gone then "-" else .line // "" end)"' "$f")"
  addressed="$(jq -r '.reviewers[].issues[] | select(.path == "src/db.js" and .addressed == true) | .id' "$f")"
  from="$(jq -r '.commit_sha // empty' "$f")"
  for l in "$@"; do
    # shellcheck disable=SC2086 # lists of words
    ids="$ids $(bash "$HERE/finding-id.sh" id src/db.js no-baseline --line "$l" $saved --addressed $addressed --seen $seen --run $run ${from:+--from "$from" --to "$h"})"
    seen="$seen ${ids##* }@$l"
  done
  # shellcheck disable=SC2086
  ids "$f" "$h" src/db.js performance no-baseline $(paste -d@ <(printf '%s\n' $ids) <(printf '%s\n' "$@"))
}
ids() { # review file, head, path, gate, slug, ID@LINE...: gate-reopen.sh --ids, on one line
  bash "$GR" --ids "$@" 2>&1 | tr '\n' ' ' | sed 's/ $//'
}
got="$(raise "$K" "$B1" 9)"
same "edited line: the finding gets its closed id back" "$got" db-no-baseline
same "edited line: keep at the fix, for the id the run ends with" "$(decide "$K" "$B1" "$got")" keep
jq --arg h "$B1" '.commit_sha = $h | .reviewers[].issues[] |= (.line = null | .line_gone = true)' "$K" > "$K.gone"
sed -i.bak 's/^line 9 fixed$/line 9 changed again/' src/db.js; rm -f src/db.js.bak; commit "a later change"; B2="$(sha)"
got="$(raise "$K.gone" "$B2" 9)"
same "line_gone: the finding gets its closed id back" "$got" db-no-baseline
same "line_gone: reopen after a later change, for the id the run ends with" "$(decide "$K.gone" "$B2" "$got")" reopen
got="$(raise "$K.gone" "$B2" 9 40)"
same "two findings with one slug: one closed id, one new id" "$(tr ' ' '\n' <<< "$got" | sed -n 1p):$(tr ' ' '\n' <<< "$got" | sort -u | grep -c .)" "db-no-baseline:2"
# An open finding of the same slug keeps its own id, whichever of the two a lens raises.
jq '.reviewers[0].issues += [{id: "db-no-baseline-2", lens_id: "no-baseline", gate: "performance", path: "src/db.js", line: 40, addressed: false}]' "$K.gone" > "$K.two"
same "an open finding never takes the closed id" "$(raise "$K.two" "$B2" 40)" db-no-baseline-2
same "with both raised each gets its own" "$(raise "$K.two" "$B2" 9 40)" "db-no-baseline db-no-baseline-2"
ids_of() { ids "$K.gone" "$B2" "$@"; } # the file changed since the close: reopen
same "another path, gate or slug does not match" "$(ids_of src/x.js performance no-baseline n1@9) $(ids_of src/db.js proof no-baseline n2@9) $(ids_of src/db.js performance slower-than-baseline n3@9)" "n1 n2 n3"
same "two findings and one reopened entry, both new: only the first takes it" "$(ids_of src/db.js performance no-baseline n1@9 n2@40)" "db-no-baseline n2"
same "a closed id another finding of this run already has is not given twice" "$(ids_of src/db.js performance no-baseline n1@3 db-no-baseline@9)" "n1 db-no-baseline"
rc=0; bash "$GR" --ids "$K" "$B1" src/db.js performance no-baseline > /dev/null 2>&1 || rc=$?
same "--ids with no finding is exit 2" "$rc" 2
rc=0; bash "$GR" --ids "$K" "$B1" src/db.js performance no-baseline n1 > /dev/null 2>&1 || rc=$?
same "--ids with a finding that has no @<line> is exit 2, never a guess" "$rc" 2
# A review file with no closed gate finding, as after any ordinary first review: --ids prints the ids it was given.
shape() { printf '{"commit_sha":"%s","reviewers":[%s]}\n' "$B1" "$2" > "$T/shape-$1.json"; ids "$T/shape-$1.json" "$B2" src/db.js performance no-baseline n1@3 n2@9; }
entry() { printf '{"agent":"a","issues":[{"id":"e1","lens_id":"no-baseline","path":%s,"line":9,%s}]}' "$1" "$2"; }
same "--ids: no reviewers in the file" "$(shape none '')" "n1 n2"
same "--ids: only an open ordinary finding" "$(shape open "$(entry '"src/db.js"' '"addressed":false')")" "n1 n2"
same "--ids: only an open gate finding" "$(shape open-gate "$(entry '"src/db.js"' '"gate":"performance","addressed":false')")" "n1 n2"
same "--ids: only a closed ordinary finding" "$(shape closed "$(entry '"src/db.js"' '"addressed":true,"outcome":"fixed"')")" "n1 n2"
same "--ids: a closed gate finding on another path gives nothing" "$(shape other "$(entry '"src/x.js"' '"gate":"performance","addressed":true,"outcome":"fixed"')")" "n1 n2"
same "--ids: nor does one with no path" "$(shape nopath "$(entry null '"gate":"performance","addressed":true,"outcome":"fixed"')")" "n1 n2"

# --- only the closed spot gets the closed id: a new finding elsewhere in the file stays live (#5327 round 3) ---------------
new_repo spots
mkdir src; seq 1 100 | sed 's/^/line /' > src/db.js; commit base; S0="$(sha)"
A=db-no-baseline
put() { # name, awk program: src/db.js of S0 changed by it, as a commit on its own branch; prints the sha
  git checkout -q -b "$1" "$S0"; awk "$2" src/db.js > "$T/new.js"; cat "$T/new.js" > src/db.js; commit "$1"; sha
}
shut() { # outcome, closed_head_sha, "ID@LINE..."; @- is line_gone, @ no line. Review file in $P, its lines are at S0
  jq -n --arg o "$1" --arg h "$2" --arg e "$3" --arg c "$S0" '{commit_sha: $c, last_reviewed_sha: $c, reviewers: [{agent: "proof-and-performance", issues:
    ($e | split(" ") | map(split("@") as $x | {id: $x[0], lens_id: "no-baseline", gate: "performance", path: "src/db.js", addressed: true, outcome: $o, closed_head_sha: $h}
      + (if $x[1] == "-" then {line: null, line_gone: true} elif $x[1] == "" then {line: null} else {line: ($x[1] | tonumber)} end)))}]}' > "$P"
}
P="$T/spots.json"
live() { # name, head, the one line raised: its id has no closed entry
  local got; got="$(raise "$P" "$2" "$3")"
  same "$1" "$(jq -r --arg i "$got" '[.reviewers[].issues[] | select(.id == $i)] | length' "$P"):$(grep -c "^$A" <<< "$got")" "0:1"
}
for o in rejected fixed; do
  shut "$o" "$S0" "$A@9"
  need "nothing changed since the close ($o)" "$(decide "$P" "$S0" "$A")" keep
  live "unchanged file, closed $o on 9: a new finding on 80 stays live" "$S0" 80
  same "unchanged file, closed $o on 9: raised again on 9 it keeps the closed id" "$(raise "$P" "$S0" 9)" "$A"
  same "unchanged file, closed $o: new on 3, again on 9, only 9 gets the closed id" "$(raise "$P" "$S0" 3 9)" "$A-2 $A"
done
FX="$(put fix-adds '{ print ($0 == "line 9" ? "line 9 fixed" : $0) } $0 == "line 79" { print "a new query" }')"
shut fixed "$FX" "$A@9"
need "the fix does not reopen its finding" "$(decide "$P" "$FX" "$A")" keep
live "the fix for 9 adds line 80: the finding on 80 stays live" "$FX" 80
same "the fix for 9 adds line 80: 9 gets the closed id, 80 its own" "$(raise "$P" "$FX" 9 80)" "$A $A-3"
same "the fix edited 9, new on 3: only 9 gets the closed id" "$(raise "$P" "$FX" 3 9)" "$A-2 $A"
MV="$(put moved 'NR == 1 { print "top 1"; print "top 2" } $0 == "line 9" { print "nine a"; print "nine b"; next } { print }')"
shut fixed "$MV" "$A@9"
same "lines added above: the second line of the fix, now 12, gets the closed id" "$(raise "$P" "$MV" 12)" "$A"
live "lines added above: a finding on 9, the old number, stays live" "$MV" 9
live "a finding right below the fixed lines stays live" "$MV" 13
UP="$(put only-moved 'NR == 1 { print "top 1"; print "top 2" } { print }')"
shut rejected "$UP" "$A@9"
same "the closed line only moved: raised again on it, 11, it keeps the closed id" "$(raise "$P" "$UP" 11)" "$A"
live "the closed line only moved: a finding on the added line 1 stays live" "$UP" 1
DEL="$(put deleted '$0 == "line 9" { next } { print }')"
shut fixed "$DEL" "$A@9"
live "the fix deleted the line: the line now in its place stays live" "$DEL" 9
live "the fix deleted the line: the line above stays live" "$DEL" 8
TWO="$(put two '{ print ($0 == "line 9" || $0 == "line 40" ? $0 " fixed" : $0) }')"
shut fixed "$TWO" "$A@9 $A-2@40"
same "two closed, both edited: raised on 40 it gets the id closed on 40" "$(raise "$P" "$TWO" 40)" "$A-2"
same "two closed, both edited: each gets its own id" "$(raise "$P" "$TWO" 9 40)" "$A $A-2"
same "two closed, both edited, new on 80: 80 gets neither" "$(raise "$P" "$TWO" 9 40 80)" "$A $A-2 $A-5"
# An open entry of the same gate and slug in the lines that replaced the closed one: the finding can be the open one, still live (#5412).
also_open() { # ID, line, lens id: one more entry in $P, not addressed
  jq --arg i "$1" --argjson l "$2" --arg s "$3" '.reviewers[0].issues += [{id: $i, lens_id: $s, gate: "performance", path: "src/db.js", addressed: false, line: $l}]' "$P" > "$P.one"; mv "$P.one" "$P"
}
PAIR="$(put pair '{ print ($0 == "line 9" || $0 == "line 10" ? $0 " fixed" : $0) }')"
on_pair() { ids "$P" "$PAIR" src/db.js performance no-baseline "$@"; }
for at in 9 10; do
  shut fixed "$PAIR" "$A@9"; also_open "$A-2" "$at" no-baseline
  same "closed on 9, open on $at, one commit rewrote both lines: a new id on $at stays live" "$(on_pair "n1@$at")" n1
  same "closed on 9, open on $at: the closed id goes back when the open one has its own finding" "$(on_pair n1@9 "$A-2@10")" "$A $A-2"
done
shut fixed "$PAIR" "$A@9 $A-3@9"; also_open "$A-2" 10 no-baseline
same "two closed and one open in the rewritten lines: a new id stays live" "$(on_pair n1@9)" n1
shut fixed "$PAIR" "$A@9"; also_open "$A-2" 40 no-baseline
same "an open entry outside the rewritten lines changes nothing" "$(on_pair n1@9)" "$A"
shut fixed "$PAIR" "$A@9"; also_open "$A-2" 10 slower-than-baseline
same "an open entry of another slug changes nothing" "$(on_pair n1@9)" "$A"
BIG="$(put big '$0 == "line 9" { for (i = 1; i <= 6; i++) print "batch " i; next } { print }')"
shut fixed "$BIG" "$A@9"
same "two findings in the lines that replaced one closed line: can't tell, both stay live" "$(raise "$P" "$BIG" 9 14)" "$A-2 $A-3"
shut fixed "$FX" "$A@-"
live "line_gone and keep: the old line is not known, the finding stays live" "$FX" 9
shut fixed "$FX" "$A@"
live "a closed finding with no line and keep: the finding on 80 stays live" "$FX" 80
shut fixed "$FX" "$A@9"; jq 'del(.commit_sha)' "$P" > "$P.one"; mv "$P.one" "$P"
live "no commit_sha, so the closed line can't be found: a finding on 80 stays live" "$FX" 80
same "no commit_sha: nor does --ids guess for a finding on 9" "$(ids "$P" "$FX" src/db.js performance no-baseline n1@9)" n1
NEAR="$(put near '{ print ($0 == "line 9" ? "line 9 fixed" : $0) } $0 == "line 11" { print "a new query" }')"
shut fixed "$NEAR" "$A@9"
git config diff.interHunkContext 10
live "diff.interHunkContext joins the fix and a query 3 lines below: 12 stays live" "$NEAR" 12
same "diff.interHunkContext: 9 still gets the closed id" "$(raise "$P" "$NEAR" 9)" "$A"
git config --unset diff.interHunkContext
git checkout -q -b renamed "$S0"; git mv src/db.js src/store.js; sed -i.bak 's/^line 9$/line 9 fixed/' src/store.js; rm -f src/store.js.bak; commit rename; RN="$(sha)"
shut fixed "$RN" "$A@9"
same "a renamed file: no closed id on the new path" "$(ids "$P" "$RN" src/store.js performance no-baseline store-no-baseline@9)" store-no-baseline
# One closed entry keeps and one reopens: the finding outside the kept one's spot takes the reopened id, which is live.
shut fixed "$FX" "$A@9 $A-2@40"; jq --arg h "$S0" '.reviewers[].issues[1].closed_head_sha = $h' "$P" > "$P.one"; mv "$P.one" "$P"
need "the second one reopens" "$(decide "$P" "$FX" "$A") $(decide "$P" "$FX" "$A-2")" "keep reopen"
same "a finding elsewhere takes the reopened id, never the kept one" "$(raise "$P" "$FX" 80)" "$A-2"
same "and the kept one goes to its own spot" "$(raise "$P" "$FX" 3 9)" "$A-2 $A"

# The CLOSED_GATE line says where the closed finding sits at this head, so a lens can tell a second spot from it.
spot() { bash "$GR" --lines "$P" "$1" 2>&1 | sed -n 's/^- CLOSED_GATE [^ ]* \(.*\) — performance gate.*/\1/p'; }
shut fixed "$UP" "$A@9"
same "the line number at this head" "$(spot "$UP")" "src/db.js:11"
shut fixed "$BIG" "$A@9"
same "the lines that replaced it" "$(spot "$BIG")" "src/db.js:9-14"
shut fixed "$FX" "$A@9"
same "one line replaced by one" "$(spot "$FX")" "src/db.js:9"
shut fixed "$DEL" "$A@9"
same "a deleted line" "$(spot "$DEL")" "src/db.js (its line is gone)"
shut fixed "$FX" "$A@-"
same "line_gone" "$(spot "$FX")" "src/db.js (its line is gone)"
shut fixed "$FX" "$A@"
same "no line" "$(spot "$FX")" "src/db.js"
shut fixed "$FX" "$A@9"; jq --arg g "$gone" '.commit_sha = $g' "$P" > "$P.one"; mv "$P.one" "$P"
same "the line's commit is gone" "$(spot "$FX")" "src/db.js (line 9 at the last review)"
# A file with -diff in .gitattributes: a plain git diff says "Binary files differ" and names no line (#5341).
printf 'src/db.js -diff\n' > .git/info/attributes
shut fixed "$UP" "$A@9"
same "a -diff file: the line number at this head" "$(spot "$UP")" "src/db.js:11"
rm -f .git/info/attributes
NUL="$(put nul 'NR == 1 { print "top 1"; print "top 2" } { print } END { printf "a%cb\n", 0 }')"
shut fixed "$NUL" "$A@9"
same "a file with a NUL byte: the new line, and no warning" "$(spot "$NUL"):$(bash "$GR" --lines "$P" "$NUL" 2>&1 > /dev/null)" "src/db.js:11:"
cd "$T/edited"

# --- a close on evidence alone: nothing to stage, after each earlier outcome, with and without a comment ----------------
EV="$T/ev.md"; printf 'SEARCH events USING INDEX\n' > "$EV"; printf 'source: local\nSCAN events\n' > "$T/ev-baseline.md"
git init -q --bare "$T/edited.git"; git remote add origin "$T/edited.git"; git push -q origin main
for outcome in fixed rejected n/a; do
  for comment in 9001 null; do
    case "$outcome" in fixed) f="\"$B1\"" want="$B1" ;; *) f=null want=none ;; esac
    jq --arg o "$outcome" --argjson f "$f" --argjson c "$comment" '.reviewers[].issues[] |= (. + {outcome: $o, fix_commit: $f, posted_comment_id: $c, reply_body: "old", replied_at: "t"})' "$K.gone" > "$K.was"
    reopened "$K.was" > "$K.entry"
    saved="$(jq -r '.fix_commit // empty' "$K.entry")"
    out="$(bash "$GC" --gate performance --status fixed --evidence "$EV" --baseline "$T/ev-baseline.md" --fix-commit "$saved" 2>&1 || true)"
    same "evidence alone closes after $outcome (comment $comment)" "$(field decision "$out")" close
    same "and names the fix, never the later change, after $outcome (comment $comment)" "$(field fix_commit "$out")" "$want"
    out2="$(bash "$GC" head main 2>&1 || true)"
    jq -c --arg f "$(field fix_commit "$out")" --arg h "$(field closed_head_sha "$out2")" --slurpfile e "$K.entry" \
      '.reviewers[0].issues = [$e[0] + {addressed: true, outcome: "fixed", fix_commit: (if $f == "none" then null else $f end), closed_head_sha: $h}]' "$K.was" > "$K.closed"
    same "and stays closed after $outcome (comment $comment)" "$(decide "$K.closed" "$B2" db-no-baseline)" keep
    if [ "$want" = none ]; then w=db-no-baseline; else w=""; fi
    same "Step 4.3 can tell it from a readonly leftover after $outcome (comment $comment)" "$(bash "$GI" --evidence-only "$K.closed" 2>&1)" "$w"
  done
done
# A rebase took the saved fix off the branch: the close names no dead sha.
out="$(bash "$GC" --gate proof --status fixed --evidence "$EV" --fix-commit "$OLD" 2>&1 || true)"
same "a fix_commit that is not on the branch is not named" "$(field decision "$out"):$(field fix_commit "$out")" "close:none"
cat > "$J" <<'JSON'
{"reviewers": [{"agent": "x", "issues": [
  {"id": "readonly-left", "gate": "proof", "addressed": true, "outcome": "fixed", "fix_commit": null},
  {"id": "ordinary", "addressed": true, "outcome": "fixed", "fix_commit": null, "closed_head_sha": "abcdef1"},
  {"id": "with-commit", "gate": "proof", "addressed": true, "outcome": "fixed", "fix_commit": "abcdef1", "closed_head_sha": "abcdef1"},
  {"id": "rejected-one", "gate": "proof", "addressed": true, "outcome": "rejected", "fix_commit": null, "closed_head_sha": "abcdef1"},
  {"id": "still-open", "gate": "proof", "addressed": false, "outcome": "fixed", "fix_commit": null, "closed_head_sha": "abcdef1"},
  {"id": "on-evidence", "gate": "proof", "addressed": true, "outcome": "fixed", "fix_commit": null, "closed_head_sha": "abcdef1"}]}]}
JSON
same "--evidence-only lists a gate fix with a close head and no commit, and nothing else" "$(bash "$GI" --evidence-only "$J" 2>&1)" on-evidence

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
doc_has "/review Step 8 decides with the script" review/references/state-file.md 'gate-reopen.sh" "$AW_DIR/reviews/{number}.json" "{head_sha}"'
doc_has "/review keeps fix_commit on a reopen" review/references/state-file.md 'Keep `fix_commit`:'
doc_has "/addressReview saves the head of the close" addressReview/SKILL.md '`closed_head_sha`'
doc_has "/review Step 7.3 gives a closed id back" review/references/sprawl-and-merge.md 'gate-reopen.sh" --ids "$R/{number}.json" "{head_sha}" "<path>" <gate> <slug> <id@line ...>'
doc_has "/addressReview Step 8 reads the head with the script" addressReview/SKILL.md 'gate-close.sh" head {branch}'
doc_has "/addressReview Step 7.3 passes the saved commit" addressReview/SKILL.md '--fix-commit "$C"'
doc_has "/addressReview Step 4.3 asks the script" addressReview/SKILL.md 'gate-items.sh" --evidence-only "$AW_DIR/reviews/{N}.json"'
doc_has "an ordinary fixed item with no commit stays open" addressReview/SKILL.md 'an ordinary item has no commit and stays open'
doc_has "the implementer says when a gate item needed no code" addressReview/implementer-prompt.md '"evidence_only": true'
doc_has "a group commit is not the fix of an evidence-only item" addressReview/SKILL.md 'never into one with `evidence_only: true`'
doc_has "the review file names the field" _shared/review-file.md '| `closed_head_sha` |'
# A reopened finding goes up on GitHub again: /review writes the time, post-review.sh reads it (#5341).
doc_has "/review stamps a reopen" review/references/state-file.md 'Set `reopened_at` to the time now (`date -u +%Y-%m-%dT%H:%M:%SZ`)'
doc_has "the review file names the reopen time" _shared/review-file.md '| `reopened_at` |'
doc_has "the review file names the orchestrator's result file" _shared/review-file.md '| `{n}-result-orchestrator.json` |'
doc_has "CLOSED_GATE wins over FALSE_POSITIVE" review/reviewer-prompt.md 'the `CLOSED_GATE` line wins'
# One rule in every file (#5327 round 2): the old ones said "changed since the last review" and "only rejected or n/a".
doc_lacks() { if grep -qF -- "$3" "$SKILLS/$2"; then bad "$1: '$3' still in $2"; else ok; fi; } # name, file, fixed string
doc_lacks "the review file's outcome row holds for fixed too" _shared/review-file.md 'closed `rejected` or `n/a` is not raised again'
doc_lacks "an n/a set before dispatch needs no verdict" addressReview/SKILL.md 'Never mark an item addressed without a passing verdict'
doc_has "the review file's re-run list names the reopen" _shared/review-file.md 'A closed gate finding is the exception'
doc_has "the gates doc says what an old file starts at" _shared/review-proof-gates.md '**An entry with no `closed_head_sha`**'
for f in review/lenses/proof-and-performance.md review/reviewer-prompt.md review/verifier-prompt.md review/SKILL.md review/references/sprawl-and-merge.md review/references/state-file.md _shared/review-proof-gates.md; do
  if grep -qE 'unless this diff changed|only when this diff changed|diff did not change the path|changed since the last' <<< "$(tr '\n' ' ' < "$SKILLS/$f" | tr -s ' ')"; then bad "$f still goes by the diff of this review"; else ok; fi
done
for f in review/lenses/proof-and-performance.md review/reviewer-prompt.md review/verifier-prompt.md; do
  doc_has "the lens text reads the decision off the line" "$f" '`reopen:`'
done

echo "gate-reopen: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
