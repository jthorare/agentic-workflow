#!/usr/bin/env bash
# skills/_shared/sindri-worktree.sh (#5154) with a stub `sindri` on PATH that records its arguments: exit 3 and no
# sindri call past `repo status` in a repo that isn't profiled, with AW_SINDRI_DISABLE=1 and with no sindri on PATH;
# create passes the branch and --base and prints the path of sindri's JSON (with and without jq); a refusal is exit 1
# with sindri's message and no path; a branch or base that starts with '-' never reaches sindri; forget removes the
# tracked record of a path by its id and leaves an untracked path alone; usage is exit 2.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
HELPER="$ROOT/skills/_shared/sindri-worktree.sh"
TMP="$(mktemp -d)" && [ -n "$TMP" ] || exit 1
trap 'rm -r "$TMP"' EXIT
TMP="$(cd "$TMP" && pwd -P)"

fails=0
ok() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }
check() { # <label> <got> <want>
  [ "$2" = "$3" ] && ok "$1" || bad "$1: got=$2 want=$3"
}

unset AW_SINDRI_DISABLE
BIN="$TMP/bin"; mkdir -p "$BIN"
CALLS="$TMP/calls"
# The stub: STUB_PROFILED=1 makes `repo status` exit 0; STUB_REFUSE=1 makes a create fail like a refusal;
# STUB_OLD_SERVE=1 makes a create with --base fail as it does when the running serve is an older build.
cat > "$BIN/sindri" <<STUB
#!/usr/bin/env bash
printf '%s\n' "\$*" >> "$CALLS"
case "\$1 \$2" in
  "repo status") [ "\${STUB_PROFILED:-0}" = 1 ]; exit \$? ;;
  "worktree create")
    if [ "\${STUB_REFUSE:-0}" = 1 ]; then echo "SND-WT-008: no/such is not a commit of /repo as it is now" >&2; exit 2; fi
    case "\${STUB_OLD_SERVE:-0} \$*" in "1 "*" --base "*) echo "SND-WT-002 the running Sindri is an older build that ignores --base, so $TMP/wt/bugfix-x-a1 is not known to start at \$5" >&2; exit 2 ;; esac
    printf '{"worktreeId":"wt_0123456789ab","path":"$TMP/wt/bugfix-x-a1","repo":"demo","branch":"%s","tracked":true}\n' "\$3"
    ;;
  "worktree list")
    printf '{"worktrees":[{"worktreeId":"wt_0123456789ab","path":"$TMP/wt/bugfix-x-a1","tracked":true},{"worktreeId":null,"path":"$TMP/wt/stray","tracked":false}]}\n'
    ;;
  "worktree remove") [ "\${STUB_REFUSE:-0}" = 1 ] && { echo "SND-WT-004: left as it is" >&2; exit 1; }; echo '{}' ;;
esac
STUB
chmod +x "$BIN/sindri"
NOSINDRI="$TMP/nosindri-bin"; mkdir -p "$NOSINDRI"
NOJQ="$TMP/nojq-bin"; mkdir -p "$NOJQ"
for t in sed tr cat dirname; do ln -s "$(command -v "$t")" "$NOSINDRI/$t"; ln -s "$(command -v "$t")" "$NOJQ/$t"; done
ln -s "$BIN/sindri" "$NOJQ/sindri"
BASH_BIN="$(command -v bash)"
ln -s "$BASH_BIN" "$NOJQ/bash"   # the stub's shebang runs `env bash`
ln -s "$(command -v env)" "$NOJQ/env"

run() { : > "$CALLS"; OUT="$(PATH="$BIN:$PATH" bash "$HELPER" "$@" 2>"$TMP/err")"; RC=$?; }
calls() { tr '\n' '|' < "$CALLS"; }

# Not profiled: nothing is done, exit 3.
run create bugfix/x-a1 1a2b3c4
check "not profiled: exit 3" "$RC" "3"
check "not profiled: prints nothing" "$OUT" ""
check "not profiled: only repo status was asked" "$(calls)" "repo status|"
export STUB_PROFILED=1
: > "$CALLS"; OUT="$(PATH="$BIN:$PATH" AW_SINDRI_DISABLE=1 bash "$HELPER" create bugfix/x-a1 1a2b3c4 2>/dev/null)"; RC=$?
check "AW_SINDRI_DISABLE=1: exit 3 and sindri is never run" "$RC,$(calls)" "3,"
OUT="$(PATH="$NOSINDRI" "$BASH_BIN" "$HELPER" create bugfix/x-a1 1a2b3c4 2>/dev/null)"; RC=$?
check "no sindri on PATH: exit 3" "$RC,$OUT" "3,"

