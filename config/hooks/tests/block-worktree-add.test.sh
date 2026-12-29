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
# The live session's Sindri and escape settings must not leak into the rows.
unset AW_SINDRI_HOME AW_SINDRI_PROFILE AW_SINDRI_DISABLE AW_ALLOW_RAW_WORKTREE AW_ALLOW_GIT_WORKTREE_ADD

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
echo "\${1:-}" >> "$WORK/clove.calls"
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

# --- Sindri-profiled repos (D13) ---
# A fake live profile at the default place ($AW_STATE_DIR/sindri-app/profile/profile.yaml). PROFILED is a top-level repo;
# PROFILED_CLOVE is both profiled and clove-managed (under MANAGED); NESTED_ONLY appears only under other keys.
PROFILED="$WORK/profiled"; mkdir -p "$PROFILED/src"
PROFILED_CLOVE="$MANAGED/inner"; mkdir -p "$PROFILED_CLOVE"
NESTED_ONLY="$WORK/nested-only"; mkdir -p "$NESTED_ONLY"
FLOW="$WORK/flow repo"; mkdir -p "$FLOW"
ln -s "$PROFILED" "$WORK/profiled-link"
PROFILE_DIR="$AW_STATE_DIR/sindri-app/profile"; mkdir -p "$PROFILE_DIR"
cat > "$PROFILE_DIR/profile.yaml" <<YAML
version: 1
repos:
  - name: profiled
    path: $PROFILED
    index:
      roles:
        test: ["**/*.test.ts"]
      extra:
        - path: $NESTED_ONLY
  - name: inner
    path: "$PROFILED_CLOVE"   # quoted, with a comment
  - { name: flow, path: $FLOW }
sandbox:
  repos:
    other:
      path: $NESTED_ONLY
projects:
  - name: p
    path: $NESTED_ONLY
YAML

run_tool() { # run_tool <cwd> <json payload> [env assignments...]
  local cwd="$1" payload="$2"; shift 2
  ERR="$(cd "$cwd" && printf '%s' "$payload" | env "$@" bash "$HOOK" 2>&1 >/dev/null)"
  RC=$?
}

# 12. git worktree add in a profiled repo: denied, pointing at sindri worktree create.
run_in "$PROFILED" 'git worktree add -b feat/x ../wt'
check "profiled: git worktree add denied (exit 2)" "$RC" "2"
check "profiled: stderr names sindri worktree create --json" "$(printf '%s' "$ERR" | grep -c 'sindri worktree create <branch> --json')" "1"
check "profiled: stderr names MCP worktree_create" "$(printf '%s' "$ERR" | grep -c 'worktree_create')" "1"
run_in "$PROFILED/src" 'git worktree add ../../wt'
check "profiled subfolder: git worktree add denied" "$RC" "2"
run_in "$OUTSIDE" "git -C \"$WORK/profiled-link\" worktree add -b feat/x ../wt"
check "profiled through a symlink via git -C: denied" "$RC" "2"
run_in "$OUTSIDE" 'cd ../profiled && git worktree add ../wt'
check "profiled through a relative cd: denied" "$RC" "2"
run_in "$OUTSIDE" "cd ~ && git -C \"$PROFILED\" worktree add ../wt"
check "cd ~ then git -C <profiled>: denied" "$RC" "2"
run_in "$FLOW" 'git worktree add ../wt'
check "flow-mapping profile item (path with a space): denied" "$RC" "2"

# 12b. A start point is no exception (#5154): `sindri worktree create --base <ref>` makes a baseline or PR-head tree,
# so every raw add is denied in a profiled repo, whatever follows the path.
for cmd in 'git worktree add ../wt 1a2b3c4' 'git worktree add -b bugfix/x-a1 ../wt 1a2b3c4' \
  'git worktree add -B bugfix/x-a1 ../wt origin/release' 'git worktree add --detach ../wt v1.2.0' \
  'git worktree add --lock --reason "bug fix" -bbugfix/x ../wt HEAD~1' 'git worktree add ../wt feat/pr-head' \
  'git worktree add -- ../wt HEAD' 'git worktree add ../wt HEAD >/dev/null 2>&1 && cd ../wt' \
  'git worktree add -b feat/x ../wt' 'git worktree add -B feat/x ../wt' 'git worktree add --detach ../wt' \
  'git worktree add --reason x --lock ../wt'; do
  run_in "$PROFILED" "$cmd"
  check "profiled: $cmd denied" "$RC" "2"
