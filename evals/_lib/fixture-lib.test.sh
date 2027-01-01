#!/usr/bin/env bash
# A fixture's Git name stays in the fixture's own repo: run in a checkout, in a linked worktree, under a hook's GIT_DIR or
# with a failing init, it leaves the surrounding repo's config and history as they were.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TMP="$(mktemp -d)" || exit 2
trap 'find "$TMP" -delete' EXIT
unset GIT_DIR GIT_WORK_TREE GIT_COMMON_DIR GIT_INDEX_FILE
export HOME="$TMP/home" GIT_CONFIG_GLOBAL="$TMP/gitconfig" AW_GIT_MODE=full
mkdir -p "$HOME"
git config --file "$GIT_CONFIG_GLOBAL" user.name person
git config --file "$GIT_CONFIG_GLOBAL" user.email person@example.com
fails=0
ok()  { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }

n=0
# A checkout with one commit; sets $outer.
checkout() {
  n=$((n + 1)); outer="$TMP/outer$n"
  git init -q -b main "$outer" && echo a > "$outer/a" && git -C "$outer" add a && git -C "$outer" commit -qm first
}
# What must not change: the config file and the commit that HEAD names.
state() { cat "$outer/.git/config"; git -C "$outer" rev-parse HEAD; }
unchanged() {
  if [ "$(state)" = "$before" ]; then ok "$1"
  else bad "$1: config user.name '$(git -C "$outer" config --local user.name)', HEAD '$(git -C "$outer" log -1 --format=%s)'"; fi
}
in_lib() { (cd "$1" && . "$ROOT/evals/_lib/fixture-lib.sh" && aw_fixture_repo) >"$TMP/out" 2>&1; }

checkout; before="$(state)"
in_lib "$outer" && bad "a checkout is refused" || ok "a checkout is refused"
unchanged "a checkout keeps its config and history"

checkout; git -C "$outer" worktree add -q "$TMP/linked" -b side; before="$(state)"
in_lib "$TMP/linked" && bad "a linked worktree is refused" || ok "a linked worktree is refused"
unchanged "a linked worktree leaves the shared config alone"

checkout; before="$(state)"; mkdir "$TMP/ws"; echo c > "$TMP/ws/c"
GIT_DIR="$outer/.git" in_lib "$TMP/ws" || bad "a fixture under a hook's GIT_DIR: $(cat "$TMP/out")"
unchanged "a hook's GIT_DIR is left alone"
[ "$(git -C "$TMP/ws" config --local user.name)" = eval ] && ok "the fixture still gets its own repo" || bad "no own repo under GIT_DIR"

checkout; before="$(state)"; mkdir "$outer/sub" "$TMP/stub"
printf '#!/bin/sh\n[ "$1" = init ] && exit 1\nexec %s "$@"\n' "$(command -v git)" > "$TMP/stub/git"
chmod +x "$TMP/stub/git"
PATH="$TMP/stub:$PATH" in_lib "$outer/sub" && bad "a failed init fails the fixture" || ok "a failed init fails the fixture"
unchanged "a failed init leaves the surrounding repo alone"

# Every fixture that sets the name, run where it must not: at the root of a checkout.
while IFS= read -r f; do
  checkout; before="$(state)"
  (cd "$outer" && bash "$ROOT/$f") >/dev/null 2>&1
  unchanged "$f in a checkout"
done < <(cd "$ROOT" && grep -lE '^ *aw_fixture_(repo|init)|git config user' evals/*/fixture.sh)

[ "$fails" = 0 ] && echo "all passed" || { echo "$fails failed"; exit 1; }
