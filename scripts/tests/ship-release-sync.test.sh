#!/usr/bin/env bash
# skills/shipRelease/SKILL.md, Step 2 (Sync) and Step 5 (Push): the commands are read out of the skill and run against a
# scratch bare remote whose main moved after the branch was pushed. With an open PR the skill merges main, so the plain
# push fast-forwards; with none it rebases. A conflict, a PR on another base, a failed fetch or a gh that can't answer
# stops with a non-zero exit.
# Runs on bash 3.2 (the macos-15 runner).
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SKILL="$ROOT/skills/shipRelease/SKILL.md"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-ship-release-sync.XXXXXX")"
trap 'rm -rf "$T"' EXIT
passes=0; fails=0
ok()  { passes=$((passes + 1)); echo "PASS: $1"; }
bad() { fails=$((fails + 1)); echo "FAIL: $1"; }
expect() { if [ "$2" = "$3" ]; then ok "$1"; else bad "$1: got '$2', want '$3'"; fi; }
has() { case "$2" in *"$3"*) ok "$1" ;; *) bad "$1: '$3' is not in: $2" ;; esac; }

export AW_GIT_MODE=full GIT_CONFIG_NOSYSTEM=1 GIT_CONFIG_GLOBAL=/dev/null GIT_EDITOR=false
export GIT_AUTHOR_NAME=test GIT_AUTHOR_EMAIL=test@example.com GIT_COMMITTER_NAME=test GIT_COMMITTER_EMAIL=test@example.com

# Stub gh: records its arguments, prints $GH_PRS, or fails like a logged-out gh.
BIN="$T/bin"; mkdir -p "$BIN"
cat > "$BIN/gh" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$GH_CALLS"
[ -n "${GH_FAIL:-}" ] && { echo "HTTP 401" >&2; exit 1; }
printf '%s\n' "$GH_PRS"
STUB
chmod +x "$BIN/gh"
export PATH="$BIN:$PATH" GH_CALLS="$T/gh-calls.txt"
OPEN_PR='[{"number":7,"url":"https://github.com/acme/widgets/pull/7","baseRefName":"main"}]'

# The first bash block under a heading, with the skill's placeholders filled in.
block() {
  awk -v h="$1" '
    index($0, h) == 1 { on = 1; next }
    on && /^## / { exit }
    on && /^```bash$/ { code = 1; next }
    code && /^```$/ { exit }
    code { print }' "$SKILL" | sed -e 's/{branch}/feat\/x/g' -e 's/{base}/main/g'
}
block '## Step 2: Sync' > "$T/sync.sh"
block '## Step 5: Push' > "$T/push.sh"
has "Step 2 has a bash block that fetches" "$(cat "$T/sync.sh")" "git fetch origin"
has "Step 5 has a bash block that pushes" "$(cat "$T/push.sh")" "git push origin feat/x"
case "$(cat "$T/push.sh")" in *force*|*" -f"*|*" +"*) bad "Step 5 never forces" ;; *) ok "Step 5 never forces" ;; esac

# A pushed feat/x, then main moves: world <dir> <file main changes>.
world() {
  git init -q --bare -b main "$1/origin.git"
  git clone -q "$1/origin.git" "$1/work" 2> /dev/null
  ( cd "$1/work" || exit 1
    git checkout -q -B main
    echo base > a.txt; git add -A; git commit -q -m base; git push -q origin main
    git checkout -q -b feat/x
    echo feature > b.txt; git add -A; git commit -q -m feature; git push -q origin feat/x
    git checkout -q main
    echo moved > "$2"; git add -A; git commit -q -m "main moved"; git push -q origin main
    git checkout -q feat/x; git branch -q -f main main~1 ) || bad "world $1"
}
run() { ( cd "$1/work" && bash "$2" ) > "$1/out" 2>&1; }

# --- an open PR: merge, then a plain push ---
world "$T/open" c.txt
before="$(git -C "$T/open/work" rev-parse feat/x)"
GH_PRS="$OPEN_PR" run "$T/open" "$T/sync.sh"; expect "open PR: sync exits 0" "$?" "0"
run "$T/open" "$T/push.sh"; expect "open PR: the plain push is accepted" "$?" "0"
expect "open PR: the remote branch is at the local head" \
  "$(git -C "$T/open/origin.git" rev-parse feat/x)" "$(git -C "$T/open/work" rev-parse HEAD)"
