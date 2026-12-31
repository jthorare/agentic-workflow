#!/usr/bin/env bash
# Tests for scripts/check-env-example.sh using temp-dir fixture trees.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"

SCRIPT="$(cd "$(dirname "$0")/.." && pwd)/check-env-example.sh"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
PASS=0
FAIL=0
TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/check-env-example-test.XXXXXX")"
trap 'chmod -R u+rwX "$TMPROOT" 2>/dev/null || true; rm -rf "$TMPROOT"' EXIT

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

# run <dir> → sets OUT and RC
run() { set +e; OUT="$(bash "$SCRIPT" --root "$1" 2>&1)"; RC=$?; set -e; }
expect_rc() { if [ "$RC" -eq "$2" ]; then ok "$1 (exit $RC)"; else fail "$1: exit $RC, want $2"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_out() { if printf '%s\n' "$OUT" | has -E -- "$2"; then ok "$1"; else fail "$1: output lacks /$2/"; printf '%s\n' "$OUT" | sed 's/^/      | /'; fi; }
expect_no_out() { if printf '%s\n' "$OUT" | has -E -- "$2"; then fail "$1: output has /$2/"; printf '%s\n' "$OUT" | sed 's/^/      | /'; else ok "$1"; fi; }

# A minimal compliant tree: one read per language, each documented.
fixture() {
  local d="$TMPROOT/$1"
  mkdir -p "$d/judge/src" "$d/src/Aw.Demo" "$d/config/hooks" "$d/scripts"
  printf 'export const dir = process.env.AW_STATE_DIR ?? "x";\nconst p = process.env["AW_PORT"];\n' > "$d/judge/src/config.ts"
  printf 'export function key(deps: { env: NodeJS.ProcessEnv }) { return deps.env.AW_KEY_NAME; }\n' > "$d/judge/src/keys.ts"
  printf 'var v = Environment.GetEnvironmentVariable("AW_CS_VAR");\nvar w = environment("AW_CS_LAMBDA");\n' > "$d/src/Aw.Demo/Settings.cs"
  printf '#!/usr/bin/env bash\nDIR="${AW_HOOK_DIR:-/tmp}"\necho "${HOME:-}"\n' > "$d/config/hooks/demo.sh"
  printf 'HOME # set by the OS\n' > "$d/scripts/env-scan-ignore.txt"
  cat > "$d/.env.example" <<'EOF'
# State root.
# AW_STATE_DIR=~/.agentic-workflow
# Port. test-ports: ok: an env value in a fixture .env.example, nothing binds it
AW_PORT=3100
# Key name.
# AW_KEY_NAME=
# C# setting.
# AW_CS_VAR=
# C# lambda read.
# AW_CS_LAMBDA=
# Hook dir.
# AW_HOOK_DIR=
EOF
  printf '%s' "$d"
}

echo "check-env-example"

d="$(fixture clean)"; run "$d"
expect_rc "compliant tree passes" 0
expect_out "reports how many names it scanned" 'ENV-EXAMPLE: [0-9]+ names read, all documented'

d="$(fixture missing-ts)"; printf 'const x = process.env.AW_T10_PROBE;\n' >> "$d/judge/src/config.ts"; run "$d"
expect_rc "undocumented TS read fails" 1
expect_out "names rule, var and file:line" 'ENV-EXAMPLE-001: AW_T10_PROBE .*judge/src/config.ts:3'
expect_out "prints the fix" 'fix: add'

d="$(fixture missing-cs)"; printf 'var z = Environment.GetEnvironmentVariable("AW_T10_CS");\n' >> "$d/src/Aw.Demo/Settings.cs"; run "$d"
expect_rc "undocumented C# read fails" 1
expect_out "names the C# var" 'ENV-EXAMPLE-001: AW_T10_CS .*src/Aw.Demo/Settings.cs:3'

d="$(fixture missing-sh)"; printf 'X="${AW_T10_SH:-x}"\n' >> "$d/config/hooks/demo.sh"; run "$d"
expect_rc "undocumented shell default read fails" 1
expect_out "names the shell var" 'ENV-EXAMPLE-001: AW_T10_SH .*config/hooks/demo.sh:4'

d="$(fixture documented)"; printf 'const x = process.env.AW_T10_PROBE;\n' >> "$d/judge/src/config.ts"
printf '# Probe.\n# AW_T10_PROBE=\n' >> "$d/.env.example"; run "$d"
expect_rc "documenting the read fixes it" 0

d="$(fixture stale)"; printf '# Nobody reads this.\n# AW_T10_STALE=\n' >> "$d/.env.example"; run "$d"
expect_rc "a documented name nobody reads fails" 1
expect_out "stale rule id" 'ENV-EXAMPLE-002: AW_T10_STALE'

d="$(fixture indirect)"; printf '# Read through a configured name (indirect).\n# AW_T10_INDIRECT=\n' >> "$d/.env.example"; run "$d"
expect_rc "an entry marked (indirect) is not stale" 0

d="$(fixture indirect-after)"; printf '\n# Thing.\n# AW_T10_BLOCK=\n# (indirect: read by a tool)\n' >> "$d/.env.example"; run "$d"
expect_rc "an (indirect marker anywhere in the block covers every entry in it" 0

d="$(fixture tests-skipped)"; mkdir -p "$d/judge/tests" "$d/config/tests"
printf 'process.env.AW_ONLY_IN_TEST = "1";\n' > "$d/judge/tests/a.test.ts"
printf 'process.env.AW_ONLY_IN_TEST2 = "1";\n' > "$d/judge/src/b.test.ts"
printf 'X="${AW_ONLY_IN_TEST3:-}"\n' > "$d/config/tests/c.test.sh"; run "$d"
expect_rc "reads in test files are not scanned" 0

d="$(fixture node-modules)"; mkdir -p "$d/judge/node_modules/pkg" "$d/judge/dist"
printf 'process.env.AW_VENDOR;\n' > "$d/judge/node_modules/pkg/i.js"
printf 'process.env.AW_BUILT;\n' > "$d/judge/dist/i.js"; run "$d"
expect_rc "node_modules and dist are not scanned" 0

d="$(fixture ignore-no-reason)"; printf 'PATH\n' >> "$d/scripts/env-scan-ignore.txt"; run "$d"
expect_rc "an ignore entry without a reason fails" 1
expect_out "ignore rule id" 'ENV-EXAMPLE-003: PATH'

d="$(fixture ignore-dup-no-reason)"; printf 'HOME\n' >> "$d/scripts/env-scan-ignore.txt"; run "$d"
expect_rc "a reasonless duplicate of a reasoned ignore entry still fails" 1
expect_out "names the reasonless entry" 'ENV-EXAMPLE-003: HOME .*no reason'

d="$(fixture problems-first)"; printf 'const x = process.env.AW_T10_PROBE;\n' >> "$d/judge/src/config.ts"; run "$d"
expect_out "the summary line comes last" '^ENV-EXAMPLE: 1 problem\(s\); [0-9]+ names read$'
if [ "$(printf '%s\n' "$OUT" | tail -1 | cut -c1-12)" = "ENV-EXAMPLE:" ]; then ok "summary is the last line"; else fail "summary is the last line"; fi

d="$(fixture ignore-and-doc)"; printf 'AW_PORT # also documented\n' >> "$d/scripts/env-scan-ignore.txt"; run "$d"
expect_rc "a name both ignored and documented fails" 1
expect_out "conflict rule id" 'ENV-EXAMPLE-003: AW_PORT'

d="$(fixture secret-value)"; printf '# A key.\nAW_T10_API_KEY=abc123\n' >> "$d/.env.example"
printf 'const k = process.env.AW_T10_API_KEY;\n' >> "$d/judge/src/config.ts"; run "$d"
expect_rc "a value on a secret-named entry fails" 1
expect_out "secret rule id" 'ENV-EXAMPLE-004: AW_T10_API_KEY'
expect_no_out "never prints the value" 'abc123'

d="$(fixture secret-broadened)"
mkdir -p "$d/docs/reference/env-vars"
cat >> "$d/.env.example" <<'EOF'
# Auth header.
AW_T10_AUTH_HEADER=sec-auth-1
# Bearer value.
AW_T10_BEARER=sec-bearer-2
# Private key material.
AW_T10_PRIVATE_PEM=sec-priv-3
EOF
cat > "$d/docs/reference/env-vars/extra.env" <<'EOF'
# Session cookie.
AW_T10_COOKIE=sec-cookie-4
# TLS cert.
AW_T10_CERT=sec-cert-5
EOF
cat >> "$d/judge/src/config.ts" <<'EOF'
process.env.AW_T10_AUTH_HEADER;
process.env.AW_T10_BEARER;
process.env.AW_T10_PRIVATE_PEM;
process.env.AW_T10_COOKIE;
process.env.AW_T10_CERT;
EOF
run "$d"
expect_rc "broadened secret names (AUTH/BEARER/PRIVATE/COOKIE/CERT) with values fail" 1
expect_out "flags AUTH" 'ENV-EXAMPLE-004: AW_T10_AUTH_HEADER'
expect_out "flags BEARER" 'ENV-EXAMPLE-004: AW_T10_BEARER'
expect_out "flags PRIVATE" 'ENV-EXAMPLE-004: AW_T10_PRIVATE_PEM'
expect_out "flags COOKIE in catalog" 'ENV-EXAMPLE-004: AW_T10_COOKIE'
expect_out "flags CERT in catalog" 'ENV-EXAMPLE-004: AW_T10_CERT'
expect_no_out "never prints broadened secret values" 'sec-(auth|bearer|priv|cookie|cert)'

d="$(fixture union-catalog)"
mkdir -p "$d/docs/reference/env-vars"
printf 'const u = process.env.AW_T10_CATALOG_VAR;\n' >> "$d/judge/src/config.ts"
printf '# From catalog.\n# AW_T10_CATALOG_VAR=\n' > "$d/docs/reference/env-vars/sindri.env"
run "$d"
expect_rc "union coverage across .env.example and docs/reference/env-vars/*.env passes" 0

d="$(fixture empty-catalog-dir)"
mkdir -p "$d/docs/reference/env-vars"
run "$d"
expect_rc "empty docs/reference/env-vars/ dir under --root passes" 0

d="$(fixture dup-cross-file)"
mkdir -p "$d/docs/reference/env-vars"
printf '# Dup of AW_STATE_DIR.\n# AW_STATE_DIR=~/.agentic-workflow\n' > "$d/docs/reference/env-vars/sindri.env"
run "$d"
expect_rc "duplicate across .env.example and catalog fails ENV-EXAMPLE-005" 1
expect_out "ENV-EXAMPLE-005 cross-file rule id" 'ENV-EXAMPLE-005: AW_STATE_DIR'

d="$(fixture dup-two-catalogs)"
mkdir -p "$d/docs/reference/env-vars"
printf 'const x = process.env.AW_T10_DUP;\n' >> "$d/judge/src/config.ts"
printf '# In a.\n# AW_T10_DUP=\n' > "$d/docs/reference/env-vars/a.env"
printf '# In b.\n# AW_T10_DUP=\n' > "$d/docs/reference/env-vars/b.env"
run "$d"
expect_rc "duplicate across two catalog files fails ENV-EXAMPLE-005" 1
expect_out "ENV-EXAMPLE-005 between two catalogs" 'ENV-EXAMPLE-005: AW_T10_DUP .*a\.env.*b\.env'

d="$(fixture dup-same-file)"
printf '\n# Repeat.\n# AW_HOOK_DIR=\n' >> "$d/.env.example"
run "$d"
expect_rc "duplicate within the same file fails ENV-EXAMPLE-005" 1
expect_out "ENV-EXAMPLE-005 same-file" 'ENV-EXAMPLE-005: AW_HOOK_DIR'

d="$(fixture catalog-stale)"
mkdir -p "$d/docs/reference/env-vars"
printf '# Unused catalog entry.\n# AW_T10_CAT_STALE=\n' > "$d/docs/reference/env-vars/sindri.env"
run "$d"
expect_rc "stale entry in catalog fails ENV-EXAMPLE-002" 1
expect_out "names catalog file in ENV-EXAMPLE-002" 'ENV-EXAMPLE-002: AW_T10_CAT_STALE .*docs/reference/env-vars/sindri\.env'

d="$(fixture catalog-indirect-reset)"
mkdir -p "$d/docs/reference/env-vars"
printf '\n# (indirect: read by tool)\n# AW_T10_IND_A=\n' > "$d/docs/reference/env-vars/a.env"
printf '# Not indirect in next file.\n# AW_T10_NOT_IND=\n' > "$d/docs/reference/env-vars/b.env"
run "$d"
expect_rc "indirect marker does not leak across catalog file boundaries" 1
expect_out "flags AW_T10_NOT_IND as stale" 'ENV-EXAMPLE-002: AW_T10_NOT_IND'
expect_no_out "keeps AW_T10_IND_A as indirect" 'ENV-EXAMPLE-002: AW_T10_IND_A'

d="$(fixture lowercase)"; printf 'for f in "${files[@]:-}"; do :; done\necho "${foo:-bar}"\n' >> "$d/config/hooks/demo.sh"; run "$d"
expect_rc "lowercase shell locals are not env reads" 0

d="$(fixture tsx-env-get)"; mkdir -p "$d/mods/demo"; printf "const b = await \$.env.get('AW_T10_TSX');\n" > "$d/mods/demo/register.tsx"; run "$d"
expect_rc "a .tsx env.get('NAME') read is scanned" 1
expect_out "names the .tsx read" 'ENV-EXAMPLE-001: AW_T10_TSX .*mods/demo/register.tsx:1'

d="$(fixture mjs-single-quote)"; printf "const v = deps.env['AW_T10_SQ'];\n" > "$d/scripts/x.mjs"; run "$d"
expect_out "a single-quoted bracket read in .mjs is scanned" 'ENV-EXAMPLE-001: AW_T10_SQ .*scripts/x.mjs:1'

d="$(fixture shell-forms)"; printf 'A="${AW_T10_ASSIGN:=x}"\nB="${AW_T10_PLUS:+y}"\nC="${AW_T10_DASH-z}"\n' >> "$d/config/hooks/demo.sh"; run "$d"
expect_out "shell := form is scanned" 'ENV-EXAMPLE-001: AW_T10_ASSIGN'
expect_out "shell :+ form is scanned" 'ENV-EXAMPLE-001: AW_T10_PLUS'
expect_out "shell - form is scanned" 'ENV-EXAMPLE-001: AW_T10_DASH'

d="$(fixture first-line)"; for i in 1 2 3 4 5 6 7 8; do printf '// filler\n' >> "$d/judge/src/lines.ts"; done
printf 'const a = process.env.AW_T10_LINE;\n' >> "$d/judge/src/lines.ts"
printf 'const b = process.env.AW_T10_LINE;\n' >> "$d/judge/src/lines.ts"; run "$d"
expect_out "reports the first read by line number, not text order" 'ENV-EXAMPLE-001: AW_T10_LINE .*judge/src/lines.ts:9 '

d="$(fixture no-env-example)"; unlink "$d/.env.example"; run "$d"
expect_rc "a missing .env.example is a tool error" 2

if [ "$(id -u)" -ne 0 ]; then
  d="$(fixture unreadable-catalog)"
  mkdir -p "$d/docs/reference/env-vars"
  printf '# Unreadable.\n# AW_T10_UNREAD=\n' > "$d/docs/reference/env-vars/a.env"
  printf '# Secret after unreadable.\nAW_T10_SECRET_TOKEN=leaked-val\n' > "$d/docs/reference/env-vars/z.env"
  chmod 000 "$d/docs/reference/env-vars/a.env"
  run "$d"
  chmod 644 "$d/docs/reference/env-vars/a.env"
  expect_rc "an unreadable catalog file exits 2 instead of silently passing" 2

  d="$(fixture unreadable-catalog-dir)"
  mkdir -p "$d/docs/reference/env-vars"
  printf '# Secret inside unreadable dir.\nAW_T10_SECRET_TOKEN=leaked-val\n' > "$d/docs/reference/env-vars/z.env"
  chmod 000 "$d/docs/reference/env-vars"
  run "$d"
  chmod 755 "$d/docs/reference/env-vars"
  expect_rc "an unreadable docs/reference/env-vars dir exits 2 instead of silently passing" 2

  d="$(fixture unreadable-ignore-file)"
  printf 'BAD_NO_REASON\n' >> "$d/scripts/env-scan-ignore.txt"
  chmod 000 "$d/scripts/env-scan-ignore.txt"
  run "$d"
  chmod 644 "$d/scripts/env-scan-ignore.txt"
  expect_rc "an unreadable scripts/env-scan-ignore.txt exits 2 instead of silently passing" 2
fi

run "$REPO"
expect_rc "the real repo passes" 0

echo
echo "check-env-example: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
