#!/usr/bin/env bash
# Run the tracked hook with a scratch index and stand-ins for the scrubber and formatter.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
export HOME="$tmp" AW_STATE_DIR="$tmp/state" PATH="$tmp/bin:$PATH"
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE
mkdir -p "$tmp/bin" "$tmp/scripts" "$tmp/.githooks"
cd "$tmp"
git init -q
cat >bin/sindri <<'STUB'
#!/usr/bin/env bash
echo "$*" >>scrubs
exit "${SCRUB_EXIT:-0}"
STUB
chmod +x bin/sindri
cat >scripts/heavy.sh <<'STUB'
printf '%s\n' "$@" >format
exit "${FORMAT_EXIT:-0}"
STUB
hook="$root/.githooks/pre-commit"
echo text >README.md
git add README.md
"$hook" >log
grep -q '^PASS:' log
[ "$(cat scrubs)" = 'scrub --staged' ] && [ ! -f format ] || exit 1
if SCRUB_EXIT=2 "$hook" >log 2>&1; then exit 1; fi
grep -q '^FAIL:' log
touch 'two words.cs' './-option.cs' other.cs
git add -- 'two words.cs' '-option.cs'
"$hook"
printf '%s\n' dotnet format --verify-no-changes --include ./-option.cs './two words.cs' >expected
diff -u expected format
if FORMAT_EXIT=1 "$hook" >log 2>&1; then exit 1; fi
grep -q 'fix:' log
grep -q 'bypass:' log
echo changed >'two words.cs'
if "$hook" >log 2>&1; then exit 1; fi
grep -q 'unstaged' log
echo "PASS: scrub every commit and verify only fully staged C# files"

cp "$hook" .githooks/pre-commit
git add .githooks/pre-commit
BASH_TESTS_ROOT="$tmp" bash "$root/scripts/ci/bash-tests.sh" --list >/dev/null
chmod -x .githooks/pre-commit
if BASH_TESTS_ROOT="$tmp" bash "$root/scripts/ci/bash-tests.sh" --list >log 2>&1; then exit 1; fi
grep -q 'FAIL: .githooks' log
mv .githooks/pre-commit reviewed-hook
chmod +x reviewed-hook
ln -s ../reviewed-hook .githooks/pre-commit
if BASH_TESTS_ROOT="$tmp" bash "$root/scripts/ci/bash-tests.sh" --list >log 2>&1; then exit 1; fi
grep -q 'FAIL: .githooks' log
unlink .githooks/pre-commit
mv reviewed-hook .githooks/pre-commit
touch .githooks/pre-push
git add .githooks/pre-push
if BASH_TESTS_ROOT="$tmp" bash "$root/scripts/ci/bash-tests.sh" --list >log 2>&1; then exit 1; fi
grep -q 'FAIL: .githooks' log
echo "PASS: CI rejects extra tracked hooks"
