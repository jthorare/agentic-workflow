#!/usr/bin/env bash
# Tests for scripts/check-doc-budgets.sh using temp-dir fixtures and scratch git repos.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

SCRIPT="$(cd "$(dirname "$0")/.." && pwd)/check-doc-budgets.sh"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/check-doc-budgets-test.XXXXXX")"
trap 'chmod -R u+rwX "$TMPROOT" 2>/dev/null || true; rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

run() { set +e; OUT="$(bash "$SCRIPT" "$@" 2>&1)"; RC=$?; set -e; }
expect_rc() {
  if [ "$RC" -eq "$2" ]; then
    ok "$1 (exit $RC)"
  else
    fail "$1: exit $RC, want $2"
    printf '%s\n' "$OUT" | sed 's/^/      | /'
  fi
}
expect_out() {
  if printf '%s\n' "$OUT" | has -E -- "$2"; then
    ok "$1"
  else
    fail "$1: output lacks /$2/"
    printf '%s\n' "$OUT" | sed 's/^/      | /'
  fi
}

make_bytes() {
  # $1 = file, $2 = exact byte count
  python3 -c 'import sys; open(sys.argv[1], "wb").write(b"a" * int(sys.argv[2]))' "$1" "$2"
}

fixture() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/docs/csharp/sindri" "$d/docs/reference/env-vars"
  printf '# User env\n# AW_STATE_DIR=\n' > "$d/.env.example"
  printf '# Sindri catalog\n# AW_SINDRI_PORT=\n' > "$d/docs/reference/env-vars/sindri.env"
  cat > "$d/docs/csharp/sindri.md" <<'EOF'
# Sindri (C#) — index

- [cli-core.md](sindri/cli-core.md)
- [api-core.md](sindri/api-core.md)
EOF
  printf '# CLI core\n' > "$d/docs/csharp/sindri/cli-core.md"
  printf '# API core\n' > "$d/docs/csharp/sindri/api-core.md"
  printf '# Normal doc\n' > "$d/docs/csharp/bugfix.md"
  printf '%s' "$d"
}

echo "check-doc-budgets"

# 1. Clean fixture (no --base, non-git dir)
d="$(fixture clean)"
run --root "$d"
expect_rc "compliant non-git fixture passes without --base" 0
expect_out "prints PASS summary" '^PASS: doc budgets ok'

# 2. .env.example byte cap (<= 6,144 B)
d="$(fixture env-cap-ok)"
make_bytes "$d/.env.example" 6144
run --root "$d"
expect_rc ".env.example at exact 6144 B passes" 0

d="$(fixture env-cap-over)"
make_bytes "$d/.env.example" 6145
run --root "$d"
expect_rc ".env.example over 6144 B fails" 1
expect_out "reports .env.example measured/limit/fix" '^FAIL: \.env\.example measured: 6145 bytes, limit: 6144 bytes, fix:'

# 3. docs/reference/env-vars/*.env byte cap (<= 40,960 B)
d="$(fixture env-catalog-over)"
make_bytes "$d/docs/reference/env-vars/sindri.env" 40961
run --root "$d"
expect_rc "dotenv catalog over 40960 B fails" 1
expect_out "reports catalog measured/limit/fix" '^FAIL: docs/reference/env-vars/sindri\.env measured: 40961 bytes, limit: 40960 bytes, fix:'

# 4. docs/csharp/sindri.md stub cap (<= 2,048 B)
d="$(fixture stub-over)"
python3 -c '
import sys
p = sys.argv[1]
base = "# Sindri\n- [cli-core.md](sindri/cli-core.md)\n- [api-core.md](sindri/api-core.md)\n"
open(p, "w").write(base + ("x" * (2049 - len(base))))
' "$d/docs/csharp/sindri.md"
run --root "$d"
expect_rc "sindri.md stub over 2048 B fails" 1
expect_out "reports stub measured/limit/fix" '^FAIL: docs/csharp/sindri\.md measured: 2049 bytes, limit: 2048 bytes, fix:'

