#!/usr/bin/env bash
# Tests for scripts/workspace-clean.sh on scratch repos under mktemp -d, with a stub gh that answers the merged pull requests
# it is given and a stub sindri that does nothing. Real git, real worktrees, real processes for "in use".
# The groups run side by side, each on its own repo; a group's lines are printed together.
# Run: bash scripts/tests/workspace-clean.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SCRIPT="$DIR/workspace-clean.sh"
fail=0
check() {
  if [ "$2" = "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rc=$?; [ ! -s "$WORK/holder" ] || kill "$(cat "$WORK/holder")" 2> /dev/null; find "$WORK" -delete 2> /dev/null; [ "$fail" -eq 0 ] || rc=1; exit "$rc"' EXIT
. "$DIR/lib/test-portable.sh"   # touch_ago
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
g() { git -c user.name=t -c user.email=t@example.invalid -c init.defaultBranch=main "$@"; }

# The stub gh: $GH_MERGED holds "<branch> <sha> <base>" lines, one merged pull request each. GH_FAIL=1 is a dead network.
mkdir -p "$WORK/bin"
cat > "$WORK/bin/gh" <<'GH'
#!/usr/bin/env bash
echo "$*" >> "$GH_LOG"
[ "${GH_FAIL:-0}" = 0 ] || { echo "error connecting to api.github.com" >&2; exit 1; }
jq -Rn '{data: {repository: {defaultBranchRef: {name: "main"}, b0: {nodes: [inputs | split(" ") | {headRefName: .[0], headRefOid: .[1], baseRefName: .[2]}]}}}}' "$GH_MERGED"
GH
printf '#!/bin/sh\nexit 1\n' > "$WORK/bin/sindri"
chmod +x "$WORK/bin/gh" "$WORK/bin/sindri"
export PATH="$WORK/bin:$PATH"

# Makes a new repo at $R with the ignore rules of this one that matter here.
new_repo() {
  R="$WORK/$1"; mkdir -p "$R/tests/Aw.X.Tests" "$R/skills/s"
  export GH_LOG="$WORK/$1.log" GH_MERGED="$WORK/$1.merged"; : > "$GH_LOG"; : > "$GH_MERGED"
  g -C "$R" init -q
  g -C "$R" remote add origin https://github.com/o/n.git
  printf '%s\n' node_modules/ dist/ coverage/ .playwright-mcp/ TestResults/ artifacts/ .claude/worktrees/ .env '*.db' > "$R/.gitignore"
  echo x > "$R/tests/Aw.X.Tests/x.cs"; echo x > "$R/skills/s/SKILL.md"
  g -C "$R" add -A; g -C "$R" commit -qm first
}
# Adds a worktree <name> with one commit; "merged" as the second argument lists its HEAD as a merged pull request.
tree() {
  T="$R/.claude/worktrees/$1"
  g -C "$R" worktree add -q -b "fix/$1" "$T"
  echo "$1" > "$T/$1.txt"; g -C "$T" add -A; g -C "$T" commit -qm "$1"
  [ "${2:-}" != merged ] || echo "fix/$1 $(git -C "$T" rev-parse HEAD) main" >> "$GH_MERGED"
}
run() { out="$(cd "$WORK" && bash "$SCRIPT" --root "$R" "$@" 2> "$GH_LOG.err")"; rc=$?; }
reason() { jq -r --arg p "$1" '.skipped[] | select(.path == $p) | .reason' <<< "$out"; }
removed() { jq -r '.removed[]' <<< "$out" | sed "s#^$R/##" | LC_ALL=C sort | tr '\n' ' '; }
there() { [ -e "$1" ] && echo yes || echo no; }

removes() { # --- what goes, and that a dry run removes nothing ---
  new_repo main
  mkdir -p "$R/judge/dist" "$R/scorer/node_modules" "$R/sindri/coverage" "$R/.playwright-mcp" "$R/skills/s/node_modules" "$R/skills/s/dist" "$R/tests/Aw.X.Tests/TestResults" "$R/artifacts"
  for f in judge/dist/a scorer/node_modules/a sindri/coverage/a .playwright-mcp/a skills/s/node_modules/a skills/s/dist/a tests/Aw.X.Tests/TestResults/keep.trx artifacts/a; do echo a > "$R/$f"; done
  head -c 200000 /dev/zero > "$R/tests/Aw.X.Tests/TestResults/old.diag"; touch_ago "$R/tests/Aw.X.Tests/TestResults/old.diag" "2 hours ago"
  echo a > "$R/tests/Aw.X.Tests/TestResults/new.diag"
  tree done merged; mkdir -p "$T/artifacts" "$T/.empty"; echo a > "$T/artifacts/a"
  tree open
  residue=".playwright-mcp judge scorer sindri skills/s/dist skills/s/node_modules "
  safe=".claude/worktrees/done tests/Aw.X.Tests/TestResults/old.diag "
  all=".claude/worktrees/done $residue""tests/Aw.X.Tests/TestResults/old.diag "

  before="$(cd "$R" && find . | LC_ALL=C sort)"
  run --json
  check "a bare run is a dry run and exits 0" "$rc $(jq -r .mode <<< "$out")" "0 dry-run"
  check "the JSON has exactly the four fields, with their types" "$(jq -c 'map_values(type)' <<< "$out")" '{"mode":"string","removed":"array","skipped":"array","reclaimedBytes":"number"}'
  check "a skipped entry is a path and a reason" "$(jq -c '[.skipped[] | keys] | unique' <<< "$out")" '[["path","reason"]]'
  check "it lists what --apply would remove" "$(removed)" "$all"
  check "it counts the bytes" "$(jq '.reclaimedBytes >= 200000' <<< "$out")" true
  check "a dry run removes nothing" "$(cd "$R" && find . | LC_ALL=C sort)" "$before"
  run --dry-run --json; check "--dry-run says the same" "$rc $(removed)" "0 $all"
  run --safe-only --json; check "--safe-only without --apply is a dry run without the residue" "$rc $(jq -r .mode <<< "$out") $(removed)" "0 dry-run $safe"
  run; check "the text output ends in a summary" "$rc $(tail -1 <<< "$out" | cut -d, -f1)" "0 would remove 8 path(s)"
  check "a worktree with no merged pull request is skipped, not blocked" "$(run --json; reason "$R/.claude/worktrees/open")" "no pull request of fix/open merged at this HEAD"
  check "a .diag file of the last hour is skipped" "$(run --json; reason "$R/tests/Aw.X.Tests/TestResults/new.diag")" "written in the last hour"
  check "every branch goes to GitHub in one call" "$(: > "$GH_LOG"; run; grep -c . "$GH_LOG")" 1

  run --apply --safe-only --json
  check "--apply --safe-only: mode, exit code, paths" "$rc $(jq -r .mode <<< "$out") $(removed)" "0 safe-only $safe"
  check "the merged worktree is gone, its branch stays" "$(there "$R/.claude/worktrees/done") $(git -C "$R" worktree list | grep -c done) $(git -C "$R" branch --list fix/done | tr -d ' ')" "no 0 fix/done"
  check "the residue is still there" "$(there "$R/judge")" yes
  run --apply --json
  check "--apply: mode, exit code, paths" "$rc $(jq -r .mode <<< "$out") $(removed)" "0 apply $residue"
  check "what is on no list stays" "$(there "$R/artifacts/a") $(there "$R/tests/Aw.X.Tests/TestResults/keep.trx") $(there "$R/tests/Aw.X.Tests/TestResults/new.diag") $(there "$R/.claude/worktrees/open") $(git -C "$R" status --porcelain)" "yes yes yes yes "
  run --apply --json; check "a second run finds nothing" "$rc $(removed)" "0 "
  out="$(cd "$R/.claude/worktrees/open" && bash "$SCRIPT" --root . --json)"
  check "a linked worktree as --root stands for the main checkout" "$(reason "$R/.claude/worktrees/open")" "in use by a process"
}

blocked_residue() { # --- blocked residue: exit 1, and the thing is still there ---
  new_repo residue
  mkdir -p "$WORK/outside/judge" "$R/scorer" "$R/sindri" "$R/skills/s/dist" "$R/tests/Aw.X.Tests/TestResults"
  echo keep > "$WORK/outside/judge/keep"; ln -s "$WORK/outside/judge" "$R/judge"
  echo new > "$R/scorer/work.ts"
  echo S=1 > "$R/sindri/.env"
  echo a > "$R/skills/s/dist/tracked.js"; g -C "$R" add -f skills/s/dist/tracked.js; g -C "$R" commit -qm dist
  echo keep > "$WORK/outside/keep.diag"; ln -s "$WORK/outside/keep.diag" "$R/tests/Aw.X.Tests/TestResults/link.diag"
  mkdir -p "$WORK/outside/results"; echo keep > "$WORK/outside/results/far.diag"; touch_ago "$WORK/outside/results/far.diag" "2 hours ago"
  mkdir -p "$R/tests/Aw.Y.Tests"; ln -s "$WORK/outside/results" "$R/tests/Aw.Y.Tests/TestResults"
  run --apply --json
  check "blocked targets exit 1 and nothing is removed" "$rc $(removed)" "1 "
  check "a symlink is blocked" "$(reason "$R/judge")" "a symlink, or not a folder of this checkout"
  check "a folder with an untracked file is blocked" "$(reason "$R/scorer")" "holds scorer/work.ts, which no build makes again"
  check "a folder with an ignored .env is blocked" "$(reason "$R/sindri")" "holds sindri/.env, which no build makes again"
  check "a folder with a tracked file is blocked" "$(reason "$R/skills/s/dist")" "git tracks skills/s/dist/tracked.js"
  check "a .diag symlink is blocked" "$(reason "$R/tests/Aw.X.Tests/TestResults/link.diag")" "a symlink, or not a file of this checkout"
  check "a .diag file reached through a symlinked folder is blocked" "$(reason "$R/tests/Aw.Y.Tests/TestResults/far.diag")" "a symlink, or not a file of this checkout"
  check "what the links point at is untouched" "$(cat "$WORK/outside/judge/keep" "$WORK/outside/keep.diag" "$WORK/outside/results/far.diag" | tr '\n' ' ')" "keep keep keep "
}

blocked_trees() { # --- merged worktrees that stay ---
  new_repo trees
  W="$R/.claude/worktrees"
  tree dirty merged; echo more >> "$T/dirty.txt"
  tree untracked merged; echo new > "$T/new.txt"; g -C "$T" config status.showUntrackedFiles no
  tree secret merged; echo S=1 > "$T/.env"
  tree stashed merged; echo more >> "$T/stashed.txt"; g -C "$T" stash -q
  tree linked merged; mv "$T" "$WORK/moved"; ln -s "$WORK/moved" "$T"
  run --apply --json
  check "merged worktrees with something to lose are blocked, exit 1" "$rc $(removed)" "1 "
  check "an uncommitted change" "$(reason "$W/dirty")" "merged, but holds dirty.txt"
  check "an untracked file, also with showUntrackedFiles=no" "$(reason "$W/untracked")" "merged, but holds new.txt"
  check "an ignored .env" "$(reason "$W/secret")" "merged, but holds .env"
  check "a stash of its branch" "$(reason "$W/stashed")" "merged, but fix/stashed has a stash"
  check "a worktree path that is a symlink" "$(reason "$W/linked")" "a symlink, or not a folder of this checkout"
  check "they are all still there" "$(ls "$W" | tr '\n' ' ')$(there "$WORK/moved/linked.txt")" "dirty linked secret stashed untracked yes"
}

skipped_trees() { # --- worktrees that are no target ---
  new_repo skipped
  W="$R/.claude/worktrees"
  tree locked merged; g -C "$R" worktree lock "$T"
  tree moved merged; echo more > "$T/more.txt"; g -C "$T" add -A; g -C "$T" commit -qm more
  tree stacked; echo "fix/stacked $(git -C "$T" rev-parse HEAD) fix/other" >> "$GH_MERGED"
  tree detached merged; g -C "$T" checkout -q --detach
  tree gone merged; mv "$T" "$WORK/gone"
  tree busy merged; (cd "$T" && exec sleep 300) & holder=$!; echo "$holder" > "$WORK/holder"
  g -C "$R" worktree add -q -b fix/far "$WORK/far"; echo "fix/far $(git -C "$WORK/far" rev-parse HEAD) main" >> "$GH_MERGED"
  run --apply --json
  check "worktrees that are no target are skipped, exit 0" "$rc $(removed)" "0 "
  check "a locked worktree" "$(reason "$W/locked")" "locked"
  check "a commit after the merge" "$(reason "$W/moved")" "no pull request of fix/moved merged at this HEAD"
  check "a pull request merged into another branch" "$(reason "$W/stacked")" "no pull request of fix/stacked merged at this HEAD"
  check "a detached worktree" "$(reason "$W/detached")" "on no branch"
  check "a worktree whose folder is missing" "$(reason "$W/gone")" "its folder is missing (git worktree prune clears the entry)"
  check "a worktree with a process in it" "$(reason "$W/busy")" "in use by a process"
  check "a worktree outside the checkout" "$(reason "$WORK/far") $(there "$WORK/far")" "outside the checkout yes"
  kill "$holder"; wait "$holder" 2> /dev/null; : > "$WORK/holder"
  run --apply --json; check "the same worktree goes when the process has ended" "$rc $(removed)" "0 .claude/worktrees/busy "
}

errors() { # --- exit 2: nothing is removed ---
  new_repo errors
  tree done merged; mkdir -p "$R/judge/dist"; echo a > "$R/judge/dist/a"
  GH_FAIL=1 run --apply --json
  check "no answer from GitHub exits 2 and removes nothing" "$rc [$out] $(there "$R/judge") $(there "$T")" "2 [] yes yes"
  check "it says why" "$(cat "$GH_LOG.err")" "workspace-clean: could not read the merged pull requests, so nothing was removed: error connecting to api.github.com"
  mkdir -p "$WORK/blind"; printf '#!/bin/sh\nexit 1\n' > "$WORK/blind/lsof"; cp "$WORK/blind/lsof" "$WORK/blind/ps"; chmod +x "$WORK/blind/lsof" "$WORK/blind/ps"
  PATH="$WORK/blind:$PATH" run --apply; check "no process list exits 2 and removes nothing" "$rc $(there "$R/judge") $(there "$T")" "2 yes yes"
  run --nope; check "an unknown argument is a usage error" "$rc" 2
  run --apply --dry-run; check "--apply with --dry-run is a usage error" "$rc" 2
  run --root; check "--root without a value is a usage error" "$rc" 2
  mkdir -p "$WORK/plain"; R="$WORK/plain"; run; check "a folder that is no checkout exits 2" "$rc" 2
}

groups="removes blocked_residue blocked_trees skipped_trees errors"
for group in $groups; do ( trap - EXIT; "$group"; exit "$fail" ) > "$WORK/$group.out" 2>&1 & echo "$!" > "$WORK/$group.pid"; done
for group in $groups; do wait "$(cat "$WORK/$group.pid")" || fail=1; cat "$WORK/$group.out"; done
exit "$fail"
