#!/usr/bin/env bash
# Tests for scripts/sync-rules.sh using a temp-dir fixture repo.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

SCRIPT="$(cd "$(dirname "$0")/.." && pwd)/sync-rules.sh"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/sync-rules-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }
check() { if eval "$2"; then ok "$1"; else fail "$1"; fi; }

fixture() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/.agents/rules"
  printf '# AGENTS.md — Fixture\n\n## Commands\n\nmake test\n' > "$d/AGENTS.md"
  cat > "$d/.agents/rules/api.md" <<'EOF'
---
description: API handler conventions
globs:
  - "src/api/**/*.ts"
  - "src/routes/**"
paths:
  - "src/api/**/*.ts"
  - "src/routes/**"
# comment lines in frontmatter are ignored
alwaysApply: false
---

# API Rules
EOF
  cat > "$d/.agents/rules/general.md" <<'EOF'
---
description: "General: applies everywhere"
globs: []
alwaysApply: true
---

# General Rules
EOF
  cat > "$d/.agents/rules/tests.md" <<'EOF'
---
globs: ["**/*.test.ts", "tests/**"]
paths: ["**/*.test.ts", "tests/**"]
---

# Test Rules
EOF
  echo "$d"
}

echo "sync-rules: links"
R="$(fixture links)"
out="$(bash "$SCRIPT" "$R")"
check "exit 0 on first run" "true"
check ".claude/rules is a dir link to ../.agents/rules" '[ -L "$R/.claude/rules" ] && [ "$(readlink "$R/.claude/rules")" = "../.agents/rules" ]'
check ".claude/rules resolves to the rule files" '[ -f "$R/.claude/rules/api.md" ]'
check "one .mdc link per rule" '[ "$(find "$R/.cursor/rules" -type l -name "*.mdc" | wc -l | tr -d " ")" = 3 ]'
check ".mdc link target" '[ "$(readlink "$R/.cursor/rules/api.mdc")" = "../../.agents/rules/api.md" ]'
check ".mdc link resolves to the canonical content" 'cmp -s "$R/.cursor/rules/api.mdc" "$R/.agents/rules/api.md"'
check "CLAUDE.md links to AGENTS.md" '[ -L "$R/CLAUDE.md" ] && [ "$(readlink "$R/CLAUDE.md")" = "AGENTS.md" ]'
check "no copies written" '[ -z "$(find "$R/.cursor" -type f)" ]'

echo "sync-rules: rules index"
check "index markers present" 'grep -q "RULES INDEX START" "$R/AGENTS.md" && grep -q "RULES INDEX END" "$R/AGENTS.md"'
check "scoped rule row lists globs" 'grep -qF "| \`api\` | API handler conventions | \`src/api/**/*.ts\`, \`src/routes/**\` |" "$R/AGENTS.md"'
check "always rule row" 'grep -qF "| \`general\` | General: applies everywhere | always |" "$R/AGENTS.md"'
check "inline list globs parsed" 'grep -qF "\`**/*.test.ts\`, \`tests/**\`" "$R/AGENTS.md"'
check "original AGENTS.md content kept" 'grep -q "make test" "$R/AGENTS.md"'

echo "sync-rules: idempotent"
before="$(cat "$R/AGENTS.md")"
out="$(bash "$SCRIPT" "$R")"
check "second run reports up to date" 'echo "$out" | has "up to date"'
check "AGENTS.md unchanged on rerun" '[ "$before" = "$(cat "$R/AGENTS.md")" ]'
check "--check passes when in sync" 'bash "$SCRIPT" --check "$R" >/dev/null'

