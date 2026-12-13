#!/usr/bin/env bash
# Tests for config/hooks/block-worktree-add.sh. Run: bash config/hooks/tests/block-worktree-add.test.sh
# Uses a stub `clove` binary on PATH and temp directories — never touches real repos or ~/.clove.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HOOK="$(cd "$DIR/.." && pwd)/block-worktree-add.sh"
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

MANAGED="$WORK/managed"; mkdir -p "$MANAGED"
UNMANAGED="$WORK/unmanaged"; mkdir -p "$UNMANAGED"
OUTSIDE="$WORK/outside"; mkdir -p "$OUTSIDE"

# Stub clove: reports a built golden image only for $MANAGED (or paths inside it).
BIN="$WORK/bin"; mkdir -p "$BIN"
cat > "$BIN/clove" <<STUB
#!/usr/bin/env bash
dir="."
if [ "\${1:-}" = "-C" ]; then dir="\$2"; shift 2; fi
abs="\$(cd "\$dir" 2>/dev/null && pwd -P)" || exit 1
managed_abs="\$(cd "$MANAGED" && pwd -P)"
if [ "\${1:-}" = "status" ]; then
  case "\$abs" in
    "\$managed_abs"|"\$managed_abs"/*)
      printf '{"name":"managed","golden":{"generation":1}}\n'
      exit 0
      ;;
    *)
      printf '{"name":"other","golden":null}\n'
      exit 0
      ;;
  esac
fi
exit 1
STUB
chmod +x "$BIN/clove"

BASE_PATH="$PATH"
export PATH="$BIN:$BASE_PATH"

run_in() {
  local cwd="$1" cmd="$2"
  local payload
  payload="$(jq -nc --arg c "$cmd" '{tool_name:"Bash",tool_input:{command:$c}}')"
  ERR="$(cd "$cwd" && printf '%s' "$payload" | bash "$HOOK" 2>&1 >/dev/null)"
  RC=$?
}

# 1. Blocks direct `git worktree add` inside a clove-managed repo.
run_in "$MANAGED" 'git worktree add ../wt feat/x'
check "managed cwd: blocks git worktree add (exit 2)" "$RC" "2"
check "managed cwd: stderr names BLOCKED and clove new" "$(printf '%s' "$ERR" | grep -c 'clove new')" "1"

# 2. Blocks `git -C <managed> worktree add` from outside the repo.
run_in "$OUTSIDE" "git -C \"$MANAGED\" worktree add -b feat/x ../wt main"
check "git -C managed from outside: blocks (exit 2)" "$RC" "2"

# 3. Blocks `cd <managed> && git worktree add`.
run_in "$OUTSIDE" "cd \"$MANAGED\" && git worktree add --detach ../wt HEAD"
check "cd managed && git worktree add: blocks (exit 2)" "$RC" "2"

# 4. Blocks wrapped invocations (env, sudo, if/then, extra git flags).
run_in "$MANAGED" 'env FOO=1 git -c core.autocrlf=false worktree add ../wt'
check "wrapped env + git -c: blocks (exit 2)" "$RC" "2"
run_in "$OUTSIDE" "if true; then sudo git -C\"$MANAGED\" worktree add ../wt; fi"
check "if/then + sudo + -C<dir>: blocks (exit 2)" "$RC" "2"
run_in "$MANAGED" 'rtk git worktree add ../wt feat/x'
check "rtk-wrapped git worktree add: blocks (exit 2)" "$RC" "2"

# 5. Allows non-add worktree subcommands and normal git commands.
run_in "$MANAGED" 'git worktree list'
check "git worktree list: allow" "$RC" "0"
run_in "$MANAGED" 'git worktree remove ../wt'
check "git worktree remove: allow" "$RC" "0"
run_in "$MANAGED" 'git worktree prune'
check "git worktree prune: allow" "$RC" "0"
run_in "$MANAGED" 'git status'
check "git status: allow" "$RC" "0"

# 6. Allows mentions in echo, commit messages, and heredocs (no false positives).
run_in "$MANAGED" 'echo "never run git worktree add here"'
check "echo mention: allow" "$RC" "0"
run_in "$MANAGED" 'git commit -m "replace git worktree add with clove"'
check "commit message mention: allow" "$RC" "0"
run_in "$MANAGED" $'cat <<EOF\ngit worktree add ../wt main\nEOF'
check "heredoc body mention: allow" "$RC" "0"

# 7. Allows `git worktree add` in an unmanaged repo (both directly and via -C from a managed cwd).
run_in "$UNMANAGED" 'git worktree add ../wt feat/x'
check "unmanaged cwd: allow" "$RC" "0"
run_in "$MANAGED" "git -C \"$UNMANAGED\" worktree add ../wt feat/x"
check "git -C unmanaged from managed cwd: allow" "$RC" "0"

# 8. Allows when `clove` is not installed on PATH.
NO_CLOVE_BIN="$WORK/no-clove-bin"; mkdir -p "$NO_CLOVE_BIN"
for tool in bash jq awk git env mkdir rm cat dirname cd; do
  p="$(command -v "$tool" 2>/dev/null || true)"
  [ -n "$p" ] && ln -sf "$p" "$NO_CLOVE_BIN/$tool"
done
RC="$(cd "$MANAGED" && jq -nc '{tool_name:"Bash",tool_input:{command:"git worktree add ../wt"}}' | env PATH="$NO_CLOVE_BIN" bash "$HOOK" >/dev/null 2>&1; echo $?)"
check "clove absent from PATH: allow" "$RC" "0"

# 9. Escape hatch AW_ALLOW_GIT_WORKTREE_ADD=1 allows even in a managed repo.
RC="$(cd "$MANAGED" && jq -nc '{tool_name:"Bash",tool_input:{command:"git worktree add ../wt"}}' | env AW_ALLOW_GIT_WORKTREE_ADD=1 bash "$HOOK" >/dev/null 2>&1; echo $?)"
check "escape hatch AW_ALLOW_GIT_WORKTREE_ADD=1: allow" "$RC" "0"

# 10. 200 KB payload does not hit argv limits (#4300).
PAD="$(awk 'BEGIN { for (i = 0; i < 204800; i++) printf "a" }')"
BIG_FILE="$WORK/big.json"
printf '{"tool_name":"Bash","tool_input":{"command":"echo %s && git worktree add ../wt"}}' "$PAD" > "$BIG_FILE"
RC="$(cd "$MANAGED" && bash "$HOOK" < "$BIG_FILE" >/dev/null 2>&1; echo $?)"
check "200 KB payload: still blocks (exit 2)" "$RC" "2"

# 11. Empty/unparsable payload fails open (exit 0) and logs HOOK-FAILOPEN.
RC="$(cd "$MANAGED" && printf 'not json' | bash "$HOOK" >/dev/null 2>&1; echo $?)"
check "unparsable payload: fail open (exit 0)" "$RC" "0"
check "unparsable payload: logged to failopen.log" "$(grep -c '"hook":"block-worktree-add"' "$AW_STATE_DIR/logs/failopen.log" 2>/dev/null || echo 0)" "1"

exit "$fail"
