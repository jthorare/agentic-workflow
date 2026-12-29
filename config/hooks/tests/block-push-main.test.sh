#!/usr/bin/env bash
# Tests for config/hooks/block-push-main.sh (#3621). Run: bash config/hooks/tests/block-push-main.test.sh
# 1. Only a real `git push` command is judged: a heredoc body or quoted text that holds a push line is allowed.
# 2. A block exits 2 with the reason on stderr (Claude Code shows only stderr on a deny) and nothing on stdout.
# 3. A push is judged by the branch of the repo it runs in (#4873): `git -C <dir> push`, a `cd <dir>` earlier in the
#    command, the payload's `.cwd`, then the hook's own directory. git's options before `push` don't hide the push.
# 4. Review nits of #5005 (#5016): `popd`, `cd`'s flags and a bare `cd`, `$HOME` with no path, `--git-dir`,
#    `--attr-source`, and what a variable the hook can't resolve does.
# 5. #5129: HEAD and bare pushes, refspec destinations, bash -c / eval, a backslash in a word, redirects, an && at a
#    line end, wrappers. Not covered (contrived, listed in the PR): a CDPATH-resolved cd, a symlink made in the same command.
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

# --- #5016: review nits of #5005 ---
# popd goes back to the directory before its pushd. popd with no pushd, `popd -n` and `popd +N` keep the current dir.
blocked_in "pushd worktree, push, popd, push, hook on main" "$MAIN_TREE" "pushd $WT && git push && popd && git push"
allowed_in "pushd main tree, popd, push, hook on a feature branch" "$WT" "pushd $MAIN_TREE && popd && git push"
allowed_in "cd worktree, pushd main tree, popd, push" "$MAIN_TREE" "cd $WT && pushd $MAIN_TREE && popd && git push"
blocked_in "cd main tree, pushd worktree, popd, push" "$WT" "cd $MAIN_TREE; pushd $WT; popd; git push"
# Review round 2 of #5084: a subshell's pushd must not change the outer stack. This row turns allowed when the
# restore at `)` is dropped.
mkdir -p "$MAIN_TREE/sub" "$WT/sub"
blocked_in "a pushd inside a subshell leaves the outer stack, popd after" "$WT" "cd $MAIN_TREE; pushd sub; (pushd $WT); popd; git push"
blocked_in "a subshell's popd and pushd leave the outer stack" "$WT" "cd $MAIN_TREE && pushd sub && (popd && cd $WT && pushd sub); popd; git push"
allowed_in "popd with no pushd keeps the dir (the shell stays), hook on main" "$MAIN_TREE" "cd $WT; popd; git push"
# Review of #5084: a popd that does not go back keeps the current dir, so a push from the main tree is still judged there.
blocked_in "cd main tree, popd with no pushd, push, hook on a feature branch" "$WT" "cd $MAIN_TREE; popd; git push"
blocked_in "pushd main tree, popd -n keeps the dir, push" "$WT" "pushd $MAIN_TREE; popd -n; git push"
blocked_in "pushd x, pushd main tree, popd +1 keeps the dir, push" "$WT" "pushd $WT; pushd $MAIN_TREE; popd +1; git push"
blocked_in "a bare pushd forgets the directory, hook on main" "$MAIN_TREE" "pushd $WT && pushd && git push"
# Review round 2 of #5084: the stack ops the shell runs exactly. `dirs -c` empties the stack, `cd ''` does not move,
# a bare pushd swaps the top two (and fails on an empty stack), `pushd -n` adds a dir under the top.
blocked_in "dirs -c empties the stack, so popd stays in the main tree" "$WT" "pushd $MAIN_TREE; dirs -c; popd; git push"
blocked_in "cd '' does not move" "$WT" "cd $MAIN_TREE; cd ''; git push"
blocked_in 'cd "" does not move' "$WT" "cd $MAIN_TREE; cd \"\"; git push"
blocked_in "a bare pushd on an empty stack stays" "$WT" "cd $MAIN_TREE; pushd; git push"
blocked_in "a bare pushd swaps back to the main tree" "$WT" "cd $MAIN_TREE; pushd /tmp; pushd; git push"
blocked_in "pushd -n puts the main tree under the top, popd goes there" "$WT" "pushd -n $MAIN_TREE; popd; git push"
allowed_in "pushd -n does not move, hook on main" "$MAIN_TREE" "cd $WT; pushd -n $MAIN_TREE; git push"
allowed_in "dirs -c keeps the dir, hook on main" "$MAIN_TREE" "pushd $WT; dirs -c; git push"
# When the hook can't place the dir (popd -N, pushd +N or -N, cd -, a popd after a stack it lost), it blocks if any
# dir the command named, or the payload cwd, is on main. Fail closed: a rare false block is fine.
blocked_in "popd -1 goes back to the main tree" "$MAIN_TREE" "pushd $WT; popd -1; git push"
blocked_in "pushd +1 rotates onto the main tree" "$WT" "pushd $MAIN_TREE; pushd $WT; pushd +1; git push"
blocked_in "cd - goes back to the main tree" "$WT" "cd $MAIN_TREE; cd $WT; cd -; git push"
blocked_in "a popd after popd -n is unknown, main tree named" "$WT" "pushd $MAIN_TREE; pushd $WT; popd -n; popd; git push"
blocked_in "an unknown dir with the payload cwd on main" "$WT" "cd $WT; cd -; git push" "$MAIN_TREE"
allowed_in "an absolute cd after an unknown dir places it again" "$MAIN_TREE" "cd $MAIN_TREE; cd -; cd $WT; git push"
allowed_in "an unknown dir that named only the worktree" "$WT" "cd $WT; cd -; git push"
# Review round 3 of #5084: a relative cd on a lost dir is read against every candidate. A cd is trusted only when it
# surely runs in this shell on a dir that exists: a missing dir, a cd in a pipe or in the background, and a cd after
# `&&` or `||` that a later command may run without lose the dir.
blocked_in "a relative cd on a lost dir is read against every candidate" "$WT" "cd $TREES; cd /tmp; cd -; cd shared; git push"
blocked_in "a cd to a missing dir leaves the shell on main" "$MAIN_TREE" "cd $TREES/none; git push"
blocked_in "a cd in a pipe does not move the shell" "$MAIN_TREE" "cd $WT | cat; git push"
blocked_in "a cd in the background does not move the shell" "$MAIN_TREE" "cd $WT & git push"
blocked_in "a cd after && may not run" "$MAIN_TREE" "false && cd $WT; git push"
blocked_in "a cd after || may not run" "$MAIN_TREE" "true || cd $WT; git push"
allowed_in "a chain of && cds that ends in the push, hook on main" "$MAIN_TREE" "cd $MAIN_TREE && cd $WT && git push"
allowed_in "a cd after a piped cd still places the dir, hook on main" "$MAIN_TREE" "cd $WT | cat; cd $WT; git push"
blocked_in "a bare pushd on a lost stack loses the dir" "$MAIN_TREE" "pushd $WT; pushd /tmp; popd -n; pushd; git push"
blocked_in "a lost dir is also judged in the payload cwd" "$WT" "pushd /tmp; pushd $WT; pushd +2; git push" "$MAIN_TREE"
# Review round 4 of #5084: a cd that only `&&` chains to the push needs no existence check (the dir may be made by the
# command itself), and a backslash-newline joins two lines into one command.
git -C "$MAIN_TREE" branch -q feature-new
allowed_in "the first push from a new worktree, hook on main" "$MAIN_TREE" "git worktree add $TREES/new feature-new && cd $TREES/new && git push -u origin"
allowed_in "mkdir, then cd into it, then push, hook on main" "$MAIN_TREE" "mkdir -p $WT/made && cd $WT/made && git push"
blocked_in "a backslash-newline joins the cd to its push" "$WT" "cd $MAIN_TREE \\"$'\n'"&& git push"
# Review round 5 of #5084: a chained cd to a missing dir holds only while `&&` chains it, and a backslash-newline in a
# quoted heredoc body is not a join.
blocked_in "a chained cd to a missing dir, then a push after ;" "$MAIN_TREE" "cd $TREES/none && git status; git push"
blocked_in "a backslash at the end of a heredoc line does not join" "$WT" "cat <<'EOF'"$'\n''line\'$'\n''EOF'$'\n''git push origin main'

