#!/usr/bin/env bash
# skills/_shared/prior-work.sh: the open pull requests and pushed branches that already work on a ticket (#5816).
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
S="$ROOT/skills/_shared/prior-work.sh"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
fail=0
cat >"$tmp/gh" <<'GH'
#!/usr/bin/env bash
# fake gh: the lines the real one prints after its --jq
[ -z "${GH_FAIL:-}" ] || exit 1
case "$1" in
  api) printf '%s\n' main bugfix/gh-5230 bugfix/gh-52301 feature/5230-x wf/run/3-945872773-x eng-5/fix eng-51/fix ;;
  pr) printf '12\tother/name\thttps://github.com/o/r/pull/12\tFix it. Fixes #5230\n13\tbugfix/gh-52301\thttps://github.com/o/r/pull/13\tsee #52301\n14\tbugfix/gh-5230\thttps://github.com/o/r/pull/14\tno number here\n' ;;
esac
GH
chmod +x "$tmp/gh"
run() { PATH="$tmp:$PATH" bash "$S" "$@" 2>/dev/null; }
check() { # name expected actual
  if [ "$2" = "$3" ]; then echo "ok - $1"; else echo "not ok - $1"; printf '  expected: %s\n  got:      %s\n' "$2" "$3"; fail=1; fi
}
want='pull request #12 (branch other/name) https://github.com/o/r/pull/12
pull request #14 (branch bugfix/gh-5230) https://github.com/o/r/pull/14
branch bugfix/gh-5230
branch feature/5230-x'
check "a GitHub issue key finds its open pull requests and pushed branches, not a longer number's" "$want" "$(run gh-5230)"
check "'#5230' and the issue URL mean the same ticket" "$want
$want" "$(run '#5230'; run https://github.com/o/r/issues/5230)"
check "a Linear key matches in any case and not a longer number" "branch eng-5/fix" "$(run ENG-5)"
check "nothing found says so" "none" "$(run 999)"
out="$(GH_FAIL=1 run gh-5230)"; rc=$?
check "a gh that fails is not 'none'" "1:" "$rc:$out"
run "" >/dev/null; check "no ticket is a usage error" "2" "$?"
[ "$fail" -eq 0 ] && echo "PASS: prior-work tests" || { echo "FAIL: prior-work tests"; exit 1; }