done
run_in "$PROFILED" 'git worktree add -b bugfix/x-a1 ../wt 1a2b3c4'
check "profiled, start point: stderr names --base <ref>" "$(printf '%s' "$ERR" | grep -c -- '--base <ref>')" "1"
check "profiled, start point: stderr names the MCP base argument" "$(printf '%s' "$ERR" | grep -c 'MCP `base`')" "1"
check "profiled, start point: stderr says to pass the sha of HEAD" "$(printf '%s' "$ERR" | grep -cF -- '--base "$(git rev-parse HEAD)"')" "1"
check "profiled, start point: stderr says what to do when sindri has no --base" "$(printf '%s' "$ERR" | grep -c 'setup\.sh')" "1"
# A profiled clove repo: the Sindri rule wins for a start-point add too (#5160 let it through before --base existed).
run_in "$PROFILED_CLOVE" 'git worktree add -b x ../wt 1a2b3c4'
check "profiled clove repo: git worktree add -b x <path> <sha> denied" "$RC" "2"
check "profiled clove repo, start point: stderr names sindri, not clove new" "$(printf '%s' "$ERR" | grep -c 'sindri worktree create'),$(printf '%s' "$ERR" | grep -c 'clove new <branch>')" "1,0"
run_in "$PROFILED_CLOVE" 'git worktree add ../wt HEAD'
check "profiled clove repo: git worktree add <path> HEAD denied" "$RC" "2"
# Outside a profiled repo a start-point add is still git's business (no clove here), and the two switches still apply.
run_in "$OUTSIDE" 'git worktree add -b bugfix/x-a1 ../wt 1a2b3c4'
check "non-profiled repo: git worktree add with a start point allowed" "$RC" "0"
BASED="$(jq -nc '{tool_name:"Bash",tool_input:{command:"git worktree add -b bugfix/x-a1 ../wt 1a2b3c4"}}')"
run_tool "$PROFILED" "$BASED" AW_SINDRI_DISABLE=1
check "profiled, AW_SINDRI_DISABLE=1: start-point add allowed" "$RC" "0"
run_tool "$PROFILED" "$BASED" AW_ALLOW_RAW_WORKTREE=1
check "profiled, AW_ALLOW_RAW_WORKTREE=1 in the hook's environment: start-point add allowed" "$RC" "0"
run_in "$PROFILED" 'AW_ALLOW_RAW_WORKTREE=1 git worktree add -b bugfix/x-a1 ../wt 1a2b3c4'
check "profiled: a VAR=1 prefix inside the command changes nothing for a start-point add" "$RC" "2"

# 12c. Chained commands and redirections after the path: denied like the rest.
for cmd in 'git worktree add ../wt && cd ../wt' 'git worktree add ../wt 2>&1 | tail -1' 'git worktree add ../wt >/dev/null' \
  'git worktree add ../wt > /dev/null' 'git worktree add ../wt 2>err.log' 'git worktree add ../wt 2> err.log' \
  'git worktree add ../wt >>out.log' 'git worktree add ../wt >> out.log' 'git worktree add ../wt </dev/null' \
  'git worktree add ../wt < /dev/null' 'git worktree add ../wt &>/dev/null' 'git worktree add -b x ../wt ; echo done' \
  'git worktree add -b x ../wt || true'; do
  run_in "$PROFILED" "$cmd"
  check "profiled: $cmd denied" "$RC" "2"
done

# 13. Profiled and clove-managed: the Sindri redirect wins over the clove one.
run_in "$PROFILED_CLOVE" 'git worktree add -b feat/x ../wt'
check "profiled clove repo: git worktree add denied" "$RC" "2"
check "profiled clove repo: stderr names sindri, not clove new" "$(printf '%s' "$ERR" | grep -c 'sindri worktree create'),$(printf '%s' "$ERR" | grep -c 'clove new <branch>')" "1,0"