# cd's flags are skipped and the directory after them is read; a bare cd goes to $HOME.
blocked_in "cd -- main tree" "$WT" "cd -- $MAIN_TREE && git push"
blocked_in "cd -P main tree" "$WT" "cd -P $MAIN_TREE && git push"
blocked_in "cd -L main tree" "$WT" "cd -L $MAIN_TREE && git push"
blocked_in "cd -P -- main tree" "$WT" "cd -P -- $MAIN_TREE && git push origin"
allowed_in "cd -- worktree, hook on main" "$MAIN_TREE" "cd -- $WT && git push"
allowed_in "cd -P worktree, hook on main" "$MAIN_TREE" "cd -P $WT && git push"
allowed_in "cd -L worktree, hook on main" "$MAIN_TREE" "cd -L $WT && git push"
allowed_in "bare cd goes to a non-git home, hook on main" "$MAIN_TREE" "cd && git push"
HOME="$MAIN_TREE" blocked_in "bare cd goes to a home on main" "$WT" "cd && git push"
HOME="$MAIN_TREE" blocked_in "bare cd after a cd to the worktree" "$WT" "cd $WT && cd && git push"

# $HOME, ${HOME} and ~ with no path behind them are expanded like the ones with a path.
HOME="$MAIN_TREE" blocked_in 'cd $HOME, a home on main' "$WT" 'cd $HOME && git push'
HOME="$MAIN_TREE" blocked_in 'cd ${HOME}, a home on main' "$WT" 'cd ${HOME} && git push'
HOME="$MAIN_TREE" blocked_in 'cd "$HOME", a home on main' "$WT" 'cd "$HOME" && git push origin'
HOME="$MAIN_TREE" blocked_in 'cd ~, a home on main' "$WT" 'cd ~ && git push'
HOME="$MAIN_TREE" blocked_in 'git -C $HOME push, a home on main' "$WT" 'git -C $HOME push'
HOME="$TREES" blocked_in 'cd $HOME/<main tree>' "$WT" 'cd $HOME/shared && git push'
HOME="$WT" allowed_in 'cd $HOME, a home on a feature branch, hook on main' "$MAIN_TREE" 'cd $HOME && git push'

