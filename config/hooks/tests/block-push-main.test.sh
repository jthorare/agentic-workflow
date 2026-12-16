#!/usr/bin/env bash
# Tests for config/hooks/block-push-main.sh (#3621). Run: bash config/hooks/tests/block-push-main.test.sh
# 1. Only a real `git push` command is judged: a heredoc body or quoted text that holds a push line is allowed.
# 2. A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# 3. A push is judged by the branch of the repo it runs in (#4873): `git -C <dir> push`, a `cd <dir>` earlier in the
#    command, the payload's `.cwd`, then the hook's own directory. git's options before `push` don't hide the push.
# Runs in a temp git repo; never touches $HOME.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/block-push-main.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$WORK/state"
REPO="$WORK/repo"; mkdir -p "$REPO"
git -C "$REPO" init -q -b feature
git -C "$REPO" config user.email t@t; git -C "$REPO" config user.name t
git -C "$REPO" commit -q --allow-empty -m init
git -C "$REPO" branch main

# run_hook <command> [branch]: sets rc, out (stdout), err (stderr).
run_hook() {
  git -C "$REPO" checkout -q "${2:-feature}"
  local payload; payload="$(jq -nc --arg c "$1" '{tool_name:"Bash",tool_input:{command:$c}}')"
  (cd "$REPO" && printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err")
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
allowed() { run_hook "$2" "${3:-feature}"; check "$1: allowed (exit 0)" "$rc" "0"; }
blocked() {
  run_hook "$2" "${3:-feature}"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: reason on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

# --- real pushes stay blocked, with the reason on stderr ---
blocked "push origin main" "git push origin main"
blocked "push -u origin master" "git push -u origin master"
blocked "push HEAD:main" "git push origin HEAD:main"
blocked "after cd and &&" "cd /tmp && git push origin main"
blocked "after a semicolon" "echo hi; git push origin master"
blocked "env assignment first" "FOO=1 git push origin main"
blocked "bare push on main" "git push" main
blocked "push origin on main, then more" "git push origin && echo done" main

# --- text that only mentions a push is not a push ---
allowed "heredoc body with a push line" $'cat > notes.md <<\'EOF\'\ngit push origin main\nEOF'
allowed "heredoc with a dash and a quoted tag" $'cat <<-"END"\n\tgit push -u origin main\n\tEND\necho done'
allowed "commit message in double quotes" 'git commit -m "docs: never git push origin main"'
allowed "commit message in single quotes" "git commit -m 'git push origin master is blocked'"
allowed "multi-line quoted message" $'git commit -m "first line\ngit push origin main\nlast line"'
allowed "echo of a push" "echo git push origin main"
allowed "gh pr create with --base main" 'git push -u origin feature && gh pr create --base main'
allowed "push of a branch, then a main checkout" "git push origin feature && git checkout main"

# --- real pushes that are fine ---
allowed "push main to a non-main refspec" "git push origin main:feature"
allowed "push a feature branch" "git push -u origin feature"
allowed "bare push on a feature branch" "git push" feature
allowed "a command that is not a push" "ls -la"

# --- #3679: a quoted target and a push that is not first in its piece stay blocked ---
blocked "quoted branch" 'git push origin "main"'
blocked "single-quoted refspec" "git push origin 'HEAD:main'"
blocked "timeout wrapper" "timeout 30 git push origin main"
blocked "timeout with an option and a duration" "timeout --preserve-status 30s git push origin main"
blocked "if / then" "if true; then git push origin main; fi"
blocked "while / do" "while true; do git push origin master; done"
blocked "nohup and a trailing &" "nohup git push origin main &"
blocked "brace group" "{ git push origin main; }"
blocked "subshell" "( git push origin main )"
blocked "subshell after a command" "echo hi; (git push origin main)"
blocked "command substitution" 'x=$(git push origin main)'
blocked "sudo with an option" "sudo -u bob git push origin main"
blocked "time" "time git push origin master"
blocked "env with an assignment" "env GIT_SSH=ssh git push origin main"
blocked "negated" "! git push origin main"
blocked "background then a push" "sleep 1 & git push origin main"
allowed "timeout wrapper, a feature branch" "timeout 30 git push origin feature"
allowed "nohup, a feature branch" "nohup git push origin feature &"
allowed "an echo inside then" 'if true; then echo "git push origin main"; fi'
allowed "separators inside quotes do not split" 'git commit -m "a; git push origin main" && ls'
allowed "a push option with a space in quotes" 'git push origin feature -o "ci.skip x"'
allowed "redirect 2>&1 on a feature push" "git push origin feature 2>&1"

# a real push after a heredoc is still judged
blocked "real push after a heredoc" $'cat <<EOF\nhello\nEOF\ngit push origin main'

# --- #4873: the branch comes from the repo the push runs in, not from the hook's own directory ---
# One repo, two trees: $MAIN_TREE is on main (the session's shared checkout), $WT is a worktree on a feature branch.
# Both paths hold the word "main", so a path can't be mistaken for a push target.
TREES="$WORK/main-trees"; mkdir -p "$TREES"
MAIN_TREE="$TREES/shared"; WT="$TREES/wt"
git init -q -b main "$MAIN_TREE"
git -C "$MAIN_TREE" config user.email t@t; git -C "$MAIN_TREE" config user.name t
git -C "$MAIN_TREE" commit -q --allow-empty -m init
git -C "$MAIN_TREE" worktree add -q -b feature-4873 "$WT"

# run_in <hook dir> <command> [payload cwd]: the hook runs in <hook dir>; sets rc, out, err.
run_in() {
  local payload
  if [ -n "${3:-}" ]; then
    payload="$(jq -nc --arg c "$2" --arg d "$3" '{tool_name:"Bash",cwd:$d,tool_input:{command:$c}}')"
  else
    payload="$(jq -nc --arg c "$2" '{tool_name:"Bash",tool_input:{command:$c}}')"
  fi
  (cd "$1" && printf '%s' "$payload" | bash "$HOOK" > "$WORK/out" 2> "$WORK/err")
  rc=$?; out="$(cat "$WORK/out")"; err="$(cat "$WORK/err")"
}
allowed_in() { run_in "$2" "$3" "${4:-}"; check "$1: allowed (exit 0)" "$rc" "0"; }
blocked_in() {
  run_in "$2" "$3" "${4:-}"
  check "$1: blocked (exit 2)" "$rc" "2"
  check "$1: reason on stderr" "$(printf '%s' "$err" | grep -c '^BLOCKED:')" "1"
  check "$1: nothing on stdout" "$out" ""
}

# The hook sits on main, the push runs in the feature worktree: allowed.
allowed_in "-C worktree, hook on main" "$MAIN_TREE" "git -C $WT push"
allowed_in "-C worktree with -u origin, hook on main" "$MAIN_TREE" "git -C $WT push -u origin"
allowed_in "cd worktree && push, hook on main" "$MAIN_TREE" "cd $WT && git push"
allowed_in "cd worktree; push origin, hook on main" "$MAIN_TREE" "cd $WT; git push origin"
allowed_in "payload cwd is the worktree, hook on main" "$MAIN_TREE" "git push" "$WT"
allowed_in "-C wins over a cd to main" "$MAIN_TREE" "cd $MAIN_TREE && git -C $WT push"
allowed_in "cd wins over a payload cwd on main" "$WT" "cd $WT && git push" "$MAIN_TREE"
allowed_in "relative -C after a cd" "$MAIN_TREE" "cd $TREES && git -C wt push"
allowed_in "relative -C against the payload cwd" "$MAIN_TREE" "git -C wt push" "$TREES"
allowed_in "a cd inside a subshell ends with it" "$WT" "(cd $MAIN_TREE && ls); git push"
allowed_in "-C a main tree, an explicit feature target" "$WT" "git -C $MAIN_TREE push origin feature-4873"
allowed_in "-C a directory that does not exist" "$MAIN_TREE" "git -C $TREES/none push"

# The hook sits in the feature worktree, the push runs on main: blocked.
blocked_in "-C main tree, hook on a feature branch" "$WT" "git -C $MAIN_TREE push"
blocked_in "-C main tree with -u origin" "$WT" "git -C $MAIN_TREE push -u origin"
blocked_in "cd main tree && push, hook on a feature branch" "$WT" "cd $MAIN_TREE && git push"
blocked_in "payload cwd is the main tree, hook on a feature branch" "$WT" "git push" "$MAIN_TREE"
blocked_in "-C wins over a cd to the worktree" "$WT" "cd $WT && git -C $MAIN_TREE push"
blocked_in "relative -C after a cd, main tree" "$WT" "cd $TREES && git -C shared push"
blocked_in "a cd inside a subshell holds for its push" "$WT" "(cd $MAIN_TREE && git push)"
blocked_in "no payload cwd, hook on main" "$MAIN_TREE" "git push"

# A cd target the hook cannot expand is unknown: the push is judged by the payload cwd or the hook dir, never let
# through on a literal path that does not exist.
blocked_in 'cd "$VAR" && push, hook on main' "$MAIN_TREE" 'cd "$CLAUDE_PROJECT_DIR" && git push'
blocked_in 'cd $(...) && push, hook on main' "$MAIN_TREE" 'cd $(git rev-parse --show-toplevel) && git push'
blocked_in 'R=dir; cd $R && push origin, hook on main' "$MAIN_TREE" "R=$MAIN_TREE; cd \$R && git push origin"
blocked_in 'cd backtick && push, hook on main' "$MAIN_TREE" 'cd `pwd` && git push'
blocked_in 'cd $VAR && push, payload cwd on main' "$WT" 'cd $X && git push' "$MAIN_TREE"
allowed_in 'cd $VAR && push, payload cwd on the worktree' "$MAIN_TREE" 'cd $X && git push' "$WT"
allowed_in 'cd $HOME expands (a non-git home), not judged by the payload cwd on main' "$MAIN_TREE" 'cd $HOME && git push' "$MAIN_TREE"

# git's own options before `push` don't hide a push to main.
blocked_in "-C worktree, explicit main" "$MAIN_TREE" "git -C $WT push origin main"
blocked_in "-C worktree, HEAD:main" "$WT" "git -C $WT push origin HEAD:main"
blocked_in "-c option, explicit main" "$WT" "git -c push.default=current push origin main"
blocked_in "--no-pager, explicit master" "$WT" "git --no-pager push origin master"
blocked_in "--git-dir with a value, explicit main" "$WT" "git --git-dir $MAIN_TREE/.git push origin main"
blocked_in "-c option, bare push on main" "$MAIN_TREE" "git -c push.default=current push"
allowed_in "-c option, bare push on a feature branch" "$WT" "git -c push.default=current push"
allowed_in "-C then a command that is not push" "$MAIN_TREE" "git -C $MAIN_TREE status"

[ "$fail" = 0 ] && echo "all passed" || exit 1