# 14. A direct clove new in a profiled repo is denied; in a non-profiled clove repo it stays allowed.
run_in "$PROFILED_CLOVE" 'clove new feat/x --json'
check "profiled: clove new denied (exit 2)" "$RC" "2"
check "profiled: clove new stderr names sindri worktree create" "$(printf '%s' "$ERR" | grep -c 'sindri worktree create')" "1"
run_in "$OUTSIDE" "clove -C \"$PROFILED\" new feat/x --json"
check "profiled via clove -C from outside: clove new denied" "$RC" "2"
run_in "$PROFILED" 'rtk clove new --detach -b main --json'
check "profiled: wrapped clove new --detach denied" "$RC" "2"
run_in "$MANAGED" 'clove new feat/x --json'
check "non-profiled clove repo: clove new allowed" "$RC" "0"
run_in "$PROFILED" 'clove status --json'
check "profiled: clove status allowed" "$RC" "0"
run_in "$PROFILED" 'echo "use clove new or git worktree add"'
check "profiled: echo mention allowed" "$RC" "0"

# 15. Only the top-level repos list counts: a path under sandbox.repos, projects or a nested item map is not a root.
run_in "$NESTED_ONLY" 'git worktree add ../wt'
check "path only under other keys: allowed" "$RC" "0"
run_in "$UNMANAGED" 'git worktree add ../wt'
check "neither profiled nor clove: allowed" "$RC" "0"

# 16. AW_SINDRI_DISABLE=1: only the clove rule applies.
GWA="$(jq -nc '{tool_name:"Bash",tool_input:{command:"git worktree add ../wt"}}')"
CNEW="$(jq -nc '{tool_name:"Bash",tool_input:{command:"clove new feat/x --json"}}')"
run_tool "$PROFILED" "$GWA" AW_SINDRI_DISABLE=1
check "AW_SINDRI_DISABLE=1: profiled non-clove git worktree add allowed" "$RC" "0"
run_tool "$PROFILED_CLOVE" "$GWA" AW_SINDRI_DISABLE=1
check "AW_SINDRI_DISABLE=1: profiled clove repo falls back to the clove deny" "$RC,$(printf '%s' "$ERR" | grep -c 'clove new <branch>')" "2,1"
run_tool "$PROFILED_CLOVE" "$(jq -nc '{tool_name:"Bash",tool_input:{command:"git worktree add -b x ../wt 1a2b3c4"}}')" AW_SINDRI_DISABLE=1
check "AW_SINDRI_DISABLE=1: profiled clove repo denies a start-commit add (clove rule)" "$RC,$(printf '%s' "$ERR" | grep -c 'clove new <branch>')" "2,1"
run_tool "$PROFILED_CLOVE" "$CNEW" AW_SINDRI_DISABLE=1
check "AW_SINDRI_DISABLE=1: clove new allowed" "$RC" "0"

# 17. AW_ALLOW_RAW_WORKTREE=1 counts only in the hook's environment, never in the command text.
run_tool "$PROFILED" "$GWA" AW_ALLOW_RAW_WORKTREE=1
check "env AW_ALLOW_RAW_WORKTREE=1: git worktree add allowed" "$RC" "0"
run_tool "$PROFILED" "$CNEW" AW_ALLOW_RAW_WORKTREE=1
check "env AW_ALLOW_RAW_WORKTREE=1: clove new allowed" "$RC" "0"
run_tool "$PROFILED_CLOVE" "$GWA" AW_ALLOW_GIT_WORKTREE_ADD=1
check "env AW_ALLOW_GIT_WORKTREE_ADD=1 (alias): allowed" "$RC" "0"
run_in "$PROFILED" 'AW_ALLOW_RAW_WORKTREE=1 git worktree add ../wt'
check "command-text AW_ALLOW_RAW_WORKTREE=1 prefix: still denied" "$RC" "2"
run_in "$PROFILED" 'env AW_ALLOW_RAW_WORKTREE=1 AW_SINDRI_DISABLE=1 clove new feat/x'
check "command-text env AW_ALLOW_RAW_WORKTREE=1 AW_SINDRI_DISABLE=1: still denied" "$RC" "2"
run_in "$PROFILED" 'export AW_ALLOW_RAW_WORKTREE=1; git worktree add -b feat/x ../wt'
check "command-text export AW_ALLOW_RAW_WORKTREE=1: still denied" "$RC" "2"

# 18. AW_SINDRI_PROFILE names the profile file; AW_SINDRI_HOME moves the default one.
ALT="$WORK/alt.yaml"; printf 'repos:\n- name: u\n  path: %s\n' "$UNMANAGED" > "$ALT"
run_tool "$UNMANAGED" "$GWA" AW_SINDRI_PROFILE="$ALT"
check "AW_SINDRI_PROFILE (unindented list): denied" "$RC" "2"
run_tool "$PROFILED" "$GWA" AW_SINDRI_PROFILE="$ALT"
check "AW_SINDRI_PROFILE replaces the default profile" "$RC" "0"
run_tool "$PROFILED" "$GWA" AW_SINDRI_HOME="$WORK/empty-sindri-home"
check "AW_SINDRI_HOME without a profile: allowed" "$RC" "0"

