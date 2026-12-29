#!/usr/bin/env bash
# Tests for scripts/phone-tests.sh with a stub dotnet first on PATH that records each call: both halves run without a
# build, their filters name the same classes and are each other's complement, the caller's options reach both, every
# named class exists in the phone tests, a failing half fails the run, and no argument is usage (exit 2).
# Run: bash scripts/tests/phone-tests.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/scripts/phone-tests.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/bin"
cat > "$tmp/bin/dotnet" <<'STUB'
#!/usr/bin/env bash
half=a
case " $* " in *" --filter-not-class "*) half=b ;; esac
printf '%s\n' "$@" > "$STUB_DIR/$half.args"
echo "  total: 1"
[ "$half" = "${STUB_FAILS:-none}" ] && exit 2
exit 0
STUB
chmod +x "$tmp/bin/dotnet"
export PATH="$tmp/bin:$PATH" STUB_DIR="$tmp"

bash "$SCRIPT" "$tmp/run" --timeout 10m > "$tmp/out"
check "both halves pass" "$?" 0
for half in a b; do
  check "half $half does not build" "$(grep -cx -- --no-build "$tmp/$half.args")" 1
  check "half $half gets the caller's options" "$(grep -cx -- 10m "$tmp/$half.args")" 1
  check "half $half has a log" "$(grep -c 'total: 1' "$tmp/run-$half.log")" 1
done
classes() { sed -n "/^--filter-$1\$/,\$p" "$tmp/$2.args" | tail -n +2; }
check "the two filters name the same classes" "$(classes class a)" "$(classes not-class b)"
while read -r name; do
  short="${name##*.}"
  found="$(grep -rlwE "class $short" "$ROOT/tests/Aw.Sindri.Ui.Phone.Tests" --include='*.cs' | head -1)"
  check "the class $short exists" "${found:+yes}" yes
done < <(classes class a)

STUB_FAILS=a bash "$SCRIPT" "$tmp/red-a" > /dev/null
check "a failing first half fails the run" "$?" 1
STUB_FAILS=b bash "$SCRIPT" "$tmp/red-b" > /dev/null
check "a failing second half fails the run" "$?" 1
bash "$SCRIPT" > /dev/null 2>&1
check "no argument is usage" "$?" 2

exit "$fail"