# Profiled: create.
run create bugfix/x-a1 1a2b3c4
check "create with a base: exit 0 and the path" "$RC,$OUT" "0,$TMP/wt/bugfix-x-a1"
check "create with a base: sindri gets the branch, --base and --json" "$(calls)" "repo status|worktree create bugfix/x-a1 --base 1a2b3c4 --json|"
run create feat/pr origin/feat/pr
check "create with a remote branch as the base" "$(calls)" "repo status|worktree create feat/pr --base origin/feat/pr --json|"
run create proof-main
check "create without a base: no --base" "$RC,$(calls)" "0,repo status|worktree create proof-main --json|"
: > "$CALLS"; OUT="$(PATH="$NOJQ" "$BASH_BIN" "$HELPER" create bugfix/x-a1 1a2b3c4 2>/dev/null)"; RC=$?
check "create without jq: the same path" "$RC,$OUT" "0,$TMP/wt/bugfix-x-a1"

# A refusal: exit 1, sindri's message, no path.
STUB_REFUSE=1 run create bugfix/x-a1 no/such
check "refused create: exit 1 and no path" "$RC,$OUT" "1,"
check "refused create: sindri's message is on stderr" "$(grep -c 'SND-WT-008' "$TMP/err")" "1"

# A serve of an older build made the tree without the base: exit 1, and the path is only in the message, never on stdout.
STUB_OLD_SERVE=1 run create bugfix/x-a1 1a2b3c4
check "older serve: exit 1 and no path" "$RC,$OUT" "1,"
check "older serve: the message names the tree" "$(grep -c "SND-WT-002.*$TMP/wt/bugfix-x-a1" "$TMP/err")" "1"
STUB_OLD_SERVE=1 run create bugfix/x-a1
check "older serve, no base asked: the path" "$RC,$OUT" "0,$TMP/wt/bugfix-x-a1"

# A name that could be an option never reaches sindri.
run create bugfix/x-a1 --detach
check "a base that starts with '-': exit 1, no create" "$RC,$(calls)" "1,repo status|"
run create --force 1a2b3c4
check "a branch that starts with '-': exit 1, no create" "$RC,$(calls)" "1,repo status|"

# forget.
run forget "$TMP/wt/bugfix-x-a1"
check "forget a tracked path: removes it by id" "$RC,$(calls)" "0,repo status|worktree list --json|worktree remove wt_0123456789ab --json|"
run forget "$TMP/wt/bugfix-x-a1/"
check "forget with a trailing slash: the same id" "$(calls)" "repo status|worktree list --json|worktree remove wt_0123456789ab --json|"
run forget "$TMP/wt/stray"
check "forget an untracked path: nothing is removed" "$RC,$(calls)" "0,repo status|worktree list --json|"
run forget "$TMP/wt/unknown"
check "forget an unknown path: nothing is removed" "$RC,$(calls)" "0,repo status|worktree list --json|"
STUB_REFUSE=1 run forget "$TMP/wt/bugfix-x-a1"
check "forget that sindri refuses: exit 1" "$RC" "1"
unset STUB_PROFILED
run forget "$TMP/wt/bugfix-x-a1"
check "forget, not profiled: exit 3" "$RC,$(calls)" "3,repo status|"

# Usage.
for args in "" "create" "create a b c" "forget" "forget a b" "remove x" "create ''"; do
  # shellcheck disable=SC2086
  : > "$CALLS"; eval "PATH=\"$BIN:\$PATH\" bash \"$HELPER\" $args" >/dev/null 2>"$TMP/err"; RC=$?
  check "usage: '$args' is exit 2 and runs no sindri" "$RC,$(calls)" "2,"
done

[ "$fails" = 0 ] && echo "ALL PASS" || { echo "$fails FAILED"; exit 1; }