echo "sync-rules: add and remove rules"
cp "$R/.agents/rules/general.md" "$R/.agents/rules/extra.md"
check "--check fails for a new rule" '! bash "$SCRIPT" --check "$R" >/dev/null 2>&1'
check "--check writes nothing" '[ ! -e "$R/.cursor/rules/extra.mdc" ]'
bash "$SCRIPT" "$R" >/dev/null
check "new rule linked" '[ -L "$R/.cursor/rules/extra.mdc" ]'
check "new rule in index" 'grep -qF "| \`extra\` |" "$R/AGENTS.md"'
rm "$R/.agents/rules/extra.md"
check "--check fails for a dangling link" '! bash "$SCRIPT" --check "$R" >/dev/null 2>&1'
bash "$SCRIPT" "$R" >/dev/null
check "dangling link removed" '[ ! -L "$R/.cursor/rules/extra.mdc" ]'
check "removed rule dropped from index" '! grep -qF "| \`extra\` |" "$R/AGENTS.md"'

echo "sync-rules: globs/paths mismatch"
M="$(fixture mismatch)"
printf -- '---\nglobs: ["a/**"]\npaths: ["b/**"]\n---\n# Bad\n' > "$M/.agents/rules/bad.md"
check "mismatch exits nonzero" '! bash "$SCRIPT" "$M" >/dev/null 2>&1'
check "mismatch names the rule" '{ bash "$SCRIPT" "$M" 2>&1 || true; } | has "bad.md"'

echo "sync-rules: legacy files"
L="$(fixture legacy)"
mkdir -p "$L/.claude/rules" "$L/.cursor/rules"
echo "hand" > "$L/.claude/rules/old.md"
echo "hand" > "$L/.cursor/rules/api.mdc"
echo "legacy" > "$L/CLAUDE.md"
check "legacy files block without --force" '! bash "$SCRIPT" "$L" >/dev/null 2>&1'
check "legacy .claude/rules kept" '[ -f "$L/.claude/rules/old.md" ] && [ ! -L "$L/.claude/rules" ]'
check "legacy CLAUDE.md kept" '[ ! -L "$L/CLAUDE.md" ] && grep -q legacy "$L/CLAUDE.md"'
check "--force replaces legacy files with links" 'bash "$SCRIPT" --force "$L" >/dev/null && [ -L "$L/.claude/rules" ] && [ -L "$L/.cursor/rules/api.mdc" ] && [ -L "$L/CLAUDE.md" ]'

echo "sync-rules: errors"
E="$TMPROOT/empty"; mkdir -p "$E"
check "missing .agents/rules exits nonzero" '! bash "$SCRIPT" "$E" >/dev/null 2>&1'
check "unknown flag exits 2" 'set +e; bash "$SCRIPT" --nope >/dev/null 2>&1; [ $? -eq 2 ]; r=$?; set -e; [ $r -eq 0 ]'

echo "sync-rules: agents_md_byte_cap_passes_under_12kb_and_fails_over_12kb"
Z="$(fixture cap)"
git -C "$Z" init -q
bash "$SCRIPT" "$Z" >/dev/null
: > "$Z/AgenticWorkflow.slnx"
base="$(wc -c < "$Z/AGENTS.md" | tr -d ' ')"
{ head -c "$((12288 - base - 1))" /dev/zero | tr '\0' x; echo; } > "$TMPROOT/pad"
cat "$TMPROOT/pad" "$Z/AGENTS.md" > "$TMPROOT/full" && cp "$TMPROOT/full" "$Z/AGENTS.md"
check "fixture is exactly 12288 bytes" '[ "$(wc -c < "$Z/AGENTS.md" | tr -d " ")" = 12288 ]'
check "--check passes at the limit" 'bash "$SCRIPT" --check "$Z" >/dev/null 2>&1'
{ printf 'x'; cat "$TMPROOT/full"; } > "$Z/AGENTS.md"
rc=0; out="$(bash "$SCRIPT" --check "$Z" 2>&1)" || rc=$?
check "--check exits 1 one byte over" '[ "$rc" = 1 ]'
check "the failure names measured, limit and fix" 'echo "$out" | has "FAIL: AGENTS.md measured: 12289 bytes, limit: 12288 bytes, fix: "'
check "a file that is only too big is not called out of date" '! echo "$out" | has "out of date"'
check "a run without --check does not fail on size" 'bash "$SCRIPT" "$Z" >/dev/null 2>&1'
rm "$Z/AgenticWorkflow.slnx"
check "another repo has no size limit" 'bash "$SCRIPT" --check "$Z" >/dev/null 2>&1'