# 19. Claude Code's EnterWorktree and Agent isolation: "worktree" (the payload's cwd decides).
EW="$(jq -nc --arg cwd "$PROFILED/src" '{tool_name:"EnterWorktree",cwd:$cwd,tool_input:{name:"feat-x"}}')"
run_tool "$OUTSIDE" "$EW"
check "EnterWorktree in a profiled repo: denied" "$RC,$(printf '%s' "$ERR" | grep -c 'sindri worktree create')" "2,1"
run_tool "$OUTSIDE" "$(jq -nc --arg cwd "$PROFILED" '{tool_name:"EnterWorktree",cwd:$cwd,tool_input:{}}')"
check "EnterWorktree with no name in a profiled repo: denied" "$RC" "2"
run_tool "$OUTSIDE" "$(jq -nc --arg cwd "$PROFILED" '{tool_name:"EnterWorktree",cwd:$cwd,tool_input:{path:"/x/wt"}}')"
check "EnterWorktree path (enters an existing worktree): allowed" "$RC" "0"
run_tool "$OUTSIDE" "$(jq -nc --arg cwd "$MANAGED" '{tool_name:"EnterWorktree",cwd:$cwd,tool_input:{name:"x"}}')"
check "EnterWorktree in a non-profiled repo: allowed" "$RC" "0"
run_tool "$OUTSIDE" "$EW" AW_SINDRI_DISABLE=1
check "EnterWorktree with AW_SINDRI_DISABLE=1: allowed" "$RC" "0"
run_tool "$OUTSIDE" "$EW" AW_ALLOW_RAW_WORKTREE=1
check "EnterWorktree with env AW_ALLOW_RAW_WORKTREE=1: allowed" "$RC" "0"
AG="$(jq -nc --arg cwd "$PROFILED" '{tool_name:"Agent",cwd:$cwd,tool_input:{prompt:"x",isolation:"worktree"}}')"
run_tool "$OUTSIDE" "$AG"
check "Agent isolation worktree in a profiled repo: denied" "$RC,$(printf '%s' "$ERR" | grep -c 'isolation')" "2,1"
run_tool "$OUTSIDE" "$(jq -nc --arg cwd "$PROFILED" '{tool_name:"Agent",cwd:$cwd,tool_input:{prompt:"x"}}')"
check "Agent without isolation in a profiled repo: allowed" "$RC" "0"
run_tool "$OUTSIDE" "$(jq -nc --arg cwd "$UNMANAGED" '{tool_name:"Agent",cwd:$cwd,tool_input:{prompt:"x",isolation:"worktree"}}')"
check "Agent isolation worktree in a non-profiled repo: allowed" "$RC" "0"
run_tool "$PROFILED" "$(jq -nc '{tool_name:"Agent",tool_input:{prompt:"x",isolation:"worktree"}}')"
check "Agent isolation, no payload cwd: the hook cwd decides (denied)" "$RC" "2"
check "tool payloads never log a fail-open" "$(grep -c '"hook":"block-worktree-add"' "$AW_STATE_DIR/logs/failopen.log" 2>/dev/null || echo 0)" "1"