# --git-dir: the branch is the one of that git dir, not of the directory the command runs in.
blocked_in "--git-dir of the main tree, bare push" "$WT" "git --git-dir $MAIN_TREE/.git push"
blocked_in "--git-dir= of the main tree, bare push" "$WT" "git --git-dir=$MAIN_TREE/.git push -u origin"
blocked_in "relative --git-dir after -C" "$WT" "git -C $MAIN_TREE --git-dir .git push"
blocked_in "relative --git-dir after a cd" "$WT" "cd $MAIN_TREE && git --git-dir=.git push"
allowed_in "--git-dir of the worktree, hook on main" "$MAIN_TREE" "git --git-dir $WT/.git push"
allowed_in "--git-dir= of the worktree's own git dir, hook on main" "$MAIN_TREE" "git --git-dir=$MAIN_TREE/.git/worktrees/wt push"
allowed_in "--git-dir that does not exist" "$MAIN_TREE" "git --git-dir $TREES/none/.git push"
blocked_in '--git-dir $VAR is unknown, hook on main' "$MAIN_TREE" 'git --git-dir $X/.git push'
allowed_in '--git-dir $VAR is unknown, hook on a feature branch' "$WT" 'git --git-dir=$X/.git push'

# --attr-source takes a value: the word after it is not the subcommand.
blocked_in "--attr-source, bare push on main" "$MAIN_TREE" "git --attr-source $WT push"
blocked_in "--attr-source, explicit main" "$WT" "git --attr-source HEAD push origin main"
allowed_in "--attr-source, bare push on a feature branch" "$WT" "git --attr-source HEAD push"

# A variable the hook can't resolve (anything but $HOME). The rule, pinned in both directions:
#   cd / pushd $VAR: the target is forgotten and the push is judged by the payload cwd, then the hook dir.
#   git -C $VAR:     the text is not a directory, so there is no branch and the bare push is allowed (fail open).
blocked_in 'cd $VAR && push, hook on main, no payload cwd' "$MAIN_TREE" 'cd $X && git push'
allowed_in 'cd $VAR && push, hook on a feature branch, no payload cwd' "$WT" 'cd $X && git push'
blocked_in 'cd ${VAR}/sub && push, hook on main' "$MAIN_TREE" 'cd ${X}/sub && git push'
blocked_in 'cd $HOME/$VAR && push, hook on main' "$MAIN_TREE" 'cd $HOME/$X && git push'
blocked_in 'cd -- $VAR && push, hook on main' "$MAIN_TREE" 'cd -- $X && git push'
blocked_in 'cd worktree, then cd $VAR: the worktree is forgotten' "$MAIN_TREE" "cd $WT && cd \$X && git push"
blocked_in 'pushd $VAR && push, hook on main' "$MAIN_TREE" 'pushd $X && git push'
allowed_in 'pushd $VAR && push, hook on a feature branch' "$WT" 'pushd $X && git push'
allowed_in 'git -C $VAR push fails open, hook on main' "$MAIN_TREE" 'git -C $X push'

# A comment is not code (round 6 of #5084): an unquoted # at the start of a word ends the line; a # inside a word does not.
blocked_in "a comment with an apostrophe, then a push on the next line" "$MAIN_TREE" "# don't forget the tests"$'\n''git push origin main'
blocked_in "a comment ending in a backslash, then a bare push" "$MAIN_TREE" '# note \'$'\n''git push'
blocked_in "a # inside a word is not a comment" "$WT" 'echo a#b; git push origin main'
allowed_in "a comment naming main after a feature push" "$WT" 'git push origin feat # never to main'