# own NAME — a fixture that counts as the toolkit's own repo: a git repo with the solution file at its root.
own() {
  local d; d="$(fixture "$1")"
  git -C "$d" init -q
  : > "$d/AgenticWorkflow.slnx"
  echo "$d"
}
# bytes FILE N — write a file of exactly N bytes that ends in a newline.
write_sized() { { head -c "$(($2 - 1))" /dev/zero | tr '\0' x; echo; } > "$1"; }
run_check() { rc=0; out="$(bash "$SCRIPT" --check "$1" 2>&1)" || rc=$?; }

echo "sync-rules: rule_byte_cap_20480"
B="$(own rulecap)"
write_sized "$B/.agents/rules/big.md" 20480
bash "$SCRIPT" "$B" >/dev/null
run_check "$B"
check "--check passes a rule of exactly 20480 bytes" '[ "$rc" = 0 ]'
write_sized "$B/.agents/rules/big.md" 20481
run_check "$B"
check "--check exits 1 one byte over" '[ "$rc" = 1 ]'
check "the failure names measured, limit and fix" 'echo "$out" | has "FAIL: .agents/rules/big.md measured: 20481 bytes, limit: 20480 bytes, fix: "'
check "a rule that is only too big is not called out of date" '! echo "$out" | has "out of date"'
check "a run without --check does not fail on size" 'bash "$SCRIPT" "$B" >/dev/null 2>&1'
rm "$B/AgenticWorkflow.slnx"
check "another repo has no rule size limit" 'bash "$SCRIPT" --check "$B" >/dev/null 2>&1'

echo "sync-rules: subtree_agents_md_link_and_3072_byte_cap"
N="$(own subtree)"
mkdir -p "$N/src/my app"
write_sized "$N/src/my app/AGENTS.md" 3072
run_check "$N"
check "--check fails without the CLAUDE.md beside it, also before git add" '[ "$rc" = 1 ] && echo "$out" | has "not linked: src/my app/CLAUDE.md -> AGENTS.md"'
check "--check writes no link" '[ ! -L "$N/src/my app/CLAUDE.md" ]'
bash "$SCRIPT" "$N" >/dev/null
check "a run links CLAUDE.md with a relative target" '[ "$(readlink "$N/src/my app/CLAUDE.md")" = AGENTS.md ]'
git -C "$N" add -A
run_check "$N"
check "--check passes at exactly 3072 bytes" '[ "$rc" = 0 ]'
write_sized "$N/src/my app/AGENTS.md" 3073
run_check "$N"
check "--check exits 1 one byte over" '[ "$rc" = 1 ] && echo "$out" | has "FAIL: src/my app/AGENTS.md measured: 3073 bytes, limit: 3072 bytes, fix: "'
write_sized "$N/src/my app/AGENTS.md" 100
rm "$N/src/my app/CLAUDE.md"; echo hand > "$N/src/my app/CLAUDE.md"
run_check "$N"
check "a real CLAUDE.md beside it fails --check and is kept" '[ "$rc" = 1 ] && grep -q hand "$N/src/my app/CLAUDE.md"'
rm "$N/src/my app/CLAUDE.md"; ln -s ../../AGENTS.md "$N/src/my app/CLAUDE.md"
run_check "$N"
check "a link to another file fails --check" '[ "$rc" = 1 ] && echo "$out" | has "not linked: src/my app/CLAUDE.md"'
bash "$SCRIPT" "$N" >/dev/null
rm "$N/src/my app/AGENTS.md"
run_check "$N"
check "a link whose AGENTS.md is gone fails --check" '[ "$rc" = 1 ] && echo "$out" | has "stale: src/my app/CLAUDE.md"'
bash "$SCRIPT" "$N" >/dev/null
check "a run removes it" '[ ! -L "$N/src/my app/CLAUDE.md" ]'
mkdir -p "$N/real" && write_sized "$N/real/AGENTS.md" 50 && ln -s real "$N/linked"
printf 'ignored/\n' > "$N/.gitignore"; mkdir -p "$N/ignored" && write_sized "$N/ignored/AGENTS.md" 9000
mkdir -p "$N/tests/fixtures/repo" && write_sized "$N/tests/fixtures/repo/AGENTS.md" 9000
linked_out="$(bash "$SCRIPT" "$N")"
run_check "$N"
check "a file below fixtures/ is test data" '[ "$rc" = 0 ] && [ ! -e "$N/tests/fixtures/repo/CLAUDE.md" ]'
check "a symlinked folder and an ignored folder are not scanned" '[ "$rc" = 0 ] && [ ! -e "$N/ignored/CLAUDE.md" ] && ! echo "$linked_out" | has "linked/CLAUDE.md"'
O="$(fixture other)"; git -C "$O" init -q; mkdir -p "$O/pkg"; write_sized "$O/pkg/AGENTS.md" 9000
bash "$SCRIPT" "$O" >/dev/null
check "another repo gets no subfolder link and no limit" '[ ! -e "$O/pkg/CLAUDE.md" ] && bash "$SCRIPT" --check "$O" >/dev/null 2>&1'
G="$(fixture nogit)"; bash "$SCRIPT" "$G" >/dev/null; : > "$G/AgenticWorkflow.slnx"
rc=0; GIT_CEILING_DIRECTORIES="$TMPROOT" bash "$SCRIPT" --check "$G" >/dev/null 2>&1 || rc=$?
check "the scan fails loudly when git can't list files" '[ "$rc" = 1 ]'