# 20. The worktree blocks of the skills, as an agent runs them (#5154). The hook judges the whole text of a Bash call, so
# a block that asks Sindri first and falls back to git in the same call is denied before Sindri is ever asked.
SKILLS="$(cd "$DIR/../../.." && pwd)/skills"
# Prints the ```bash block of a Markdown file that holds <needle>; fails unless there is exactly one.
skill_block() { # skill_block <file> <needle>
  awk -v needle="$2" '
    /^[ \t]*```bash[ \t]*$/ { inb = 1; block = ""; next }
    inb && /^[ \t]*```[ \t]*$/ { inb = 0; if (index(block, needle)) { found++; out = block }; next }
    inb { block = block $0 "\n" }
    END { if (found != 1) exit 1; printf "%s", out }' "$1"
}
# Real values for the <placeholders> the skills use.
fill() {
  sed -e 's|<branch with each / as ->|bugfix-x-a1|g' -e 's|<branch>|bugfix/x-a1|g' -e 's|<baseline-commit>|1a2b3c4|g' \
    -e 's|<head>|feat/pr|g' -e 's|<n>|12|g'
}
# Drops comments, so an apostrophe or a quote in one can never hide a command from the hook.
uncomment() { sed -e '/^[[:space:]]*#/d' -e 's/[[:space:]][[:space:]]*#.*$//'; }
for skill in bugFixOrchestrator prChampion; do
  md="$SKILLS/$skill/SKILL.md"
  helper="$(skill_block "$md" 'sindri-worktree.sh" create')" || helper=""
  gitadd="$(skill_block "$md" 'worktree-path.sh"')" || gitadd=""
  check "$skill: one block asks Sindri and one runs git" "$([ -n "$helper" ] && [ -n "$gitadd" ] && echo found || echo missing)" "found"
  [ -n "$helper" ] && [ -n "$gitadd" ] || continue
  helper="$(printf '%s\n' "$helper" | fill)"; gitadd="$(printf '%s\n' "$gitadd" | fill)"
  check "$skill: no placeholder is left in the blocks" "$(printf '%s\n%s\n' "$helper" "$gitadd" | grep -cE '<[A-Za-z]')" "0"
  check "$skill: the git block is the one with git worktree add" "$(printf '%s\n' "$gitadd" | uncomment | grep -c 'git worktree add')" "1"
  for form in "as written" "without comments"; do
    h="$helper"; g="$gitadd"
    if [ "$form" = "without comments" ]; then h="$(printf '%s\n' "$helper" | uncomment)"; g="$(printf '%s\n' "$gitadd" | uncomment)"; fi
    run_in "$PROFILED" "$h"
    check "$skill, $form: the Sindri block passes in a profiled repo" "$RC" "0"
    run_in "$PROFILED" "$g"
    check "$skill, $form: the git block is denied in a profiled repo" "$RC,$(printf '%s' "$ERR" | grep -c 'sindri worktree create')" "2,1"
    run_in "$UNMANAGED" "$h"
    check "$skill, $form: the Sindri block passes in a plain repo" "$RC" "0"
    run_in "$UNMANAGED" "$g"
    check "$skill, $form: the git block passes in a plain repo" "$RC" "0"
    run_in "$MANAGED" "$g"
    check "$skill, $form: the git block is denied in a clove repo that isn't profiled" "$RC,$(printf '%s' "$ERR" | grep -c 'clove new')" "2,1"
  done
done

# 21. The whole hook stays under its 500 ms budget (config/policy/hook-budgets.json) with a profile to read.
BUDGET_MS="$(jq -r '.hooks["block-worktree-add"].durationMs // empty' "$DIR/../../policy/hook-budgets.json" 2>/dev/null)"
[ -n "$BUDGET_MS" ] || BUDGET_MS=500
worst=0
for cmd in "cd \"$PROFILED\" && git worktree add ../wt" "git -C \"$MANAGED\" worktree add ../wt" "clove new feat/x --json"; do
  payload="$(jq -nc --arg c "$cmd" '{tool_name:"Bash",tool_input:{command:$c}}')"
  t0="$(date +%s%N)"; (cd "$OUTSIDE" && printf '%s' "$payload" | bash "$HOOK" >/dev/null 2>&1); t1="$(date +%s%N)"
  ms=$(( (t1 - t0) / 1000000 )); [ "$ms" -gt "$worst" ] && worst="$ms"
done
check "slowest run under the ${BUDGET_MS} ms budget (was ${worst} ms)" "$([ "$worst" -lt "$BUDGET_MS" ] && echo yes || echo no)" "yes"

