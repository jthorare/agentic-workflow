#!/usr/bin/env bash
# #4638: the bash twin of HookInventoryTests, so a new hook file or state path is caught without dotnet.
#   (a) every config/hooks/*.sh has a Scripts row in HookInventory.cs (Keep("name", ...) or Hook("name"))
#   (b) every $AW_STATE_DIR/<path> (four spellings; comment lines skipped) the hooks and the libs they source use is covered by a StatePaths row
#       (equal, or under it with a "/"). Same regex as the C# `StatePath`; libs found like the C# SourcedLibs().
# Self-checks run the checker on a temp copy with an uncovered hook and an uncovered path: each must fail.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
INV_REL="src/Sindri/Aw.Sindri.Core/Sandbox/Plan/HookInventory.cs"
PASS=0; FAIL=0; SKIP=0
# the four spellings of the state dir; same alternatives as the C# `StatePath` (comment lines are skipped before this)
STATE_REF='(\$\{AW_STATE_DIR:-(\$HOME|\$\{HOME:-\})/\.agentic-workflow\}|\$\{AW_STATE_DIR\}|\$AW_STATE_DIR)'
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
ok() { echo "PASS: $1"; PASS=$((PASS + 1)); }
bad() { echo "FAIL: $1"; FAIL=$((FAIL + 1)); }