# 5. Shard cap (<= 40,960 B)
d="$(fixture shard-over)"
make_bytes "$d/docs/csharp/sindri/cli-core.md" 40961
run --root "$d"
expect_rc "shard over 40960 B fails" 1
expect_out "reports shard measured/limit/fix" '^FAIL: docs/csharp/sindri/cli-core\.md measured: 40961 bytes, limit: 40960 bytes, fix:'

# 6. New non-legacy docs/csharp/*.md cap (<= 40,960 B)
d="$(fixture new-doc-over)"
make_bytes "$d/docs/csharp/new-subsystem.md" 40961
run --root "$d"
expect_rc "new docs/csharp/*.md over 40960 B fails" 1
expect_out "reports new C# doc cap" '^FAIL: docs/csharp/new-subsystem\.md measured: 40961 bytes, limit: 40960 bytes, fix:'

# 7. All 9 legacy oversized C# doc high-water-mark ratchets
legacy_entries=(
  "meta.md:205125"
  "sindri-context.md:189053"
  "sindri-ui.md:179895"
  "sindri-graph.md:118264"
  "judge.md:85818"
  "evidence.md:84091"
  "sindri-sandbox.md:79599"
  "sindri-profile.md:76171"
  "sindri-launcher.md:47834"
)
d="$(fixture legacy-ok)"
for entry in "${legacy_entries[@]}"; do
  name="${entry%%:*}"
  lim="${entry#*:}"
  make_bytes "$d/docs/csharp/$name" "$lim"
done
run --root "$d"
expect_rc "all 9 legacy docs at exact high-water mark pass" 0

for entry in "${legacy_entries[@]}"; do
  name="${entry%%:*}"
  lim="${entry#*:}"
  over=$((lim + 1))
  d="$(fixture "legacy-over-${name%.md}")"
  make_bytes "$d/docs/csharp/$name" "$over"
  run --root "$d"
  expect_rc "legacy ratchet fails when $name grows by 1 byte" 1
  expect_out "reports $name measured/limit/fix" "^FAIL: docs/csharp/${name} measured: ${over} bytes, limit: ${lim} bytes, fix:"
done

# 8. Broken shard link in docs/csharp/sindri.md (missing target and bad repo-relative prefix)
d="$(fixture broken-link)"
printf -- '- [missing.md](sindri/missing.md)\n' >> "$d/docs/csharp/sindri.md"
run --root "$d"
expect_rc "broken shard link fails" 1
expect_out "reports broken link" '^FAIL: docs/csharp/sindri\.md measured: broken shard link \(sindri/missing\.md\)'

d="$(fixture bad-prefix-link)"
printf -- '- [cli-core.md](docs/csharp/sindri/cli-core.md)\n' >> "$d/docs/csharp/sindri.md"
run --root "$d"
expect_rc "repo-relative docs/csharp/sindri/ link in stub fails" 1
expect_out "reports bad prefix link" '^FAIL: docs/csharp/sindri\.md measured: broken shard link \(docs/csharp/sindri/cli-core\.md\)'

# 9. Orphaned shard under docs/csharp/sindri/
d="$(fixture orphan-shard)"
printf '# Unlinked\n' > "$d/docs/csharp/sindri/orphan.md"
run --root "$d"
expect_rc "orphaned shard fails" 1
expect_out "reports orphaned shard" '^FAIL: docs/csharp/sindri/orphan\.md measured: orphaned shard'

# 10. --base <ref> diff check: blocks newly added docs/csharp/sindri.md stub refs, skips cleanly when omitted
d="$(fixture git-base)"
git -C "$d" init -q
git -C "$d" config user.email test@example.invalid
git -C "$d" config user.name test
mkdir -p "$d/docs/notes"
printf 'Existing ref to docs/csharp/sindri.md stays allowed.\n' > "$d/docs/notes/old.md"
git -C "$d" add -A
git -C "$d" commit -qm base
base_sha="$(git -C "$d" rev-parse HEAD)"

# Add a clean commit referencing a shard (should pass)
printf 'Read docs/csharp/sindri/cli-core.md for verbs.\n' > "$d/docs/notes/good.md"
git -C "$d" add -A
git -C "$d" commit -qm good
run --root "$d" --base "$base_sha"
expect_rc "commit adding shard ref passes with --base" 0

