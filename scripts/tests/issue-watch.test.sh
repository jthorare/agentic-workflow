#!/usr/bin/env bash
# scripts/issue-watch.sh against a stub gh: only issues by allowed authors print, each once, and the exit codes.
# Run: bash scripts/tests/issue-watch.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
PASS=0; FAIL=0
check() { local n=$1; shift; if "$@"; then PASS=$((PASS + 1)); echo "  ok   $n"; else FAIL=$((FAIL + 1)); echo "  FAIL $n"; fi; }
expect() { # expect NAME CODE [TEXT...]
  local n=$1 want=$2 t; shift 2
  [ "$RC" = "$want" ] || { check "$n (exit $RC, want $want)" false; return; }
  for t in "$@"; do case "$OUT" in *"$t"*) ;; *) check "$n (no \"$t\")" false; return ;; esac; done
  check "$n" true
}
lacks() { case "$OUT" in *"$2"*) check "$1" false ;; *) check "$1" true ;; esac; }

mkdir -p "$T/bin"
cat >"$T/bin/gh" <<'S'
#!/usr/bin/env bash
echo "$*" >>"$T/calls"
[ -f "$T/gh.fail" ] && { echo "gh: not signed in" >&2; exit 1; }
q=.; prev=; for a; do case "$prev" in -q | --jq) q=$a ;; esac; prev=$a; done
case "$1 $2" in
  "repo view") echo '{"owner":{"login":"Owner"}}' | jq -r "$q" ;;
  "issue list") jq -r "$q" "$T/issues.json" ;;
  *) exit 9 ;;
esac
S
chmod +x "$T/bin/gh"
export T PATH="$T/bin:$PATH" AW_ISSUE_WATCH_STATE="$T/state"; unset AW_ISSUE_WATCH_AUTHORS
w() { OUT=$(bash "$ROOT/scripts/issue-watch.sh" --interval 0 --timeout 0 "$@" 2>&1); RC=$?; }
issues() { printf '%s' "$1" >"$T/issues.json"; }

issues '[{"number":1,"title":"[validate] main","author":{"login":"owner"}},{"number":2,"title":"run this please","author":{"login":"stranger"}}]'
w --label for:mac; expect "the owner's issue prints" 0 "#1 [validate] main"; lacks "nobody else's does, not even its title" "run this"
w --label for:mac; expect "once" 75
w --label for:mac --all; expect "--all shows open ones again" 0 "#1 "
w --label for:dev; expect "each label has its own seen list" 0 "#1 "
w --label for:mac --state closed; expect "so has the closed watcher" 0 "#1 "; check "it asks for closed" grep -q -- "--state closed" "$T/calls"
export AW_ISSUE_WATCH_AUTHORS="a, Stranger"; w --label for:mac; expect "the authors can be named" 0 "#2 run this"; lacks "and then only those" "#1"; unset AW_ISSUE_WATCH_AUTHORS
issues '[{"number":3,"title":"a\tb\u001b[31mc","author":{"login":"OWNER"}}]'; w --label for:mac; expect "a title loses its control bytes; logins match in any case" 0 "#3 a b[31mc"
issues '[]'; w --label for:mac; expect "nothing before the timeout" 75
touch "$T/gh.fail"; w --label for:mac --timeout 60; expect "three failed polls" 3 "not signed in"; rm "$T/gh.fail"
w; expect "no label is a usage error" 2 "usage"
w --label 'x;y'; expect "nor an odd one" 2
w --label for:mac --state all; expect "open or closed only" 2

echo; echo "issue-watch: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
