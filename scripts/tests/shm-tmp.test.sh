#!/usr/bin/env bash
# Tests for scripts/ci/shm-tmp.sh: the command gets a TMPDIR in the memory mount, its exit code wins, the folder is gone
# after it, a missing or too full mount stops it before the command runs, and a leak there still turns the step red.
set -uo pipefail

if [ ! -r /proc/meminfo ]; then echo "SUITE SKIPPED: shm-tmp.sh is for Linux"; exit 0; fi

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SHM="$HERE/../ci/shm-tmp.sh"
LEAK="$HERE/../ci/tmp-leak-check.sh"
CI="$HERE/../../.github/workflows/ci.yml"
fails=0
ok()   { echo "PASS: $1"; }
fail() { echo "FAIL: $1"; fails=$((fails + 1)); }

T="$(mktemp -d)"   # stands in for /dev/shm
W="$(mktemp -d)"
run() { bash "$SHM" --root "$T" --min-free-mb 1 "$@" >"$W/out" 2>"$W/err"; }
empty() { [ -z "$(ls -A "$T")" ]; }

# 1. The command sees a TMPDIR inside the mount; the folder is gone afterwards, read-only entries too.
W="$W" run -- bash -c 'printf "%s" "$TMPDIR" >"$W/dir"; mkdir "$TMPDIR/d"; touch "$TMPDIR/d/f"; chmod 500 "$TMPDIR/d"'; rc=$?
case "$(cat "$W/dir")" in "$T"/aw-test.*) ok "TMPDIR is a folder in the mount" ;; *) fail "TMPDIR was $(cat "$W/dir")" ;; esac
[ "$rc" = 0 ] && empty && ok "the folder is removed and the exit code is 0" || fail "rc=$rc left: $(ls -A "$T")"
grep -q "MB free in $T" "$W/out" && grep -q "peak use [0-9]* MB, lowest memory available [1-9][0-9]* MB" "$W/out" \
  && ok "free space, peak use and lowest memory are printed" || fail "sizes not printed: $(cat "$W/out")"

# 2. The peak is what the command's own folder held, not the change of the whole mount (#6135): another process may free
# space there meanwhile. This df reports less used space at every call.
mkdir "$W/bin"
cat >"$W/bin/df" <<'STUB'
#!/bin/sh
echo call >>"$(dirname "$0")/calls"
echo "Filesystem 1048576-blocks Used Available Capacity Mounted"
echo "stub 200000 $((100000 - 100 * $(wc -l <"$(dirname "$0")/calls"))) 90000 1% /stub"
STUB
chmod +x "$W/bin/df"
PATH="$W/bin:$PATH" run -- bash -c 'head -c 20971520 /dev/zero >"$TMPDIR/f"'; rc=$?
peak="$(sed -n 's/^shm-tmp: peak use \(-\{0,1\}[0-9]*\) MB.*/\1/p' "$W/out")"
[ "$rc" = 0 ] && [ "${peak:--1}" -ge 20 ] && [ "$peak" -lt 100 ] && ok "space freed by others does not change the peak use" \
  || fail "peak use of a 20 MB file: ${peak:-not printed} MB"

# 3. The command's own exit code wins.
run -- bash -c 'exit 8'; rc=$?
[ "$rc" = 8 ] && empty && ok "the command's exit code is kept" || fail "exit $rc, expected 8"

# 4. A leaked aw-* entry in the mount still fails the step, through the leak check.
run -- bash "$LEAK" -- bash -c 'mkdir "$TMPDIR/aw-leaked"'; rc=$?
[ "$rc" = 1 ] && grep -q "leaked: $T/aw-test\..*/aw-leaked" "$W/err" && ok "a leak there is named and exits 1" || fail "leak: rc=$rc $(cat "$W/err")"

# 5. A missing mount and a too full one stop it before the command runs.
bash "$SHM" --root "$T/none" -- touch "$W/ran" 2>"$W/err"; rc=$?
[ "$rc" = 3 ] && [ ! -e "$W/ran" ] && grep -q "is missing" "$W/err" && ok "a missing mount exits 3" || fail "missing mount: rc=$rc"
bash "$SHM" --root "$T" --min-free-mb 999999999 -- touch "$W/ran" 2>"$W/err"; rc=$?
[ "$rc" = 3 ] && [ ! -e "$W/ran" ] && empty && grep -q "MB needed" "$W/err" && ok "a too full mount exits 3" || fail "full mount: rc=$rc"

# 6. Usage errors.
bash "$SHM" true 2>/dev/null; [ "$?" = 2 ] && ok "no -- is a usage error" || fail "usage"
bash "$SHM" --min-free-mb x -- true 2>/dev/null; [ "$?" = 2 ] && ok "a size that is no number is a usage error" || fail "usage, size"

# 7. CI uses it on the two steps that run the .NET tests, and nowhere else.
[ "$(grep -cE '^ +run: bash scripts/ci/shm-tmp\.sh -- ' "$CI")" = 2 ] \
  && grep -qF 'run: bash scripts/ci/shm-tmp.sh -- bash scripts/ci/tmp-leak-check.sh -- dotnet test ' "$CI" \
  && grep -qF 'run: bash scripts/ci/shm-tmp.sh -- node scripts/ci/lane-budgets.mjs ' "$CI" \
  && ok "ci.yml runs the two test steps through it" || fail "ci.yml does not use shm-tmp.sh on exactly the two test steps"

[ "$fails" = 0 ] || { echo "$fails failed"; exit 1; }
echo "all passed"