# --- #5129: bypasses found in the reviews of #5084 (each exited 0 on a push of main) ---
# 1. HEAD and a missing refspec mean the branch of the dir the push runs in.
blocked_in "push -u origin HEAD on main" "$MAIN_TREE" "git push -u origin HEAD"
blocked_in "push origin HEAD on main" "$MAIN_TREE" "git push origin HEAD"
blocked_in "push -u origin HEAD in -C main tree" "$WT" "git -C $MAIN_TREE push -u origin HEAD"
allowed_in "push -u origin HEAD on a feature branch" "$WT" "git push -u origin HEAD"
allowed_in "push -u origin HEAD in -C worktree, hook on main" "$MAIN_TREE" "git -C $WT push -u origin HEAD"
# 2. The destination of each refspec is judged: the part after `:`, or the whole word.
blocked_in "main:main" "$WT" "git push origin main:main"
blocked_in "main main:x" "$WT" "git push origin main main:x"
# The next 4 rows already passed on main's hook before #5129's fix: regression rows, not proof of the fix.
blocked_in "x:main after a feature refspec" "$WT" "git push origin feature:other feature:main"
blocked_in "+HEAD:main (forced)" "$WT" "git push origin +HEAD:main"
blocked_in "HEAD:refs/heads/main" "$WT" "git push origin HEAD:refs/heads/main"
allowed_in "main:feature" "$WT" "git push origin main:feature"
allowed_in "main:x main:y" "$WT" "git push origin main:x main:y"
# 3. A shell started with -c, and eval, run the text after them.
blocked_in "bash -c" "$WT" "bash -c 'git push origin main'"
blocked_in "sh -c" "$WT" 'sh -c "git push origin main"'
blocked_in "zsh -lc" "$WT" "zsh -lc 'git push origin main'"
blocked_in "eval" "$WT" "eval git push origin main"
blocked_in "bash -c bare push on main" "$MAIN_TREE" "bash -c 'git push'"
allowed_in "bash -c feature push" "$WT" "bash -c 'git push origin feature'"
allowed_in "eval feature push" "$WT" "eval git push origin feature"
# 4. A backslash outside quotes is dropped and the next character kept.
blocked_in "ma\\in" "$WT" 'git push origin HEAD:ma\in'
blocked_in "m\\ain" "$WT" 'git push origin m\ain'
# 5. A redirect does not hide a bare push.
blocked_in "redirect to /dev/null" "$MAIN_TREE" "git push >/dev/null 2>&1"
blocked_in "redirect to a file" "$MAIN_TREE" "git push > out.txt"
blocked_in "&> redirect" "$MAIN_TREE" "git push &> out.txt"
blocked_in ">> redirect after origin" "$MAIN_TREE" "git push origin >> out.txt"
allowed_in "redirect, feature branch" "$WT" "git push >/dev/null 2>&1"
# 6. An && or || or | at a line end carries to the next line.
blocked_in "&& at a line end before cd" "$MAIN_TREE" "false &&"$'\n'"cd $WT"$'\n'"git push"
# Regression row too (passed before the fix).
blocked_in "|| at a line end before cd" "$MAIN_TREE" "false ||"$'\n'"cd $WT"$'\n'"git push"
allowed_in "&& at a line end, cd holds" "$MAIN_TREE" "true &&"$'\n'"cd $WT &&"$'\n'"git push"
# 7. Wrappers and a path to git; a push option on main.
blocked_in "nice" "$MAIN_TREE" "nice git push"
blocked_in "nice -n 5" "$MAIN_TREE" "nice -n 5 git push origin main"
blocked_in "stdbuf -oL" "$MAIN_TREE" "stdbuf -oL git push"
blocked_in "xargs" "$WT" "xargs git push origin main"
blocked_in "/usr/bin/git" "$WT" "/usr/bin/git push origin main"
blocked_in "bare push -o ci.skip on main" "$MAIN_TREE" "git push -o ci.skip"
blocked_in "bare push --push-option X on main" "$MAIN_TREE" "git push --push-option ci.skip"
allowed_in "nice, feature branch" "$WT" "nice git push"
allowed_in "bare push -o ci.skip on a feature branch" "$WT" "git push -o ci.skip"

# --- #5171: review nits of #5168 ---
# --repo's value is skipped, never read as the remote: git's first positional word is the remote and overrides --repo,
# so `git push --repo=fork origin` on main pushes main to origin (review of #5182). The next word stays the remote.
blocked_in "--repo origin feature, session on main (feature is the remote: a bare push)" "$MAIN_TREE" "git push --repo origin feature"
blocked_in "--repo=origin feature, session on main (feature is the remote: a bare push)" "$MAIN_TREE" "git push --repo=origin feature"
blocked_in "--repo=fork origin, session on main (origin overrides --repo)" "$MAIN_TREE" "git push --repo=fork origin"
blocked_in "--repo origin main" "$WT" "git push --repo origin main"
blocked_in "--repo origin, bare push on main" "$MAIN_TREE" "git push --repo origin"
# A push option's value is skipped with it; a leading + and a remote word of main are read.
blocked_in "-o ci.skip origin, bare push on main" "$MAIN_TREE" "git push -o ci.skip origin"
blocked_in "+main (forced)" "$WT" "git push origin +main"
blocked_in "remote word main" "$WT" "git push main"
# An empty quoted word is a word: a bare push on a feature branch, and an empty remote before main.
allowed_in 'push "" on a feature branch' "$WT" 'git push ""'
blocked_in "push '' main" "$WT" "git push '' main"
# Tags don't move main: --tags alone is allowed on main. A branch refspec or a bare --follow-tags (it also pushes the branch) stays blocked.
allowed_in "--tags on main" "$MAIN_TREE" "git push --tags"
allowed_in "origin --tags on main" "$MAIN_TREE" "git push origin --tags"
blocked_in "--follow-tags with no refspec on main" "$MAIN_TREE" "git push --follow-tags"
blocked_in "--tags origin main" "$WT" "git push --tags origin main"
blocked_in "--tags origin HEAD on main" "$MAIN_TREE" "git push --tags origin HEAD"
# A later flag can take the tags-only allow back: --no-tags undoes --tags, and --all, --branches and --mirror push branches too (review of #5182).
blocked_in "--tags --no-tags on main (a bare push)" "$MAIN_TREE" "git push --tags --no-tags"
blocked_in "--tags --no-tag origin on main" "$MAIN_TREE" "git push --tags --no-tag origin"
blocked_in "--tags --all on main" "$MAIN_TREE" "git push --tags --all"
blocked_in "--branches --tags on main" "$MAIN_TREE" "git push --branches --tags"
blocked_in "--mirror --tags on main" "$MAIN_TREE" "git push --mirror --tags origin"