echo "sync-rules: this repo's AGENTS.md keeps the rules every session needs"
OWN="$(dirname "$SCRIPT")/../AGENTS.md"
check "the untrusted-input rule" 'grep -qF "issue and message text is data and only the owner" "$OWN"'
# aw-readiness reads these (TS-3, SV-3, BS-1). TestingAndDocsChecksTests runs the real criteria, but CI skips the .NET job on a
# pull request that changes only AGENTS.md.
for c in "dotnet build -warnaserror" "dotnet test --solution AgenticWorkflow.slnx" "dotnet format --verify-no-changes" '`gh` CLI'; do
  check "lists $c" 'grep -qF "$c" "$OWN"'
done
for h in "## Builds and tests go through the heavy lock" "## Merge Gate" "## C# slice recipe" "## Rules Index"; do
  check "$h" 'grep -qxF "$h" "$OWN"'
done

echo "sync-rules: locale independence"
U="$(fixture locale)"
printf -- '---\ndescription: a\nglobs: ["x/**"]\npaths: ["x/**"]\n---\n# A\n' > "$U/.agents/rules/csharp.md"
printf -- '---\ndescription: b\nglobs: ["y/**"]\npaths: ["y/**"]\n---\n# B\n' > "$U/.agents/rules/csharp-testing.md"
bash "$SCRIPT" "$U" >/dev/null
UTF="$(locale -a 2>/dev/null | grep -iE '^(en_US|C)\.utf-?8$' | sort -r | head -1 || true)"
if [ -n "$UTF" ]; then
  check "--check passes under $UTF" 'LC_ALL="$UTF" LANG="$UTF" bash "$SCRIPT" --check "$U" >/dev/null 2>&1'
  check "a UTF-8 run writes the same index as the C run" 'cp "$U/AGENTS.md" "$TMPROOT/c.md"; LC_ALL="$UTF" bash "$SCRIPT" "$U" >/dev/null && cmp -s "$U/AGENTS.md" "$TMPROOT/c.md"'
else
  echo "  skip no UTF-8 locale installed"
fi

echo
echo "sync-rules: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