# 22. Text that is not ASCII, in a UTF-8 locale. The macOS awk reads byte by byte, met half a character and stopped, so
# the hook denied the call with an awk error. Each deny row asks for the hook's own BLOCKED line, not only exit 2.
if locale -a 2>/dev/null | grep -Ei '^en_US\.utf-?8$' >/dev/null; then # no -q: it would end the pipe early under pipefail
  A=$'\xe2\x86\x92'; E=$'\xc3\xa9'
  utf8() { # utf8 <cwd> <command> [env assignments...]
    local cwd="$1" payload; payload="$(jq -nc --arg c "$2" '{tool_name:"Bash",tool_input:{command:$c}}')"; shift 2
    ERR="$(cd "$cwd" && printf '%s' "$payload" | env LC_ALL=en_US.UTF-8 "$@" bash "$HOOK" 2>&1 >/dev/null)"
    RC=$?
  }
  for cmd in "echo \"a $A b\"" "echo 'a $A b'" "echo a $A b" "echo \"$E\" && git status" "echo \"$A git worktree add ../wt\""; do
    utf8 "$MANAGED" "$cmd"
    check "UTF-8 locale: $cmd allowed" "$RC" "0"
    check "UTF-8 locale: $cmd says nothing" "$ERR" ""
  done
  for cmd in "echo \"a $A b\" && git worktree add ../wt" "git worktree add ../wt # it's $A" "git worktree add \"../w${A}t\"" \
    "git worktree add ../w${E}t feat/x" "git commit -m '$A' ; git worktree add -b x ../wt" "echo \\$A && git worktree add ../wt"; do
    utf8 "$MANAGED" "$cmd"
    check "UTF-8 locale: $cmd denied" "$RC" "2"
    check "UTF-8 locale: $cmd denied by the hook" "$(printf '%s' "$ERR" | grep -c '^BLOCKED:')" "1"
  done
  # A profiled repo whose path is not ASCII, in a flow item whose name is not ASCII either.
  UNI="$WORK/pro${E}-$A"; mkdir -p "$UNI"
  printf 'version: 1\nrepos:\n  - { name: "%s", path: "%s" }\n' "$A$E" "$UNI" > "$WORK/uni.yaml"
  utf8 "$OUTSIDE" "git -C \"$UNI\" worktree add ../wt" "AW_SINDRI_PROFILE=$WORK/uni.yaml"
  check "UTF-8 locale: profiled repo with a non-ASCII path denied" "$RC" "2"
  check "UTF-8 locale: profiled repo with a non-ASCII path names sindri" "$(printf '%s' "$ERR" | grep -c 'sindri worktree create')" "1"
else
  echo "ok - UTF-8 locale rows skipped: en_US.UTF-8 is not installed"
fi

# `<<<` is a here-string, not a heredoc: the lines after it are commands.
for cmd in $'cat <<< EOF\ngit worktree add ../wt' $'cat <<<EOF\nbody\ngit worktree add ../wt' $'cat <<<"EOF"\ngit worktree add ../wt'; do
  run_in "$MANAGED" "$cmd"
  check "here-string, then an add: $(printf %q "$cmd") denied" "$RC" "2"
  check "here-string, then an add: $(printf %q "$cmd") denied by the hook" "$(printf '%s' "$ERR" | grep -c '^BLOCKED:')" "1"
done
run_in "$MANAGED" "cat <<< 'git worktree add ../wt'"
check "here-string that only holds an add is allowed" "$RC" "0"

# Many adds in one command: each folder is checked once, so the time grows with the length of the command.
# perl's alarm stands in for timeout, which macOS has not.
MANY="$(awk 'BEGIN { for (i = 0; i < 850; i++) printf "git worktree add x;" }')"
PAYLOAD="$(jq -nc --arg c "$MANY" '{tool_name:"Bash",tool_input:{command:$c}}')"
rm -f "$WORK/clove.calls"
(cd "$OUTSIDE" && printf '%s' "$PAYLOAD" | perl -e 'alarm shift; exec @ARGV' 20 "$BASH" "$HOOK" > /dev/null 2>&1)
check "16 KB of adds in one plain folder: exit 0 within 20 s" "$?" "0"
# The count holds on any machine, however fast: one folder, one question to clove.
check "16 KB of adds in one plain folder: clove is asked once" "$(grep -c . "$WORK/clove.calls")" "1"
run_in "$OUTSIDE" "$MANY git -C $MANAGED worktree add ../wt"
check "many adds elsewhere, then one in the managed repo: denied" "$RC" "2"