# Add a commit introducing a new docs/csharp/sindri.md stub ref (should fail with --base, pass without --base)
printf 'See docs/csharp/sindri.md for details.\n' > "$d/docs/notes/bad.md"
printf 'See docs/csharp/sindri.md.\n' > "$d/docs/notes/period.md"
printf 'public static int operator +(int a, int b) {\n    return a + b;\n}\n' > "$d/docs/notes/calc.cs"
git -C "$d" add -A
git -C "$d" commit -qm bad-setup
printf 'public static int operator +(int a, int b) {\n    // docs/csharp/sindri.md\n    return a + b;\n}\n' > "$d/docs/notes/calc.cs"
printf 'See docs/csharp/sindri.md\n' > "$d/docs/notes/$(printf 'caf\303\251.md')"
git -C "$d" config core.quotePath true
git -C "$d" add -A
git -C "$d" commit -qm bad
run --root "$d" --base "$base_sha"
expect_rc "commit adding docs/csharp/sindri.md stub ref fails with --base" 1
expect_out "reports file:line and fix" '^FAIL: docs/notes/bad\.md:1 measured: added reference to docs/csharp/sindri\.md stub, limit: 0 new stub refs, fix:'
expect_out "catches sentence-ending period after docs/csharp/sindri.md." '^FAIL: docs/notes/period\.md:1 measured: added reference to docs/csharp/sindri\.md stub'
expect_out "reports exact line when hunk context contains +" '^FAIL: docs/notes/calc\.cs:2 measured: added reference to docs/csharp/sindri\.md stub'
expect_out "catches non-ASCII path with core.quotePath=true" '^FAIL: docs/notes/caf.*\.md:1 measured: added reference to docs/csharp/sindri\.md stub'

run --root "$d"
expect_rc "without --base, diff stub-ref check is skipped cleanly" 0

# Orphan branch with no common merge-base exits 2 with ERR: (not 128)
git -C "$d" checkout --orphan orphan-branch -q
git -C "$d" commit -qm orphan
run --root "$d" --base "$base_sha"
expect_rc "no merge-base between --base and HEAD exits 2" 2
expect_out "prints ERR on missing merge-base" '^ERR: no merge base'

# Unreadable catalog/doc dirs exit 2 instead of silently passing (skip only if running as root)
if [ "$(id -u)" -ne 0 ]; then
  d="$(fixture unreadable-env-dir)"
  chmod 000 "$d/docs/reference/env-vars"
  run --root "$d"
  chmod 755 "$d/docs/reference/env-vars"
  expect_rc "unreadable docs/reference/env-vars exits 2" 2
  expect_out "prints ERR on unreadable env-vars dir" '^ERR: failed to list'

  d="$(fixture unreadable-shard-dir)"
  chmod 000 "$d/docs/csharp/sindri"
  run --root "$d"
  chmod 755 "$d/docs/csharp/sindri"
  expect_rc "unreadable docs/csharp/sindri exits 2" 2
  expect_out "prints ERR on unreadable shard dir" '^ERR: failed to list'

  d="$(fixture unreadable-csharp-dir)"
  chmod 000 "$d/docs/csharp"
  run --root "$d"
  chmod 755 "$d/docs/csharp"
  expect_rc "unreadable docs/csharp exits 2" 2
  expect_out "prints ERR on unreadable csharp dir" '^ERR: failed to list'
fi

# 11. Invalid arguments and error exits (exit 2)
run --unknown-flag
expect_rc "unknown flag exits 2" 2
expect_out "prints ERR prefix on unknown flag" '^ERR:'

run --root "$TMPROOT/does-not-exist"
expect_rc "missing --root exits 2" 2
expect_out "prints ERR prefix on missing root" '^ERR:'

run --root "$d" --base "no-such-ref-xyz"
expect_rc "invalid --base ref exits 2" 2
expect_out "prints ERR prefix on invalid --base" '^ERR:'

# 12. Real repo check (without --base)
run --root "$REPO"
expect_rc "the real repo passes check-doc-budgets.sh" 0

echo
echo "check-doc-budgets: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