# --- #5183: refspec and option forms that pushed main past the hook ---
# 1. git reads a short destination `heads/main` as refs/heads/main.
blocked_in "HEAD:heads/main" "$WT" "git push origin HEAD:heads/main"
blocked_in "@:heads/main" "$WT" "git push origin @:heads/main"
blocked_in "sha:heads/main" "$WT" "git push origin abc1234:heads/main"
blocked_in "+HEAD:heads/master (forced)" "$WT" "git push origin +HEAD:heads/master"
blocked_in "HEAD:refs/heads/main still" "$WT" "git push origin HEAD:refs/heads/main"
allowed_in "HEAD:heads/feature" "$WT" "git push origin HEAD:heads/feature"
# 2. A destination glob can match main: fail closed.
blocked_in "glob refspec, quoted" "$WT" "git push origin 'refs/heads/*:refs/heads/*'"
blocked_in "glob refspec, unquoted" "$WT" "git push origin refs/heads/*:refs/heads/*"
blocked_in "glob refspec, forced" "$WT" "git push origin +refs/heads/*:refs/heads/*"
blocked_in "glob refspec, with --tags" "$WT" "git push --tags origin 'refs/heads/*:refs/heads/*'"
blocked_in "glob source only (m*)" "$MAIN_TREE" "git push origin 'refs/heads/m*'"
blocked_in "glob destination m*" "$WT" "git push origin 'refs/heads/*:refs/heads/m*'"
allowed_in "tags glob" "$WT" "git push origin 'refs/tags/*:refs/tags/*'"
# 3. The matching refspec pushes every branch with a same-named remote branch.
blocked_in "matching refspec ':'" "$WT" "git push origin :"
blocked_in "matching refspec '+:'" "$WT" "git push origin +:"
blocked_in "matching refspec after -u" "$WT" "git push -u origin :"
# 4. --all, --branches and --mirror push every branch, from any dir.
blocked_in "--all from a feature worktree" "$WT" "git push --all origin"
blocked_in "--branches from a feature worktree" "$WT" "git push --branches origin"
blocked_in "--mirror from a feature worktree" "$WT" "git push --mirror origin"
blocked_in "--all after the remote" "$WT" "git push origin --all"
blocked_in "--all prefix --al" "$WT" "git push --al origin"
blocked_in "--branches prefix --bra" "$WT" "git push --bra origin"
blocked_in "--mirror prefix --mirr" "$WT" "git push --mirr origin"
# 5. git accepts an unambiguous option prefix, so only the exact flags of a tags-only push keep the allow.
blocked_in "--rep --tags origin on main" "$MAIN_TREE" "git push --rep --tags origin"
blocked_in "--tags --no-ta on main" "$MAIN_TREE" "git push --tags --no-ta"
blocked_in "--tags --no-tag on main" "$MAIN_TREE" "git push --tags --no-tag"
blocked_in "--tags -u on main" "$MAIN_TREE" "git push --tags -u"
blocked_in "--tags --follow-tags on main" "$MAIN_TREE" "git push --tags --follow-tags"
blocked_in "-qo --tags on main (-qo takes --tags as its value, so no tags-only push is left)" "$MAIN_TREE" "git push -qo --tags"
# Here -qo takes `x`, so --tags stays a tags flag and only odd=1 (an unlisted dash word) blocks the push.
blocked_in "--tags -qo x origin on main (odd=1: -qo is not a tags-only flag)" "$MAIN_TREE" "git push --tags -qo x origin"
blocked_in "--tags --force on main" "$MAIN_TREE" "git push --tags --force"
allowed_in "--tags -q on main" "$MAIN_TREE" "git push --tags -q"
allowed_in "--tags --quiet on main" "$MAIN_TREE" "git push --tags --quiet"
allowed_in "-v --tags on main" "$MAIN_TREE" "git push -v --tags"
allowed_in "--tags --dry-run on main" "$MAIN_TREE" "git push --tags --dry-run"
allowed_in "--tags -n origin on main" "$MAIN_TREE" "git push --tags -n origin"
allowed_in "--tags --porcelain on main" "$MAIN_TREE" "git push --tags --porcelain"
# Flags that take no value and change nothing but tags keep the tags-only allow (#5192).
allowed_in "--tags --no-verify origin on main" "$MAIN_TREE" "git push --tags --no-verify origin"
allowed_in "--tags --verify on main" "$MAIN_TREE" "git push --tags --verify"
allowed_in "--tags --atomic on main" "$MAIN_TREE" "git push --tags --atomic"
allowed_in "--tags --no-atomic on main" "$MAIN_TREE" "git push --tags --no-atomic"
allowed_in "--tags --force-with-lease on main" "$MAIN_TREE" "git push --tags --force-with-lease"
allowed_in "--tags --no-force-with-lease on main" "$MAIN_TREE" "git push --tags --no-force-with-lease"
allowed_in "--tags --force-if-includes on main" "$MAIN_TREE" "git push --tags --force-if-includes"
allowed_in "--tags --thin on main" "$MAIN_TREE" "git push --tags --thin"
allowed_in "--tags --no-thin on main" "$MAIN_TREE" "git push --tags --no-thin"
allowed_in "--tags --progress on main" "$MAIN_TREE" "git push --tags --progress"
allowed_in "--tags --no-progress on main" "$MAIN_TREE" "git push --tags --no-progress"
allowed_in "--tags --ipv4 on main" "$MAIN_TREE" "git push --tags --ipv4"
allowed_in "--tags --ipv6 on main" "$MAIN_TREE" "git push --tags --ipv6"
allowed_in "--tags -4 on main" "$MAIN_TREE" "git push --tags -4"
allowed_in "--tags -6 on main" "$MAIN_TREE" "git push --tags -6"
allowed_in "-4 --tags origin on main" "$MAIN_TREE" "git push -4 --tags origin"
# Only whole flags are listed, so a bundle of them loses the allow (#5285).
blocked_in "--tags -q4 on main (a bundle loses the tags-only allow)" "$MAIN_TREE" "git push --tags -q4"
blocked_in "--tags -46 on main (a bundle loses the tags-only allow)" "$MAIN_TREE" "git push --tags -46"
# A flag with a value, or one that pushes branches, still takes the allow back.
blocked_in "--tags --force-with-lease=main on main" "$MAIN_TREE" "git push --tags --force-with-lease=main"
blocked_in "--tags --prune on main" "$MAIN_TREE" "git push --tags --prune"
# `--a` is ambiguous in git (--all, --atomic), so it is no --all: a feature push with it stays allowed. Pins the `-ge 2` prefix length.
allowed_in "--a origin feature (one letter is not --all)" "$WT" "git push --a origin feature"