# A `#` that starts a word outside quotes starts a comment: a quote or a heredoc opener in it hides no line after it.
for cmd in $'# don\'t\ngit worktree add ../wt' $'ls # don\'t\ngit worktree add ../wt' $'ls;# say "x\ngit worktree add ../wt' \
  $'# cat <<EOF\ngit worktree add ../wt' $'# one \\\ngit worktree add ../wt' \
  'echo a#b; git worktree add ../wt' 'echo $# ${#x}; git worktree add ../wt' 'echo "a # b"; git worktree add ../wt' \
  "echo ' #'; git worktree add ../wt" 'echo a\ #b; git worktree add ../wt' $'echo a\\\n#b; git worktree add ../wt' \
  $'cat <<EOF # don\'t\nbody\nEOF\ngit worktree add ../wt'; do
  run_in "$MANAGED" "$cmd"
  check "comment: $(printf %q "$cmd") denied" "$RC" "2"
  check "comment: $(printf %q "$cmd") denied by the hook" "$(printf '%s' "$ERR" | grep -c '^BLOCKED:')" "1"
done
for cmd in 'ls # then git worktree add ../wt' $'cat <<EOF\n# don\'t\ngit worktree add ../wt\nEOF'; do
  run_in "$MANAGED" "$cmd"
  check "comment: $(printf %q "$cmd") allowed" "$RC" "0"
done

# A `<<` in arithmetic is a shift, a heredoc word may hold a hyphen, and a backslash at a line end joins the next line.
for cmd in $'echo $((1 << n))\ngit worktree add ../wt' $'(( x = 1<<n ))\ngit worktree add ../wt' $'echo $(( (1 << n) + 2 ))\ngit worktree add ../wt' \
  $'cat <<END-X\nbody\nEND-X\ngit worktree add ../wt' $'cat <<-END.x\n\tbody\n\tEND.x\ngit worktree add ../wt' \
  $'git worktree \\\nadd x' $'git \\\n  worktree \\\n  add x' $'git work\\\ntree add x' $'git "work\\\ntree" add x' \
  $'((ls); cat <<EOF\ndon\'t\nEOF\n)\ngit worktree add ../wt'; do
  run_in "$MANAGED" "$cmd"
  check "joined or shifted: $(printf %q "$cmd") denied" "$RC" "2"
  check "joined or shifted: $(printf %q "$cmd") denied by the hook" "$(printf '%s' "$ERR" | grep -c '^BLOCKED:')" "1"
done
for cmd in $'cat <<END-X\ngit worktree add ../wt\nEND-X' $'cat <<EOF \\\n> f\ngit worktree add ../wt\nEOF' $'echo a \\\\\ngit status'; do
  run_in "$MANAGED" "$cmd"
  check "joined or shifted: $(printf %q "$cmd") allowed" "$RC" "0"
done

# A # that only looks like a comment hides nothing: the command is also read without the newer rules, so they only ever add
# a denial. When in doubt it is not a comment: a wrong denial costs a moment and a wrong pass costs work.
for cmd in 'git commit -m "$(printf "fix #12")" && git worktree add ../wt' \
  $'git commit -m "$(cat <<\'EOF\'\nsay "part of #6259"\nEOF\n)"\ngit push\ngit worktree add ../wt' \
  'b=${l%% #*}; git worktree add ../$b $b' 'echo ${x/ #/}; git worktree add ../wt' 'echo ${v:- #}; git worktree add ../wt' \
  'echo $(date)#x; git worktree add ../wt' 'x=`date #c`; git worktree add ../wt' 'ls # && git worktree add ../wt'; do
  run_in "$MANAGED" "$cmd"
  check "doubtful #: $(printf %q "$cmd") denied" "$RC" "2"
  check "doubtful #: $(printf %q "$cmd") denied by the hook" "$(printf '%s' "$ERR" | grep -c '^BLOCKED:')" "1"
done

# A tool the hook needs fails: a worktree command is blocked, never let through.
# says_probe <row> <tool> <stderr>: the Suggestion line asks the person to run a probe, and a healthy tool answers ok to it.
# macOS sed and cat exit 1 on --version, so a probe of that form calls a healthy tool broken.
says_probe() {
  local probe
  case "$2" in awk) probe='echo ok | awk 1' ;; sed) probe='echo ok | sed -n p' ;; grep) probe='echo ok | grep ok' ;; cat) probe='echo ok | cat' ;; esac
  check "$1: asks the person to run \"$probe\"" \
    "$(printf '%s\n' "$3" | grep -cF "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok")" "1"
  check "$1: the probe answers ok" "$(sh -c "$probe" 2>&1)" "ok"
}
mkdir -p "$WORK/stub"
for how in 'exit 1' 'exit 127' 'kill -9 $$'; do
  for tool in awk cat; do
    printf '#!/bin/sh\n%s\n' "$how" > "$WORK/stub/$tool"; chmod +x "$WORK/stub/$tool"
    printf '%s' "$(jq -nc --arg c 'git worktree add ../wt' --arg d "$MANAGED" '{tool_name:"Bash",cwd:$d,tool_input:{command:$c}}')" \
      | PATH="$WORK/stub:$PATH" bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
    rc=$?; rm "$WORK/stub/$tool"
    check "$tool $how: blocked" "$rc" "2"
    check "$tool $how: one BLOCKED line" "$(grep -c '^BLOCKED:' "$WORK/err")" "1"
    check "$tool $how: names the hook and the tool" "$(grep -c "^BLOCKED: block-worktree-add could not check the command: $tool failed\.$" "$WORK/err")" "1"
    says_probe "$tool $how" "$tool" "$(cat "$WORK/err")"
  done