# check_tree <root>: prints one line per finding; exit 0 when none
check_tree() {
  local r="$1" inv="$1/$INV_REL" found=0 f name p libs lib rows paths
  [ -f "$inv" ] || { echo "no $INV_REL under $r"; return 1; }
  rows="$(grep -o -E '(Keep|Hook)\("[A-Za-z0-9_-]+"' "$inv" | sed -E 's/.*\("//;s/"$//' | sort -u)"
  for f in "$r"/config/hooks/*.sh; do
    name="$(basename "$f" .sh)"
    printf '%s\n' "$rows" | grep -qx -- "$name" || { echo "config/hooks/$name.sh has no Scripts row in HookInventory.cs"; found=1; }
  done
  paths="$(grep -o -E 'new\("[A-Za-z0-9_./-]+", StatePathKind' "$inv" | sed -E 's/new\("//;s/".*//')"
  libs="$(grep -hv -E '^[[:space:]]*#' "$r"/config/hooks/*.sh | grep -o -E 'lib/[A-Za-z0-9_-]+\.sh' | sed -E 's#lib/##' | sort -u)"
  # follow sourcing transitively: a lib named by a lib (lib/x.sh or a sibling x.sh) is scanned too, until nothing new comes in
  local files=("$r"/config/hooks/*.sh) all="" added=1 n
  for lib in $libs; do all="$all$lib"$'\n'; done
  while [ "$added" = 1 ]; do
    added=0
    for lib in $all; do
      [ -f "$r/config/lib/$lib" ] || continue
      for n in $(grep -v -E '^[[:space:]]*#' "$r/config/lib/$lib" | grep -o -E '[A-Za-z0-9_-]+\.sh' | sort -u); do
        [ -f "$r/config/lib/$n" ] || continue
        case "$all" in *"$n"$'\n'*) ;; *) all="$all$n"$'\n'; added=1 ;; esac
      done
    done
  done
  for lib in $all; do
    [ -f "$r/config/lib/$lib" ] && files+=("$r/config/lib/$lib")
  done
  while IFS= read -r p; do
    [ -n "$p" ] || continue
    if ! printf '%s\n' "$paths" | awk -v p="$p" '$0 == p || index(p, $0 "/") == 1 { hit = 1 } END { exit !hit }'; then
      echo "AW_STATE_DIR/$p is used by a hook and has no StatePaths row"; found=1
    fi
  done < <(grep -h -v -E '^[[:space:]]*#' "${files[@]}" | grep -o -E "$STATE_REF/[A-Za-z0-9_./-]+" | sed -E "s#^$STATE_REF/##" | sed -E 's#/+$##' | sort -u)
  return "$found"
}

# a temp tree holding only what the checker reads
copy_tree() {
  local d="$1"
  mkdir -p "$d/config" "$d/$(dirname "$INV_REL")"
  cp -R "$ROOT/config/hooks" "$d/config/hooks"
  cp -R "$ROOT/config/lib" "$d/config/lib"
  cp "$ROOT/$INV_REL" "$d/$INV_REL"
}

out="$(check_tree "$ROOT")"; rc=$?
if [ "$rc" = 0 ]; then ok "every hook has a Scripts row and every state path a StatePaths row"; else bad "the real tree has findings"; printf '  %s\n' "$out"; fi

copy_tree "$TMP/nohook"
printf '#!/usr/bin/env bash\nexit 0\n' > "$TMP/nohook/config/hooks/zz-new-hook.sh"
out="$(check_tree "$TMP/nohook")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-new-hook'; then ok "self-check: a hook with no row fails"; else bad "self-check: a hook with no row passed (rc=$rc)"; fi

copy_tree "$TMP/nopath"
printf '#!/usr/bin/env bash\ncat "$AW_STATE_DIR/zz-new-path/x"\n' > "$TMP/nopath/config/hooks/judge-health.sh.new"
cat "$TMP/nopath/config/hooks/judge-health.sh" "$TMP/nopath/config/hooks/judge-health.sh.new" > "$TMP/nopath/x" && mv "$TMP/nopath/x" "$TMP/nopath/config/hooks/judge-health.sh"
rm -f "$TMP/nopath/config/hooks/judge-health.sh.new"
out="$(check_tree "$TMP/nopath")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-new-path'; then ok "self-check: a state path with no row fails"; else bad "self-check: a state path with no row passed (rc=$rc)"; fi

copy_tree "$TMP/nolibpath"
printf 'x="$AW_STATE_DIR/zz-lib-path"\n' >> "$TMP/nolibpath/config/lib/heavy-config.sh"
out="$(check_tree "$TMP/nolibpath")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-lib-path'; then ok "self-check: a state path in a sourced lib fails"; else bad "self-check: a state path in a sourced lib passed (rc=$rc)"; fi

# a state path two sourcing hops away (hook -> lib/a.sh -> sibling b.sh) must still be checked
copy_tree "$TMP/chain"
printf '#!/usr/bin/env bash\n. "$(dirname "$0")/../lib/a.sh"\n' > "$TMP/chain/config/hooks/zz-chain.sh"
printf '. "$(dirname "${BASH_SOURCE[0]}")/b.sh"\n' > "$TMP/chain/config/lib/a.sh"
printf 'x="$AW_STATE_DIR/zz-chain-path"\n' > "$TMP/chain/config/lib/b.sh"
out="$(check_tree "$TMP/chain")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-chain-path'; then ok "self-check: a state path two sourcing hops deep fails"; else bad "self-check: a state path two sourcing hops deep passed (rc=$rc)"; fi

# the ${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/<path> form (#4782) is scanned too
copy_tree "$TMP/braced"
printf '#!/usr/bin/env bash\nx="${AW_STATE_DIR:-${HOME:-}/.agentic-workflow}/zz-x"\n' >> "$TMP/braced/config/hooks/judge-health.sh"
out="$(check_tree "$TMP/braced")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-x'; then ok "self-check: a state path in the \${HOME:-} form fails"; else bad "self-check: a state path in the \${HOME:-} form passed (rc=$rc)"; fi

# a path named only on a comment line is not a use (#4782)
copy_tree "$TMP/comment"
printf '# reads $AW_STATE_DIR/zz-comment-only and ${AW_STATE_DIR}/zz-comment-two\n  # also ${AW_STATE_DIR:-$HOME/.agentic-workflow}/zz-comment-three\n' >> "$TMP/comment/config/hooks/judge-health.sh"
out="$(check_tree "$TMP/comment")"; rc=$?
if [ "$rc" = 0 ]; then ok "self-check: a state path only on a comment line passes"; else bad "self-check: a comment-only state path was flagged"; printf '  %s\n' "$out"; fi

# ${AW_STATE_DIR} form
copy_tree "$TMP/plainbrace"
printf 'x="${AW_STATE_DIR}/zz-plainbrace"\n' >> "$TMP/plainbrace/config/hooks/judge-health.sh"
out="$(check_tree "$TMP/plainbrace")"; rc=$?
if [ "$rc" != 0 ] && printf '%s' "$out" | grep -q 'zz-plainbrace'; then ok "self-check: a state path in the \${AW_STATE_DIR} form fails"; else bad "self-check: a state path in the \${AW_STATE_DIR} form passed (rc=$rc)"; fi

echo "$PASS passed, $SKIP skipped, $FAIL failed"
[ "$FAIL" = 0 ]