git -C "$T/open/work" merge-base --is-ancestor "$before" HEAD; expect "open PR: the reviewed commit is still in the branch" "$?" "0"
git -C "$T/open/work" merge-base --is-ancestor origin/main HEAD; expect "open PR: main is in the branch" "$?" "0"
has "open PR: gh was asked for this branch, open only" "$(cat "$GH_CALLS")" "pr list --head feat/x --state open"

# --- no PR: rebase, as before ---
world "$T/none" c.txt
GH_PRS='[]' run "$T/none" "$T/sync.sh"; expect "no PR: sync exits 0" "$?" "0"
expect "no PR: no merge commit" "$(git -C "$T/none/work" rev-list --merges --count HEAD)" "0"
expect "no PR: the branch sits on main" "$(git -C "$T/none/work" rev-parse HEAD~1)" "$(git -C "$T/none/work" rev-parse origin/main)"

# --- a conflict stops and is left for a person ---
world "$T/conflict" b.txt
GH_PRS="$OPEN_PR" run "$T/conflict" "$T/sync.sh"; code=$?
if [ "$code" -ne 0 ]; then ok "conflict: sync exits non-zero"; else bad "conflict: sync exits non-zero"; fi
expect "conflict: the file is still unmerged (nothing resolved it)" "$(git -C "$T/conflict/work" diff --name-only --diff-filter=U)" "b.txt"
if git -C "$T/conflict/work" rev-parse -q --verify MERGE_HEAD > /dev/null; then ok "conflict: it was a merge"; else bad "conflict: it was a merge"; fi

world "$T/rebase" b.txt
GH_PRS='[]' run "$T/rebase" "$T/sync.sh"; code=$?
if [ "$code" -ne 0 ]; then ok "rebase conflict: sync exits non-zero"; else bad "rebase conflict: sync exits non-zero"; fi
expect "rebase conflict: the file is still unmerged" "$(git -C "$T/rebase/work" diff --name-only --diff-filter=U)" "b.txt"

# --- an open PR on another base: neither, the branch is stacked on something else ---
world "$T/stacked" c.txt
before="$(git -C "$T/stacked/work" rev-parse HEAD)"
GH_PRS='[{"number":8,"url":"https://github.com/acme/widgets/pull/8","baseRefName":"feat/a"}]' run "$T/stacked" "$T/sync.sh"; code=$?
if [ "$code" -ne 0 ]; then ok "other base: sync exits non-zero"; else bad "other base: sync exits non-zero"; fi
expect "other base: the branch did not move" "$(git -C "$T/stacked/work" rev-parse HEAD)" "$before"
has "other base: the message names the PR's base" "$(cat "$T/stacked/out")" "feat/a"

# --- the fetch fails: a stale origin/main is never merged or rebased on ---
world "$T/nofetch" c.txt
git -C "$T/nofetch/work" fetch -q origin
git -C "$T/nofetch/work" remote set-url origin "$T/gone.git"
before="$(git -C "$T/nofetch/work" rev-parse HEAD)"
GH_PRS="$OPEN_PR" run "$T/nofetch" "$T/sync.sh"; code=$?
if [ "$code" -ne 0 ]; then ok "fetch fails: sync exits non-zero"; else bad "fetch fails: sync exits non-zero"; fi
expect "fetch fails: the branch did not move" "$(git -C "$T/nofetch/work" rev-parse HEAD)" "$before"

# --- gh can't answer: neither merge nor rebase on a guess ---
world "$T/nogh" c.txt
before="$(git -C "$T/nogh/work" rev-parse HEAD)"
GH_FAIL=1 GH_PRS='' run "$T/nogh" "$T/sync.sh"; code=$?
if [ "$code" -ne 0 ]; then ok "gh fails: sync exits non-zero"; else bad "gh fails: sync exits non-zero"; fi
expect "gh fails: the branch did not move" "$(git -C "$T/nogh/work" rev-parse HEAD)" "$before"

echo "ship-release-sync: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