# A long option that takes its value as the next word: the value is never the remote. Each row ends in a remote and has no
# --tags, so only the value skip decides it (review of #5185).
blocked_in "-o ci.skip origin (value skip)" "$MAIN_TREE" "git push -o ci.skip origin"
blocked_in "--push-option ci.skip origin (value skip)" "$MAIN_TREE" "git push --push-option ci.skip origin"
blocked_in "--push-o ci.skip origin (prefix)" "$MAIN_TREE" "git push --push-o ci.skip origin"
blocked_in "--pu x origin (two-letter prefix)" "$MAIN_TREE" "git push --pu x origin"
blocked_in "--receive-pack git-receive-pack origin (value skip)" "$MAIN_TREE" "git push --receive-pack git-receive-pack origin"
blocked_in "--exec git-receive-pack origin (value skip)" "$MAIN_TREE" "git push --exec git-receive-pack origin"
blocked_in "--ex git-receive-pack origin (two-letter prefix)" "$MAIN_TREE" "git push --ex git-receive-pack origin"
blocked_in "--e git-receive-pack origin (one-letter prefix of --exec)" "$MAIN_TREE" "git push --e git-receive-pack origin"
blocked_in "origin -- main from a feature tree (a bare -- is no --exec prefix)" "$WT" "git push origin -- main"
allowed_in "origin -- feature on a main checkout (a bare -- skips no word)" "$MAIN_TREE" "git push origin -- feature"
blocked_in "--exe git-receive-pack origin (prefix)" "$MAIN_TREE" "git push --exe git-receive-pack origin"
allowed_in "--exec=git-receive-pack origin feature (= form takes no next word)" "$WT" "git push --exec=git-receive-pack origin feature"
# On a main checkout the push is allowed only when `origin` is read as the remote and `feature` as the refspec: a
# `--*=*` arm that skipped the next word would drop `origin` and leave a bare push (blocked).
allowed_in "--exec=git-receive-pack origin feature on main (= form takes no next word)" "$MAIN_TREE" "git push --exec=git-receive-pack origin feature"
allowed_in "--e=x origin feature on main (= form, one-letter prefix)" "$MAIN_TREE" "git push --e=x origin feature"
# After `--` every word is a positional: the remote, then refspecs, even one that starts with `-`. git itself reads
# `git push origin -- -x:y` that way (src refspec -x), while `git push origin -x:y` is "unknown switch".
blocked_in "origin -- -weird:main from a feature tree (refspec after --)" "$WT" "git push origin -- -weird:main"
blocked_in "-- origin -weird:main from a feature tree (refspec after --)" "$WT" "git push -- origin -weird:main"
# On a main checkout this is allowed only when `-weird:feature` is read as a refspec: without the `--` arm the word is
# dropped as an option and a bare `git push origin` is left (blocked). In a feature tree the row passes either way (#5220).
allowed_in "origin -- -weird:feature on a main checkout (refspec after --)" "$MAIN_TREE" "git push origin -- -weird:feature"
allowed_in "-- origin -weird:feature on a main checkout" "$MAIN_TREE" "git push -- origin -weird:feature"
# The value skip runs before the `--` check: `-o` takes `--` as its value, as git does, so `origin` is the remote and
# `feature` the refspec. With the checks in the other order `origin` is skipped and a bare `git push feature` is left (#5220).
allowed_in "-o -- origin feature on main (-- is -o's value)" "$MAIN_TREE" "git push -o -- origin feature"
# `--` is no dash word that takes the tags-only allow back: git pushes only tags here (blocked before #5217).
allowed_in "--tags -- origin on main (tags only)" "$MAIN_TREE" "git push --tags -- origin"
# An option-looking word after `--` is a positional too, as git reads it: `-o` and `main` are refspecs (blocked), and
# `--mirror` is a refspec, not the flag that pushes every branch (review round 2 of #5217).
blocked_in "origin -- -o main from a feature tree" "$WT" "git push origin -- -o main"
allowed_in "origin -- --mirror from a feature tree (a refspec after --)" "$WT" "git push origin -- --mirror"
blocked_in "--rep fork origin (value skip)" "$MAIN_TREE" "git push --rep fork origin"
blocked_in "--repo fork origin (value skip)" "$MAIN_TREE" "git push --repo fork origin"
blocked_in "--recurse-submodules on-demand origin (value skip)" "$MAIN_TREE" "git push --recurse-submodules on-demand origin"