done

# The command is read but the Sindri profile is not: the line names the profile with ~ for HOME. awk's own error stays
# hidden, because it repeats the full path.
printf 'repos:\n  - path: %s\n' "$MANAGED" > "$HOME/locked.yaml"; chmod 000 "$HOME/locked.yaml"
printf '%s' "$(jq -nc --arg c 'git worktree add ../wt' --arg d "$MANAGED" '{tool_name:"Bash",cwd:$d,tool_input:{command:$c}}')" \
  | AW_SINDRI_PROFILE="$HOME/locked.yaml" bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
check "unreadable profile: blocked" "$?" "2"
check "unreadable profile: names it under ~" "$(grep -c "^BLOCKED:.*Sindri profile ~/locked\.yaml\.$" "$WORK/err")" "1"
check "unreadable profile: no full home path" "$(grep -cF "$HOME" "$WORK/err")" "0"
says_probe "unreadable profile" awk "$(cat "$WORK/err")"
chmod 600 "$HOME/locked.yaml"

# HOME unset and no AW_* path: the profile has no path, so the add is blocked, not let through. UNMANAGED, so that the
# clove rule can't block it instead.
printf '%s' "$(jq -nc --arg c 'git worktree add ../wt' --arg d "$UNMANAGED" '{tool_name:"Bash",cwd:$d,tool_input:{command:$c}}')" \
  | env -u HOME -u AW_STATE_DIR -u AW_SINDRI_HOME -u AW_SINDRI_PROFILE bash "$HOOK" > "$WORK/out" 2> "$WORK/err"
check "HOME unset: blocked" "$?" "2"
check "HOME unset: says why" "$(grep -c "^BLOCKED: block-worktree-add could not check the command: HOME is not set" "$WORK/err")" "1"

# A commit message in a heredoc inside "$( )": a quoted # in its body does not turn later body lines into commands.
MSG=$'git commit -m "$(cat <<\'EOF\'\nfix: x\n\nsay "part of #6259"\ngit worktree add is refused here\nEOF\n)"'
run_in "$MANAGED" "$MSG"
check "a # in quoted text of a message heredoc: allowed" "$RC" "0"
run_in "$MANAGED" "$MSG"$'\ngit worktree add ../wt'
check "an add after that message: denied" "$RC" "2"

# awk failing at any of the calls that read the command blocks it: the stand-in passes the first calls on, then fails.
REAL_AWK="$(command -v awk)"
mkdir -p "$WORK/nth"
printf '#!/bin/sh\nn=$(($(cat "%s/n" 2>/dev/null || echo 0) + 1)); echo "$n" > "%s/n"\n[ "$n" -eq "$(cat "%s/fail")" ] && exit 1\nexec "%s" "$@"\n' \
  "$WORK/nth" "$WORK/nth" "$WORK/nth" "$REAL_AWK" > "$WORK/nth/awk"
chmod +x "$WORK/nth/awk"
PAYLOAD="$(jq -nc --arg c 'git worktree add ../wt' --arg d "$UNMANAGED" '{tool_name:"Bash",cwd:$d,tool_input:{command:$c}}')"
for n in 1 2 3 4 5; do
  rm -f "$WORK/nth/n"; echo "$n" > "$WORK/nth/fail"
  printf '%s' "$PAYLOAD" | PATH="$WORK/nth:$PATH" bash "$HOOK" > /dev/null 2> "$WORK/err"
  check "awk call $n fails: blocked" "$?" "2"
  check "awk call $n fails: names awk" "$(grep -c "could not check the command: awk failed\.$" "$WORK/err")" "1"
done

exit "$fail"