# A bundled short flag that ends in `o` takes the next word; an attached value (`-ofoo`) takes none (review of #5185).
blocked_in "-qo ci.skip origin (bundled o takes the next word)" "$MAIN_TREE" "git push -qo ci.skip origin"
blocked_in "-ofoo origin HEAD:main (attached value, no next word)" "$WT" "git push -ofoo origin HEAD:main"

# Text that is not ASCII, in a UTF-8 locale: the macOS awk met half a character and stopped, so the hook denied the call
# with an awk error instead of judging it.
if locale -a 2>/dev/null | grep -Ei '^en_US\.utf-?8$' >/dev/null; then # no -q: it would end the pipe early under pipefail
  A=$'\xe2\x86\x92'
  SAVED_LC_ALL="${LC_ALL-}"; export LC_ALL=en_US.UTF-8
  allowed "UTF-8 locale: quoted arrow" "echo \"a $A b\""
  allowed "UTF-8 locale: single-quoted arrow" "echo 'a $A b'"
  allowed "UTF-8 locale: a mention of a push beside an arrow" "echo \"$A git push origin main\""
  allowed "UTF-8 locale: feature push with a non-ASCII message" "git commit -m \"a $A b\" && git push origin feature"
  blocked "UTF-8 locale: push to main after a quoted arrow" "git commit -m \"a $A b\" && git push origin main"
  blocked "UTF-8 locale: push to main with an arrow in quotes" "git push -o \"$A\" origin main"
  if [ -n "$SAVED_LC_ALL" ]; then export LC_ALL="$SAVED_LC_ALL"; else unset LC_ALL; fi
else
  echo "ok - UTF-8 locale rows skipped: en_US.UTF-8 is not installed"
fi


# `<<<` is a here-string, not a heredoc: the lines after it are commands.
blocked "here-string, then a push to main" $'cat <<< EOF\ngit push origin main'
blocked "here-string with no space" $'cat <<<EOF\nbody\ngit push origin main'
blocked "here-string with a quoted word" $'cat <<<"EOF"\ngit push origin main'
blocked "here-string, then a bare push on main" $'cat <<< EOF\ngit push' main
allowed "here-string that only holds a push" "cat <<< 'git push origin main'"

# `<<` inside `$(( ))` and `(( ))` is a shift, not a heredoc: the lines after it are commands.
blocked "shift in \$(( )), then a push to main" $'echo $((1<<n))\ngit push origin main'
blocked "shift in (( )), then a push to main" $'(( x = 1 << n ))\ngit push origin main'
blocked "shift-assign in (( ))" $'(( x <<= n ))\ngit push origin main'
blocked "shift in nested parentheses" $'echo $(( ((1 + 2)) << (n + (m<<k)) ))\ngit push origin main'
blocked "arithmetic over lines" $'echo $((1 +\n(2\n<<n)\n))\ngit push origin main'
blocked "quotes beside a shift" $'echo $(( "1" << n ))\ngit push origin main'
blocked "shift in a for (( ))" $'for ((i=0; i<(1<<n); i++)); do :; done\ngit push origin main'
blocked "shift, then a bare push on main" $'echo $((1<<n))\ngit push' main
blocked "shift, then a heredoc with a quote in its body" $'echo $((1<<n))\ncat <<EOF\ndon\'t\nEOF\ngit push origin main'
blocked "heredoc in \$( ) in arithmetic, then a shift and a push" $'x=$(( $(cat <<EOF\n1\nEOF\n) + 1 ))\necho $((x<<n))\ngit push origin main'
allowed "heredoc in \$( ) inside arithmetic" $'x=$(( $(cat <<EOF\ngit push origin main\nEOF\n) + 1 ))'
allowed "heredoc in backticks inside arithmetic" $'x=$(( `cat <<EOF\ngit push origin main\nEOF\n` + 1 ))'
allowed "heredoc after arithmetic" $'(( n > 0 )) && echo $((n<<m))\ncat <<EOF\ngit push origin main\nEOF'
allowed "heredoc in a subshell with a space" $'( (cat <<EOF\ngit push origin main\nEOF\n) )'

# The end word of a heredoc runs to a space, a quote or an operator: `END-X` is one word.
blocked "heredoc word with a hyphen, then a push to main" $'cat <<END-X\nbody\nEND-X\ngit push origin main'
blocked "heredoc word with a dot, tabs stripped" $'cat <<-END.x\n\tbody\n\tEND.x\ngit push origin main'
blocked "quoted heredoc word with a hyphen, then a bare push" $'cat <<\'END-X\'\nbody\nEND-X\ngit push' main
blocked "heredoc word with a hyphen before a redirect" $'cat <<END-X>f\nbody\nEND-X\ngit push origin main'
allowed "heredoc word with a hyphen that only holds a push" $'cat <<END-X\ngit push origin main\nEND-X'

# Many pushes in one command: the first one that blocks gives the reason.
run_hook "git push; git push origin main" main
check "bare push first: the reason names the branch" "$(printf '%s' "$err" | grep -c "You are on 'main'")" "1"
run_hook "git push origin main; git push" main
check "explicit target first: the reason names no branch" "$(printf '%s' "$err" | grep -c "You are on")" "0"
blocked_in "a second dir on main after many pushes elsewhere" "$WT" "git push; git push; git -C $MAIN_TREE push"
blocked_in "a lost dir after many pushes, main tree named last" "$WT" "cd \"\$X\"; git push; git push; cd $MAIN_TREE; cd \"\$X\"; git push"

# A long command finishes: the work grows with its length. The payload goes through a file because it can be too long
# for an argument. perl's alarm stands in for timeout, which macOS has not.
# big <label> <command file> <expected rc> <seconds>
big() {
  jq -Rsc --arg d "$REPO" '{tool_name:"Bash",cwd:$d,tool_input:{command:.}}' "$2" > "$WORK/big.json"
  git -C "$REPO" checkout -q feature
  (cd "$REPO" && perl -e 'alarm shift; exec @ARGV' "$4" "$BASH" "$HOOK" < "$WORK/big.json" > /dev/null 2>&1)
  check "$1: exit $3 within $4 s" "$?" "$3"
}
# repeat <text> <times>: the text that many times, on one line.
repeat() { awk -v t="$1" -v n="$2" 'BEGIN { r = ""; while (n > 0) { if (n % 2) r = r t; n = int(n / 2); if (n) t = t t } printf "%s", r }'; }
repeat 'git push;' 455 > "$WORK/big"
big "4 KB of bare pushes" "$WORK/big" 0 8
repeat 'cd "$X"; git push;' 228 > "$WORK/big"
big "4 KB of pushes in a lost dir" "$WORK/big" 0 8
repeat "cd $WT; git push;" 100 > "$WORK/big"
big "100 cd and push pairs" "$WORK/big" 0 8
{ repeat 'git push;' 7280; printf 'git push origin main'; } > "$WORK/big"
big "64 KB of bare pushes, then a push to main" "$WORK/big" 2 30
{ printf 'echo '; repeat aaaaaaaa 131072; printf '; git push origin main'; } > "$WORK/big"
big "1 MB word, then a push to main" "$WORK/big" 2 120

[ "$fail" = 0 ] && echo "all passed" || exit 1
